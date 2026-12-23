#include "ngx_backend.h"

#include <windows.h>
#include <d3d12.h>
#include <dxgi1_6.h>
#include <tlhelp32.h>
#include <wrl/client.h>

#include <algorithm>
#include <chrono>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <cwctype>
#include <filesystem>
#include <string>
#include <vector>

#pragma comment(lib, "d3d12.lib")
#pragma comment(lib, "dxgi.lib")

struct ID3D11Resource;

using Microsoft::WRL::ComPtr;

namespace dlss5 {
namespace {

// ---------------------------------------------------------------------------
// The NGX ABI, declared here instead of included.
//
// NVIDIA's public SDK headers are not on this build machine, and this binary
// must not depend on them: the core and the model are user-supplied at run time.
// The declarations below are the interface facts the community projects rely on
// (export names, argument order, feature id, parameter names). No source code
// from those projects is copied.
// ---------------------------------------------------------------------------

using NgxResult = int;
constexpr NgxResult NgxSuccess = 1;

struct NgxHandle {
    unsigned int id;
};

// NVSDK_NGX_Parameter is a pure-virtual overload set. The order is the ABI:
// eight Set overloads, then eight Get overloads, then Reset. Getting the order
// wrong would call the wrong function through the vtable instead of failing to
// compile, which is why it is pinned in one declaration and exercised by the
// contract stub.
struct NgxParameter {
    virtual void Set(const char*, unsigned long long) = 0;
    virtual void Set(const char*, float) = 0;
    virtual void Set(const char*, double) = 0;
    virtual void Set(const char*, unsigned int) = 0;
    virtual void Set(const char*, int) = 0;
    virtual void Set(const char*, ID3D11Resource*) = 0;
    virtual void Set(const char*, ID3D12Resource*) = 0;
    virtual void Set(const char*, void*) = 0;
    virtual NgxResult Get(const char*, unsigned long long*) const = 0;
    virtual NgxResult Get(const char*, float*) const = 0;
    virtual NgxResult Get(const char*, double*) const = 0;
    virtual NgxResult Get(const char*, unsigned int*) const = 0;
    virtual NgxResult Get(const char*, int*) const = 0;
    virtual NgxResult Get(const char*, ID3D11Resource**) const = 0;
    virtual NgxResult Get(const char*, ID3D12Resource**) const = 0;
    virtual NgxResult Get(const char*, void**) const = 0;
    virtual void Reset() = 0;
};

using InitExt = NgxResult (*)(unsigned long long, const wchar_t*, ID3D12Device*, int, const void*);
using InitProjectId = NgxResult (*)(const char*, int, const char*, const wchar_t*, ID3D12Device*,
                                    int, const void*);
using AllocateParameters = NgxResult (*)(NgxParameter**);
using GetCapabilityParameters = NgxResult (*)(NgxParameter**);
using DestroyParameters = NgxResult (*)(NgxParameter*);
using CreateFeature = NgxResult (*)(ID3D12GraphicsCommandList*, int, NgxParameter*, NgxHandle**);
using EvaluateFeature = NgxResult (*)(ID3D12GraphicsCommandList*, const NgxHandle*,
                                      const NgxParameter*, void*);
using ReleaseFeature = NgxResult (*)(NgxHandle*);
using Shutdown1 = NgxResult (*)(ID3D12Device*);

// Declared here because the module inventory below runs before the text
// helpers' definitions further down.
std::wstring Widen(const std::string& text);
std::string Narrow(const std::wstring& text);

// NVSDK_NGX_FeatureCommonInfo, the sixth argument of both init entry points. The
// layout is the one the community callers reconstruct from the SDK's declarations
// and pass successfully: a path list first, an opaque internal pointer, then the
// logging block. The core uses the path list to find the feature DLL it
// dispatches a feature id to, which is how feature 18 reaches
// `nvngx_dlssnr.dll` at all; passing nullptr makes the core look only under the
// data path it was given as its own argument.
struct NgxPathListInfo {
    const wchar_t* const* Path = nullptr;
    unsigned int Length = 0;
};

enum NgxLoggingLevel {
    kNgxLoggingOff = 0,
    kNgxLoggingOn = 1,
    kNgxLoggingVerbose = 2,
};

using NgxAppLogCallback = void (*)(const char*, int, int);

struct NgxLoggingInfo {
    int Level = kNgxLoggingOff;
    NgxAppLogCallback Callback = nullptr;
    void* UserData = nullptr;
    bool DisableOtherLoggingSinks = false;
};

struct NgxFeatureCommonInfo {
    NgxPathListInfo PathListInfo;
    void* InternalData = nullptr;
    NgxLoggingInfo LoggingInfo;
};

// The core's own log sink. NGX calls this from whatever thread it is on, so the
// only shared state is a FILE* opened once for the process.
FILE* g_ngxLogFile = nullptr;

void NgxLogSink(const char* message, int level, int) {
    if (g_ngxLogFile == nullptr || message == nullptr) return;
    std::fprintf(g_ngxLogFile, "[ngx][%d] %s\n", level, message);
    std::fflush(g_ngxLogFile);
}

// Which NGX-related modules this process actually holds. Printed after a create
// attempt because "the core found and loaded the model" and "the core looked
// somewhere else" are different defects with different fixes, and the module
// list is the only place that difference is visible.
std::string NgxModuleInventory() {
    std::string out;
    HANDLE snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPMODULE, GetCurrentProcessId());
    if (snapshot == INVALID_HANDLE_VALUE) return out;
    MODULEENTRY32W entry{};
    entry.dwSize = sizeof(entry);
    if (Module32FirstW(snapshot, &entry)) {
        do {
            std::wstring path = entry.szExePath;
            std::wstring lower = path;
            std::transform(lower.begin(), lower.end(), lower.begin(),
                           [](wchar_t c) { return static_cast<wchar_t>(std::towlower(c)); });
            if (lower.find(L"ngx") == std::wstring::npos) continue;
            if (!out.empty()) out += " | ";
            out += Narrow(path);
        } while (Module32NextW(snapshot, &entry));
    }
    CloseHandle(snapshot);
    return out.empty() ? "none" : out;
}

const char* const kCoreRequiredExports[] = {
    "NVSDK_NGX_D3D12_Init_Ext",
    "NVSDK_NGX_D3D12_AllocateParameters",
    "NVSDK_NGX_D3D12_CreateFeature",
    "NVSDK_NGX_D3D12_EvaluateFeature",
    "NVSDK_NGX_D3D12_ReleaseFeature",
    "NVSDK_NGX_D3D12_DestroyParameters",
    "NVSDK_NGX_D3D12_GetCapabilityParameters",
    "NVSDK_NGX_D3D12_Shutdown1",
};

const char* const kCoreOptionalExports[] = {
    "NVSDK_NGX_D3D12_Init_ProjectID",
    "NVSDK_NGX_D3D12_Shutdown",
};

const char* const kModelRequiredExports[] = {
    "NVSDK_NGX_D3D12_CreateFeature",
    "NVSDK_NGX_D3D12_EvaluateFeature",
    "NVSDK_NGX_D3D12_ReleaseFeature",
};

const char* const kModelOptionalExports[] = {
    "NVSDK_NGX_D3D12_Init_Ext",
};

// The community convention for a custom-engine session that does not have a
// registered application id. It identifies the caller to the core; it does not
// impersonate a product, and nothing is downloaded to obtain it.
constexpr unsigned long long kLocalApplicationId = 0x1000000ULL;

// Version values the working community sessions sweep. NGX returns a failure
// result for an unsupported value, so sweeping is a probe, not a guess about the
// ABI: every value is passed through the same declared signature.
constexpr int kFirstVersion = 0x13;
constexpr int kLastVersion = 0x20;

const char* const kDefaultProjectId = "7b3f0e2a-4c51-4f36-9d0a-6b7e2c9a1f54";

const float kOutputMarker[4] = {0.25f, 0.5f, 0.75f, 1.0f};

D3D12_HEAP_PROPERTIES HeapProperties(D3D12_HEAP_TYPE type);

const D3D12_HEAP_PROPERTIES kDefaultHeap = HeapProperties(D3D12_HEAP_TYPE_DEFAULT);
const D3D12_HEAP_PROPERTIES kUploadHeap = HeapProperties(D3D12_HEAP_TYPE_UPLOAD);
const D3D12_HEAP_PROPERTIES kReadbackHeap = HeapProperties(D3D12_HEAP_TYPE_READBACK);

constexpr UINT64 kTextureRowAlignment = 256;

UINT64 AlignUp(UINT64 value, UINT64 alignment) {
    return (value + alignment - 1) & ~(alignment - 1);
}

std::string HResultText(const char* what, HRESULT hr) {
    char buffer[256];
    std::snprintf(buffer, sizeof(buffer), "%s failed, hr=0x%08lX", what,
                  static_cast<unsigned long>(hr));
    return buffer;
}

std::string HexVersion(int version) {
    char buffer[16];
    std::snprintf(buffer, sizeof(buffer), "0x%02X", version);
    return buffer;
}

std::wstring Widen(const std::string& text) {
    if (text.empty()) return {};
    const int needed = MultiByteToWideChar(CP_UTF8, 0, text.c_str(), -1, nullptr, 0);
    if (needed <= 0) return {};
    std::wstring wide(static_cast<size_t>(needed), L'\0');
    MultiByteToWideChar(CP_UTF8, 0, text.c_str(), -1, wide.data(), needed);
    if (!wide.empty() && wide.back() == L'\0') wide.pop_back();
    return wide;
}

std::string Narrow(const std::wstring& text) {
    if (text.empty()) return {};
    const int needed = WideCharToMultiByte(CP_UTF8, 0, text.c_str(), -1, nullptr, 0, nullptr, nullptr);
    if (needed <= 0) return {};
    std::string narrow(static_cast<size_t>(needed), '\0');
    WideCharToMultiByte(CP_UTF8, 0, text.c_str(), -1, narrow.data(), needed, nullptr, nullptr);
    if (!narrow.empty() && narrow.back() == '\0') narrow.pop_back();
    return narrow;
}

bool FileExists(const std::wstring& path) {
    const DWORD attributes = GetFileAttributesW(path.c_str());
    return attributes != INVALID_FILE_ATTRIBUTES && (attributes & FILE_ATTRIBUTE_DIRECTORY) == 0;
}

bool DirectoryExists(const std::wstring& path) {
    const DWORD attributes = GetFileAttributesW(path.c_str());
    return attributes != INVALID_FILE_ATTRIBUTES && (attributes & FILE_ATTRIBUTE_DIRECTORY) != 0;
}

// LoadLibraryEx with LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR rejects a relative path
// (error 87). The picker hands over an absolute folder; a hand-run CLI may not,
// so every path is resolved before it reaches the loader.
std::wstring AbsolutePath(const std::wstring& path) {
    if (path.empty()) return {};
    const DWORD needed = GetFullPathNameW(path.c_str(), 0, nullptr, nullptr);
    if (needed == 0) return path;
    std::wstring full(static_cast<size_t>(needed), L'\0');
    const DWORD written = GetFullPathNameW(path.c_str(), needed, full.data(), nullptr);
    if (written == 0 || written >= needed) return path;
    full.resize(written);
    return full;
}

HMODULE LoadRuntimeModule(const std::wstring& path) {
    return LoadLibraryExW(path.c_str(), nullptr,
                          LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_DEFAULT_DIRS);
}

// The driver's NGX core. This is a component of the installed display driver,
// not of this application: it is located in place and loaded, never copied.
std::wstring FindDriverCore() {
    wchar_t windowsDirectory[MAX_PATH]{};
    if (GetWindowsDirectoryW(windowsDirectory, MAX_PATH) == 0) return {};
    const std::filesystem::path repository =
        std::filesystem::path(windowsDirectory) / L"System32" / L"DriverStore" / L"FileRepository";
    std::error_code error;
    if (!std::filesystem::is_directory(repository, error)) return {};

    for (const auto& entry : std::filesystem::directory_iterator(repository, error)) {
        if (error) break;
        if (!entry.is_directory(error)) continue;
        const std::wstring name = entry.path().filename().wstring();
        if (name.rfind(L"nv_dispi.inf_amd64_", 0) != 0) continue;
        const std::filesystem::path candidate = entry.path() / L"_nvngx.dll";
        if (FileExists(candidate.wstring())) return candidate.wstring();
    }
    return {};
}

template <size_t N>
void Collect(HMODULE module, const char* const (&names)[N], std::vector<NgxExport>& out) {
    for (const char* name : names) {
        out.push_back(NgxExport{name, module != nullptr && GetProcAddress(module, name) != nullptr});
    }
}

template <typename T>
T ResolveModule(HMODULE module, const char* name) {
    return module == nullptr ? nullptr : reinterpret_cast<T>(GetProcAddress(module, name));
}

bool AllPresent(const std::vector<NgxExport>& exports, const char* const* names, size_t count) {
    for (size_t i = 0; i < count; ++i) {
        bool found = false;
        for (const auto& entry : exports) {
            if (entry.name == names[i] && entry.present) {
                found = true;
                break;
            }
        }
        if (!found) return false;
    }
    return true;
}

// ---------------------------------------------------------------------------
// SEH wrappers. Third-party code may fault; a fault has to become a result code
// in this process, not a dead player. Each wrapper has a trivial body so MSVC
// does not reject the __try under /EHsc (C2712).
// ---------------------------------------------------------------------------

NgxResult SafeInitExt(InitExt fn, unsigned long long appId, const wchar_t* path,
                      ID3D12Device* device, int version, DWORD& exception,
                      const void* commonInfo = nullptr) {
    exception = 0;
    __try {
        return fn(appId, path, device, version, commonInfo);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        exception = GetExceptionCode();
        return 0;
    }
}

NgxResult SafeInitProjectId(InitProjectId fn, const char* projectId, const wchar_t* path,
                            ID3D12Device* device, int version, DWORD& exception,
                            const void* commonInfo = nullptr) {
    exception = 0;
    __try {
        return fn(projectId, 0 /* NVSDK_NGX_ENGINE_TYPE_CUSTOM */, "0.1", path, device, version,
                  commonInfo);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        exception = GetExceptionCode();
        return 0;
    }
}

NgxResult SafeAllocate(AllocateParameters fn, NgxParameter** parameters, DWORD& exception) {
    exception = 0;
    __try {
        return fn(parameters);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        exception = GetExceptionCode();
        return 0;
    }
}

NgxResult SafeCapabilities(GetCapabilityParameters fn, NgxParameter** parameters, DWORD& exception) {
    exception = 0;
    __try {
        return fn(parameters);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        exception = GetExceptionCode();
        return 0;
    }
}

NgxResult SafeCreate(CreateFeature fn, ID3D12GraphicsCommandList* list, int feature,
                     NgxParameter* parameters, NgxHandle** handle, DWORD& exception) {
    exception = 0;
    __try {
        return fn(list, feature, parameters, handle);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        exception = GetExceptionCode();
        return 0;
    }
}

NgxResult SafeEvaluate(EvaluateFeature fn, ID3D12GraphicsCommandList* list, const NgxHandle* handle,
                       const NgxParameter* parameters, DWORD& exception) {
    exception = 0;
    __try {
        return fn(list, handle, parameters, nullptr);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        exception = GetExceptionCode();
        return 0;
    }
}

NgxResult SafeRelease(ReleaseFeature fn, NgxHandle* handle) {
    if (!fn || !handle) return 0;
    __try {
        return fn(handle);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return 0;
    }
}

NgxResult SafeDestroyParameters(DestroyParameters fn, NgxParameter* parameters) {
    if (!fn || !parameters) return 0;
    __try {
        return fn(parameters);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return 0;
    }
}

NgxResult SafeShutdown(Shutdown1 fn, ID3D12Device* device) {
    if (!fn || !device) return 0;
    __try {
        return fn(device);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return 0;
    }
}

void SafeFreeModule(HMODULE module) {
    if (!module) return;
    __try {
        FreeLibrary(module);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        // A driver component that faults on unload must not turn a clean end of
        // session into a crash after the result was already reported.
    }
}

// ---------------------------------------------------------------------------
// FP16 helpers. The NR contract is RGBA16F colour in and out; the player gives
// tightly packed BGRA8. Conversion stays on the CPU so the GPU path contains
// only upload, NGX and readback -- no extra shader that could be mistaken for
// the effect.
// ---------------------------------------------------------------------------

uint16_t FloatToHalf(float value) {
    uint32_t bits = 0;
    std::memcpy(&bits, &value, sizeof(bits));
    const uint32_t sign = (bits >> 16) & 0x8000u;
    int exponent = static_cast<int>((bits >> 23) & 0xFFu) - 127 + 15;
    uint32_t mantissa = bits & 0x7FFFFFu;

    if (exponent <= 0) {
        if (exponent < -10) return static_cast<uint16_t>(sign);
        mantissa |= 0x800000u;
        const uint32_t shift = static_cast<uint32_t>(14 - exponent);
        return static_cast<uint16_t>(sign | (mantissa >> shift));
    }
    if (exponent >= 31) return static_cast<uint16_t>(sign | 0x7C00u);
    return static_cast<uint16_t>(sign | (static_cast<uint32_t>(exponent) << 10) |
                                 (mantissa >> 13));
}

float HalfToFloat(uint16_t value) {
    const uint32_t sign = static_cast<uint32_t>(value & 0x8000u) << 16;
    const uint32_t exponent = (value >> 10) & 0x1Fu;
    uint32_t mantissa = value & 0x3FFu;

    uint32_t bits;
    if (exponent == 0) {
        if (mantissa == 0) {
            bits = sign;
        } else {
            int shift = 0;
            while ((mantissa & 0x400u) == 0) {
                mantissa <<= 1;
                ++shift;
            }
            mantissa &= 0x3FFu;
            const int e = 127 - 15 - shift + 1;
            bits = sign | (static_cast<uint32_t>(e) << 23) | (mantissa << 13);
        }
    } else if (exponent == 31) {
        bits = sign | 0x7F800000u | (mantissa << 13);
    } else {
        const int e = static_cast<int>(exponent) - 15 + 127;
        bits = sign | (static_cast<uint32_t>(e) << 23) | (mantissa << 13);
    }
    float result = 0.0f;
    std::memcpy(&result, &bits, sizeof(result));
    return result;
}

void BarrierTransition(ID3D12GraphicsCommandList* list, ID3D12Resource* resource,
                       D3D12_RESOURCE_STATES before, D3D12_RESOURCE_STATES after) {
    if (before == after) return;
    D3D12_RESOURCE_BARRIER barrier{};
    barrier.Type = D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
    barrier.Flags = D3D12_RESOURCE_BARRIER_FLAG_NONE;
    barrier.Transition.pResource = resource;
    barrier.Transition.Subresource = D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES;
    barrier.Transition.StateBefore = before;
    barrier.Transition.StateAfter = after;
    list->ResourceBarrier(1, &barrier);
}

D3D12_HEAP_PROPERTIES HeapProperties(D3D12_HEAP_TYPE type) {
    D3D12_HEAP_PROPERTIES properties{};
    properties.Type = type;
    properties.CPUPageProperty = D3D12_CPU_PAGE_PROPERTY_UNKNOWN;
    properties.MemoryPoolPreference = D3D12_MEMORY_POOL_UNKNOWN;
    properties.CreationNodeMask = 1;
    properties.VisibleNodeMask = 1;
    return properties;
}

D3D12_RESOURCE_DESC TextureDesc(uint32_t width, uint32_t height) {
    D3D12_RESOURCE_DESC desc{};
    desc.Dimension = D3D12_RESOURCE_DIMENSION_TEXTURE2D;
    desc.Alignment = 0;
    desc.Width = width;
    desc.Height = height;
    desc.DepthOrArraySize = 1;
    desc.MipLevels = 1;
    desc.Format = DXGI_FORMAT_R16G16B16A16_FLOAT;
    desc.SampleDesc.Count = 1;
    desc.SampleDesc.Quality = 0;
    desc.Layout = D3D12_TEXTURE_LAYOUT_UNKNOWN;
    desc.Flags = D3D12_RESOURCE_FLAG_ALLOW_UNORDERED_ACCESS;
    return desc;
}

D3D12_RESOURCE_DESC BufferDesc(UINT64 bytes) {
    D3D12_RESOURCE_DESC desc{};
    desc.Dimension = D3D12_RESOURCE_DIMENSION_BUFFER;
    desc.Alignment = 0;
    desc.Width = bytes;
    desc.Height = 1;
    desc.DepthOrArraySize = 1;
    desc.MipLevels = 1;
    desc.Format = DXGI_FORMAT_UNKNOWN;
    desc.SampleDesc.Count = 1;
    desc.SampleDesc.Quality = 0;
    desc.Layout = D3D12_TEXTURE_LAYOUT_ROW_MAJOR;
    desc.Flags = D3D12_RESOURCE_FLAG_NONE;
    return desc;
}

void SetCreationParameters(NgxParameter* parameters) {
    // The keys are the DLSS-NR interface, not the DLSS-SR one: the community CLI
    // that ran feature 18 passes only DLSSNR.* keys, with Color and Output and
    // no depth or motion vectors. Setting depth here would declare a resource
    // the NR contract does not consume.
    parameters->Set("DLSSNR.Enabled", 1);
    parameters->Set("DLSSNR.Reset", 1);
    parameters->Set("DLSSNR.Style", 1);
    parameters->Set("DLSSNR.Hint.Render.Preset", 3);
    parameters->Set("DLSSNR.Intensity", 1.0f);
    parameters->Set("DLSSNR.LocalToneStrength", 1.0f);
    parameters->Set("DLSSNR.LocalStructureStrength", 1.0f);
    parameters->Set("DLSSNR.SkinStructureStrength", -1.0f);
    parameters->Set("DLSSNR.UseAutoMask", 0u);
    parameters->Set("DLSSNR.UICorrection", 0);
    parameters->Set("DLSSNR.DepthInverted", 1);
    parameters->Set("DLSSNR.ScalingRatio", 1.0f);
    parameters->Set("DLSSNR.MVecScaleX", 1.0f);
    parameters->Set("DLSSNR.MVecScaleY", 1.0f);
}

void SetFrameParameters(NgxParameter* parameters, uint32_t width, uint32_t height,
                        ID3D12Resource* color, ID3D12Resource* output, bool reset,
                        int style, int preset, int intensityPercent) {
    parameters->Set("DLSSNR.Width", static_cast<unsigned int>(width));
    parameters->Set("DLSSNR.Height", static_cast<unsigned int>(height));
    parameters->Set("DLSSNR.Color", color);
    parameters->Set("DLSSNR.Output", output);
    // The NR CLI also registers the output as the back buffer; it is the same
    // resource, and the runtime reads it for its display-referred path.
    parameters->Set("DLSSNR.Backbuffer", output);
    parameters->Set("DLSSNR.ColorSubrectBaseX", 0);
    parameters->Set("DLSSNR.ColorSubrectBaseY", 0);
    parameters->Set("DLSSNR.ColorSubrectWidth", static_cast<int>(width));
    parameters->Set("DLSSNR.ColorSubrectHeight", static_cast<int>(height));
    parameters->Set("DLSSNR.OutputSubrectBaseX", 0);
    parameters->Set("DLSSNR.OutputSubrectBaseY", 0);
    parameters->Set("DLSSNR.OutputSubrectWidth", static_cast<int>(width));
    parameters->Set("DLSSNR.OutputSubrectHeight", static_cast<int>(height));
    parameters->Set("DLSSNR.Reset", reset ? 1 : 0);
    parameters->Set("DLSSNR.Style", style);
    parameters->Set("DLSSNR.Hint.Render.Preset", preset);
    parameters->Set("DLSSNR.Intensity",
                    static_cast<float>(std::clamp(intensityPercent, 0, 100)) / 100.0f);
}

}  // namespace

// ---------------------------------------------------------------------------
// Probe
// ---------------------------------------------------------------------------

namespace {

void ProbeCoreFacts(NgxProbe& probe, const std::string& coreOverride, bool allowCoreOverride) {
    // Core: the driver's own component. An override exists only for the
    // contract test, where the stub stands in for both core and model; a
    // production probe must never take one from an arbitrary path.
    std::wstring corePath;
    if (allowCoreOverride && !coreOverride.empty()) {
        corePath = AbsolutePath(Widen(coreOverride));
        probe.corePath = Narrow(corePath);
    } else {
        corePath = FindDriverCore();
        probe.corePath = Narrow(corePath);
    }

    probe.coreFound = !corePath.empty() && FileExists(corePath);
    probe.coreOk = false;
    if (probe.coreFound) {
        HMODULE core = LoadRuntimeModule(corePath);
        probe.coreLoadable = core != nullptr;
        if (!core) {
            probe.coreLoadError = "LoadLibraryEx failed, GetLastError=" + std::to_string(GetLastError());
            Collect(nullptr, kCoreRequiredExports, probe.coreExports);
            Collect(nullptr, kCoreOptionalExports, probe.coreExports);
        } else {
            Collect(core, kCoreRequiredExports, probe.coreExports);
            Collect(core, kCoreOptionalExports, probe.coreExports);
            FreeLibrary(core);
        }
    }

    if (!probe.coreFound) {
        probe.status = "core-missing";
        probe.detail = "the driver's NGX core (_nvngx.dll) was not found";
    } else if (!probe.coreLoadable) {
        probe.status = "core-unloadable";
        probe.detail = probe.coreLoadError;
    } else if (!AllPresent(probe.coreExports, kCoreRequiredExports,
                           sizeof(kCoreRequiredExports) / sizeof(kCoreRequiredExports[0]))) {
        probe.status = "core-incomplete";
        probe.detail = "the NGX core is missing entry points this backend calls";
    } else {
        probe.coreOk = true;
        probe.status.clear();
    }
}

}  // namespace

NgxProbe ProbeNgxCore(const std::string& coreOverride, bool allowCoreOverride) {
    NgxProbe probe;
    probe.compiled = kNgxBackendCompiled;
    probe.feature = kNgxNeuralRenderingFeatureId;
    ProbeCoreFacts(probe, coreOverride, allowCoreOverride);
    if (probe.coreOk) probe.detail = "the driver's NGX core exports the entry points this backend calls";
    return probe;
}

NgxProbe ProbeNgx(const std::string& runtimePath, const std::string& coreOverride,
                  bool allowCoreOverride) {
    NgxProbe probe;
    probe.compiled = kNgxBackendCompiled;
    probe.feature = kNgxNeuralRenderingFeatureId;
    ProbeCoreFacts(probe, coreOverride, allowCoreOverride);

    // Model: the user's file, in the folder they chose. It is resolved by the
    // name NGX itself looks for.
    if (runtimePath.empty()) {
        if (probe.coreOk) {
            probe.status = "runtime-missing";
            probe.detail = "no runtime folder has been chosen";
        }
        return probe;
    }

    const std::wstring wideRuntime = AbsolutePath(Widen(runtimePath));
    std::wstring modelPath;
    if (DirectoryExists(wideRuntime)) {
        modelPath = (std::filesystem::path(wideRuntime) / L"nvngx_dlssnr.dll").wstring();
    } else if (FileExists(wideRuntime)) {
        modelPath = wideRuntime;
    }
    probe.modelPath = Narrow(modelPath);
    probe.modelPresent = !modelPath.empty() && FileExists(modelPath);

    if (!probe.modelPresent) {
        if (probe.status.empty()) {
            probe.status = "runtime-missing";
            probe.detail = "the folder holds no nvngx_dlssnr.dll";
        }
        return probe;
    }

    HMODULE model = LoadRuntimeModule(modelPath);
    probe.modelLoadable = model != nullptr;
    if (!model) {
        probe.modelLoadError = "LoadLibraryEx failed, GetLastError=" + std::to_string(GetLastError());
        Collect(nullptr, kModelRequiredExports, probe.modelExports);
        Collect(nullptr, kModelOptionalExports, probe.modelExports);
        if (probe.status.empty()) {
            probe.status = "runtime-unloadable";
            probe.detail = probe.modelLoadError;
        }
        return probe;
    }
    Collect(model, kModelRequiredExports, probe.modelExports);
    Collect(model, kModelOptionalExports, probe.modelExports);
    probe.modelContractStub = GetProcAddress(model, "DLSS5_ContractStub") != nullptr;
    FreeLibrary(model);

    const bool modelHasEntries = AllPresent(
        probe.modelExports, kModelRequiredExports,
        sizeof(kModelRequiredExports) / sizeof(kModelRequiredExports[0]));
    if (!modelHasEntries) {
        if (probe.status.empty()) {
            probe.status = "runtime-without-ngx-exports";
            probe.detail = "this file is a forwarder, not the Neural Rendering runtime";
        }
        return probe;
    }

    if (probe.status.empty()) {
        probe.status = "ready";
        probe.detail = "driver NGX core and a model with the feature-18 entry points were both found";
    }
    return probe;
}

// ---------------------------------------------------------------------------
// Session
// ---------------------------------------------------------------------------

struct NgxBackend::Impl {
    HMODULE core = nullptr;
    HMODULE model = nullptr;
    bool hasModel = false;
    std::wstring corePath;
    std::wstring modelPath;
    std::wstring runtimeDirectory;

    InitExt initExt = nullptr;
    InitProjectId initProjectId = nullptr;
    AllocateParameters allocate = nullptr;
    GetCapabilityParameters capabilities = nullptr;
    DestroyParameters destroyParameters = nullptr;
    CreateFeature coreCreate = nullptr;
    EvaluateFeature coreEvaluate = nullptr;
    ReleaseFeature coreRelease = nullptr;
    Shutdown1 shutdown1 = nullptr;

    CreateFeature modelCreate = nullptr;
    EvaluateFeature modelEvaluate = nullptr;
    ReleaseFeature modelRelease = nullptr;
    InitExt modelInit = nullptr;

    CreateFeature create = nullptr;
    EvaluateFeature evaluate = nullptr;
    ReleaseFeature release = nullptr;

    ComPtr<ID3D12Device> device;
    ComPtr<ID3D12CommandQueue> queue;
    ComPtr<ID3D12CommandAllocator> allocator;
    ComPtr<ID3D12GraphicsCommandList> list;
    ComPtr<ID3D12Fence> fence;
    HANDLE fenceEvent = nullptr;
    UINT64 fenceValue = 0;

    ComPtr<ID3D12Resource> color;
    ComPtr<ID3D12Resource> output;
    ComPtr<ID3D12Resource> upload;
    ComPtr<ID3D12Resource> readback;
    ComPtr<ID3D12DescriptorHeap> uavHeap;
    UINT textureBytes = 0;
    UINT uploadPitch = 0;
    uint32_t width = 0;
    uint32_t height = 0;
    bool colorEverUploaded = false;

    NgxParameter* parameters = nullptr;
    NgxHandle* handle = nullptr;
    bool sessionOpen = false;
    bool ngxInitialized = false;
    // Shutdown1 is called for the stub core, where the whole sequence is the
    // contract being tested. On the installed 621.47 driver core it faults at
    // process teardown (observed: 0xC0000005, after the session has already
    // answered), so the real-core path records a skipped shutdown and lets
    // process exit reclaim the session rather than dying on the way out.
    bool shutdownSafe = false;
    uint64_t evaluations = 0;

    ~Impl() {
        if (handle && release) {
            SafeRelease(release, handle);
            handle = nullptr;
        }
        if (parameters) {
            SafeDestroyParameters(destroyParameters, parameters);
            parameters = nullptr;
        }
        if (ngxInitialized) {
            if (shutdownSafe) SafeShutdown(shutdown1, device.Get());
            ngxInitialized = false;
        }
        if (fenceEvent) CloseHandle(fenceEvent);
        SafeFreeModule(model);
        SafeFreeModule(core);
    }
};

NgxBackend::NgxBackend() : m_impl(new Impl()) {}

NgxBackend::~NgxBackend() {
    if (!m_impl) return;
    Close();
    delete m_impl;
    m_impl = nullptr;
}

void NgxBackend::Close() {
    if (!m_impl) return;
    Impl& impl = *m_impl;
    if (impl.handle && impl.release) {
        const NgxResult result = SafeRelease(impl.release, impl.handle);
        Record("release", result, "");
        impl.handle = nullptr;
    }
    if (impl.parameters) {
        const NgxResult result = SafeDestroyParameters(impl.destroyParameters, impl.parameters);
        Record("destroy-parameters", result, "");
        impl.parameters = nullptr;
    }
    if (impl.ngxInitialized) {
        if (impl.shutdownSafe) {
            const NgxResult result = SafeShutdown(impl.shutdown1, impl.device.Get());
            Record("shutdown", result, "");
        } else {
            Record("shutdown", 0,
                   "skipped for the driver core: Shutdown1 is not called on a core that faults "
                   "during teardown; process exit reclaims the session");
        }
        impl.ngxInitialized = false;
    }
    impl.sessionOpen = false;
}

void NgxBackend::Record(const std::string& step, int result, const std::string& detail) {
    m_steps.push_back(NgxStep{step, result, detail});
}

bool NgxBackend::Open(const NgxOptions& options, std::string& error) {
    m_options = options;
    m_steps.clear();
    if (m_options.projectId.empty()) m_options.projectId = kDefaultProjectId;
    Impl& impl = *m_impl;

    const NgxProbe probe =
        m_options.coreOnly
            ? ProbeNgxCore(options.contractTest ? options.coreOverride : std::string(),
                           options.contractTest)
            : ProbeNgx(options.runtimePath,
                       options.contractTest ? options.coreOverride : std::string(),
                       options.contractTest);
    m_contractModel = probe.modelContractStub;
    impl.shutdownSafe = m_options.contractTest || probe.modelContractStub;
    if (m_options.coreOnly) {
        if (!probe.coreOk) {
            error = "the driver's NGX core is not usable: " + probe.status +
                    (probe.detail.empty() ? std::string() : " (" + probe.detail + ")");
            Record("probe-core", 0, probe.status);
            return false;
        }
    } else if (probe.status != "ready") {
        error = "NGX backend is not ready: " + probe.status +
                (probe.detail.empty() ? std::string() : " (" + probe.detail + ")");
        Record("probe", 0, probe.status);
        return false;
    }
    if (!m_options.coreOnly && probe.modelContractStub && !m_options.contractTest) {
        // The stub's CreateFeature consumes the stub's parameter object, not the
        // core's. Mixing them would call a test DLL with a real parameter block;
        // that combination is never a valid session.
        error = "the payload is the contract stub; it can only run with --contract-test";
        Record("probe", 0, "contract stub without --contract-test");
        return false;
    }
    impl.corePath = AbsolutePath(Widen(probe.corePath));
    impl.modelPath = AbsolutePath(Widen(probe.modelPath));
    impl.runtimeDirectory =
        m_options.coreOnly ? std::filesystem::current_path().wstring()
                           : std::filesystem::path(impl.modelPath).parent_path().wstring();

    impl.core = LoadRuntimeModule(impl.corePath);
    if (!impl.core) {
        error = "the NGX core could not be loaded (GetLastError=" +
                std::to_string(GetLastError()) + ")";
        Record("load-core", 0, error);
        return false;
    }
    Record("load-core", 1, probe.corePath);

    if (!m_options.coreOnly) {
        // Whether the model is loaded here or by the core is decided after the
        // core's exports are resolved: a core that can create feature 18 loads
        // the model itself, and preloading it would hide which of the two
        // actually did.
        impl.hasModel = true;
    }

    impl.initExt = ResolveModule<InitExt>(impl.core, "NVSDK_NGX_D3D12_Init_Ext");
    impl.initProjectId = ResolveModule<InitProjectId>(impl.core, "NVSDK_NGX_D3D12_Init_ProjectID");
    impl.allocate = ResolveModule<AllocateParameters>(impl.core, "NVSDK_NGX_D3D12_AllocateParameters");
    impl.capabilities =
        ResolveModule<GetCapabilityParameters>(impl.core, "NVSDK_NGX_D3D12_GetCapabilityParameters");
    impl.destroyParameters =
        ResolveModule<DestroyParameters>(impl.core, "NVSDK_NGX_D3D12_DestroyParameters");
    impl.coreCreate = ResolveModule<CreateFeature>(impl.core, "NVSDK_NGX_D3D12_CreateFeature");
    impl.coreEvaluate = ResolveModule<EvaluateFeature>(impl.core, "NVSDK_NGX_D3D12_EvaluateFeature");
    impl.coreRelease = ResolveModule<ReleaseFeature>(impl.core, "NVSDK_NGX_D3D12_ReleaseFeature");
    impl.shutdown1 = ResolveModule<Shutdown1>(impl.core, "NVSDK_NGX_D3D12_Shutdown1");

    impl.modelCreate = ResolveModule<CreateFeature>(impl.model, "NVSDK_NGX_D3D12_CreateFeature");
    impl.modelEvaluate = ResolveModule<EvaluateFeature>(impl.model, "NVSDK_NGX_D3D12_EvaluateFeature");
    impl.modelRelease = ResolveModule<ReleaseFeature>(impl.model, "NVSDK_NGX_D3D12_ReleaseFeature");
    impl.modelInit = ResolveModule<InitExt>(impl.model, "NVSDK_NGX_D3D12_Init_Ext");

    if (!impl.initExt || !impl.allocate || !impl.destroyParameters || !impl.coreCreate ||
        !impl.coreEvaluate || !impl.coreRelease || !impl.shutdown1) {
        error = "the NGX core is missing entry points this backend calls";
        Record("resolve-core", 0, error);
        return false;
    }
    Record("resolve-core", 1, "");

    // The model itself is loaded only when the core cannot create the feature or
    // when the caller asked for the payload's own entry points: on the normal
    // route the core loads and dispatches to the payload it finds in the
    // session's path list.
    const bool wantsModelRoute = m_options.route == "model";
    if (impl.hasModel && (wantsModelRoute || !impl.coreCreate)) {
        impl.model = LoadRuntimeModule(impl.modelPath);
        if (!impl.model) {
            error = "the runtime could not be loaded (GetLastError=" +
                    std::to_string(GetLastError()) + ")";
            Record("load-model", 0, error);
            return false;
        }
        Record("load-model", 1, probe.modelPath);
        impl.modelCreate = ResolveModule<CreateFeature>(impl.model, "NVSDK_NGX_D3D12_CreateFeature");
        impl.modelEvaluate =
            ResolveModule<EvaluateFeature>(impl.model, "NVSDK_NGX_D3D12_EvaluateFeature");
        impl.modelRelease = ResolveModule<ReleaseFeature>(impl.model, "NVSDK_NGX_D3D12_ReleaseFeature");
        impl.modelInit = ResolveModule<InitExt>(impl.model, "NVSDK_NGX_D3D12_Init_Ext");
    } else if (impl.hasModel) {
        Record("model", 1, probe.modelPath + " (left to the core to load)");
    }

    // Feature 18 is created by the driver's core, which loads the model itself
    // from the session's path and dispatches to it. Calling the model's own
    // CreateFeature instead bypasses that dispatch, and a real
    // `nvngx_dlssnr.dll` answers such a direct call with 0xBAD00002
    // (FAIL_PlatformError) because the caller is not the core it expects:
    // measured on this machine with 310.9.16, and the same sentence appears in
    // the two upstream projects that run feature 18 (`dlss5-video-player`
    // troubleshooting: "feature 18 create failed with 0xbad00002"; `dlss5-nr-player`
    // needs a caller shim for exactly this reason). The core's exports are
    // therefore the route; the model's stay as the fallback for a payload that
    // only registers itself as a layer.
    const bool modelRoute = wantsModelRoute && impl.modelCreate != nullptr;
    impl.create = modelRoute ? impl.modelCreate : impl.coreCreate;
    impl.evaluate = modelRoute ? impl.modelEvaluate : impl.coreEvaluate;
    impl.release = modelRoute ? impl.modelRelease : impl.coreRelease;
    Record("route", 1, modelRoute ? "model" : "core");

    // --- device ------------------------------------------------------------
    ComPtr<IDXGIFactory6> factory;
    HRESULT hr = CreateDXGIFactory2(0, IID_PPV_ARGS(&factory));
    if (FAILED(hr)) {
        error = HResultText("CreateDXGIFactory2", hr);
        Record("device", 0, error);
        return false;
    }

    ComPtr<IDXGIAdapter1> chosen;
    ComPtr<IDXGIAdapter1> fallback;
    for (UINT index = 0;; ++index) {
        ComPtr<IDXGIAdapter1> adapter;
        if (factory->EnumAdapters1(index, &adapter) == DXGI_ERROR_NOT_FOUND) break;
        DXGI_ADAPTER_DESC1 desc{};
        if (FAILED(adapter->GetDesc1(&desc))) continue;
        if (desc.Flags & DXGI_ADAPTER_FLAG_SOFTWARE) continue;
        if (!fallback) fallback = adapter;
        if (desc.VendorId == 0x10DE) {
            chosen = adapter;
            break;
        }
    }
    if (!chosen) chosen = fallback;
    if (!chosen) {
        error = "no hardware adapter was enumerated";
        Record("device", 0, error);
        return false;
    }

    DXGI_ADAPTER_DESC1 chosenDesc{};
    chosen->GetDesc1(&chosenDesc);
    m_vendorId = chosenDesc.VendorId;
    m_adapterName = Narrow(chosenDesc.Description);

    hr = D3D12CreateDevice(chosen.Get(), D3D_FEATURE_LEVEL_11_0, IID_PPV_ARGS(&impl.device));
    if (FAILED(hr)) {
        error = HResultText("D3D12CreateDevice", hr);
        Record("device", 0, error);
        return false;
    }

    D3D12_COMMAND_QUEUE_DESC queueDesc{};
    queueDesc.Type = D3D12_COMMAND_LIST_TYPE_DIRECT;
    hr = impl.device->CreateCommandQueue(&queueDesc, IID_PPV_ARGS(&impl.queue));
    if (FAILED(hr)) {
        error = HResultText("CreateCommandQueue", hr);
        Record("device", 0, error);
        return false;
    }
    hr = impl.device->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT,
                                             IID_PPV_ARGS(&impl.allocator));
    if (FAILED(hr)) {
        error = HResultText("CreateCommandAllocator", hr);
        Record("device", 0, error);
        return false;
    }
    hr = impl.device->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, impl.allocator.Get(),
                                        nullptr, IID_PPV_ARGS(&impl.list));
    if (FAILED(hr)) {
        error = HResultText("CreateCommandList", hr);
        Record("device", 0, error);
        return false;
    }
    impl.list->Close();
    hr = impl.device->CreateFence(0, D3D12_FENCE_FLAG_NONE, IID_PPV_ARGS(&impl.fence));
    if (FAILED(hr)) {
        error = HResultText("CreateFence", hr);
        Record("device", 0, error);
        return false;
    }
    impl.fenceEvent = CreateEventW(nullptr, FALSE, FALSE, nullptr);
    if (!impl.fenceEvent) {
        error = "CreateEvent failed";
        Record("device", 0, error);
        return false;
    }
    Record("device", 1, m_adapterName);

    // --- session -----------------------------------------------------------
    // The core is told where the feature DLLs live, both as its data path
    // argument and as an explicit path list, which is what the working callers
    // pass. `host64\` is searched too because the packaged runtimes ship their
    // helper there; it is optional and only added when it exists.
    const std::wstring host64 = impl.runtimeDirectory + L"\\host64";
    const wchar_t* paths[2] = {impl.runtimeDirectory.c_str(), host64.c_str()};
    NgxFeatureCommonInfo commonInfo;
    commonInfo.PathListInfo.Path = paths;
    commonInfo.PathListInfo.Length = DirectoryExists(host64) ? 2u : 1u;
    Record("path-list", 1,
           Narrow(std::wstring(paths[0])) +
               (commonInfo.PathListInfo.Length == 2 ? " + host64" : ""));

    if (!m_options.logPath.empty()) {
        if (g_ngxLogFile == nullptr) {
            FILE* opened = nullptr;
            const std::wstring target = Widen(m_options.logPath);
            if (_wfopen_s(&opened, target.c_str(), L"a") == 0) g_ngxLogFile = opened;
        }
        commonInfo.LoggingInfo.Level = kNgxLoggingOn;
        commonInfo.LoggingInfo.Callback = &NgxLogSink;
        Record("ngx-log", g_ngxLogFile ? 1 : 0, m_options.logPath);
    }

    bool initialized = false;
    int usedVersion = 0;
    if (impl.initProjectId) {
        for (int version = kFirstVersion; version <= kLastVersion && !initialized; ++version) {
            DWORD exception = 0;
            const NgxResult result =
                SafeInitProjectId(impl.initProjectId, m_options.projectId.c_str(),
                                  impl.runtimeDirectory.c_str(), impl.device.Get(), version,
                                  exception, &commonInfo);
            if (exception != 0) {
                Record("init-projectid", 0,
                       "faulted 0x" + std::to_string(static_cast<unsigned long>(exception)));
                break;
            }
            Record("init-projectid", result, "version=" + HexVersion(version));
            if (result == NgxSuccess) {
                initialized = true;
                usedVersion = version;
            }
        }
    }
    if (!initialized) {
        for (int version = kFirstVersion; version <= kLastVersion && !initialized; ++version) {
            DWORD exception = 0;
            const NgxResult result =
                SafeInitExt(impl.initExt, m_options.appId, impl.runtimeDirectory.c_str(),
                            impl.device.Get(), version, exception, &commonInfo);
            if (exception != 0) {
                Record("init-ext", 0,
                       "faulted 0x" + std::to_string(static_cast<unsigned long>(exception)));
                break;
            }
            Record("init-ext", result, "version=" + HexVersion(version));
            if (result == NgxSuccess) {
                initialized = true;
                usedVersion = version;
            }
        }
    }
    if (!initialized) {
        error = "no NGX session could be opened (every version was refused)";
        return false;
    }
    impl.ngxInitialized = true;
    Record("init", 1, "version=" + HexVersion(usedVersion));

    // The model may export its own init, and that is what a payload's own
    // create needs first. The version it accepts is not documented: the same
    // sweep the core gets is run here, and every answer is recorded, because
    // "refused at 0x15" and "refused at every version" are different findings.
    if (impl.modelInit && impl.modelCreate == impl.create) {
        bool modelInitialized = false;
        for (int version = kFirstVersion; version <= kLastVersion && !modelInitialized; ++version) {
            DWORD exception = 0;
            const NgxResult result =
                SafeInitExt(impl.modelInit, m_options.appId, impl.runtimeDirectory.c_str(),
                            impl.device.Get(), version, exception, &commonInfo);
            if (exception != 0) {
                Record("init-model", 0,
                       "faulted 0x" + std::to_string(static_cast<unsigned long>(exception)));
                break;
            }
            Record("init-model", result, "version=" + HexVersion(version));
            if (result == NgxSuccess) modelInitialized = true;
        }
        if (!modelInitialized) {
            Record("init-model", 0, "the payload refused every version");
        }
    } else if (impl.modelInit) {
        Record("init-model", 1, "skipped: the core initialises the model it dispatches to");
    }

    // Capability block: read, never trusted as the only answer. The community
    // evidence is explicit that the driver table can say unavailable while a
    // direct feature-18 create still works.
    if (impl.capabilities) {
        NgxParameter* caps = nullptr;
        DWORD exception = 0;
        const NgxResult result = SafeCapabilities(impl.capabilities, &caps, exception);
        Record("capabilities", result, exception != 0 ? "faulted" : "");
        if (result == NgxSuccess && caps) {
            m_queriedCapability = true;
            int value = 0;
            if (caps->Get("DLSSNR.Available", &value) == NgxSuccess) m_neuralAvailable = value != 0;
            value = 0;
            if (caps->Get("DLSSNR.NeedsUpdatedDriver", &value) == NgxSuccess) {
                m_needsUpdatedDriver = value != 0;
            }
            unsigned int major = 0, minor = 0;
            if (caps->Get("DLSSNR.MinDriverVersionMajor", &major) == NgxSuccess &&
                caps->Get("DLSSNR.MinDriverVersionMinor", &minor) == NgxSuccess) {
                m_minimumDriverMajor = major;
                m_minimumDriverMinor = minor;
            }
            int initResult = 0;
            if (caps->Get("DLSSNR.FeatureInitResult", &initResult) == NgxSuccess) {
                m_featureInitResult = initResult;
            }
        }
    }

    // --- parameters --------------------------------------------------------
    if (m_options.coreOnly) {
        // No model, no feature: this mode exists to read what the driver says
        // about Neural Rendering on this machine, and it says nothing about
        // whether a frame can be produced.
        Record("core-session", 1, "capability only");
        return true;
    }

    NgxParameter* parameters = nullptr;
    DWORD exception = 0;
    const NgxResult result = SafeAllocate(impl.allocate, &parameters, exception);
    Record("allocate", result, exception != 0 ? "faulted" : "");
    if (result != NgxSuccess || !parameters) {
        error = "AllocateParameters was refused";
        return false;
    }
    impl.parameters = parameters;
    SetCreationParameters(parameters);
    SetFrameParameters(parameters, 1, 1, nullptr, nullptr, true, m_options.style, m_options.preset,
                       m_options.intensityPercent);

    // The feature itself is created on the first frame: NGX binds a feature to a
    // resolution, and the player has not given one yet.
    impl.sessionOpen = true;
    Record("open", 1, "feature is created on the first frame");
    return true;
}

bool NgxBackend::SetIntensity(int percent, std::string& error) {
    Impl& impl = *m_impl;
    if (!impl.parameters) {
        error = "the NGX parameter block is not open";
        return false;
    }
    m_options.intensityPercent = std::clamp(percent, 0, 100);
    impl.parameters->Set("DLSSNR.Intensity",
                         static_cast<float>(m_options.intensityPercent) / 100.0f);
    Record("intensity", 1, std::to_string(m_options.intensityPercent));
    return true;
}

void NgxBackend::ReleaseTargets() {    Impl& impl = *m_impl;
    impl.color.Reset();
    impl.output.Reset();
    impl.upload.Reset();
    impl.readback.Reset();
    impl.uavHeap.Reset();
    impl.textureBytes = 0;
    impl.uploadPitch = 0;
    impl.width = 0;
    impl.height = 0;
    impl.colorEverUploaded = false;
}

bool NgxBackend::EnsureTargets(uint32_t width, uint32_t height, std::string& error) {
    Impl& impl = *m_impl;
    if (width == 0 || height == 0 || width > 16384 || height > 16384) {
        error = "frame size out of range for the NGX textures";
        return false;
    }

    const D3D12_RESOURCE_DESC texture = TextureDesc(width, height);

    // Typed UAV stores are optional per format on D3D12, and a feature that
    // writes through a typed UAV refuses to be created when the device lacks
    // them (0xBAD0000B in the community record). Reading the device's own
    // answer before asking for the feature is what separates "this device
    // cannot" from "this call is wrong".
    if (impl.width == 0 && impl.height == 0) {
        auto typedStore = [&](DXGI_FORMAT format) {
            D3D12_FEATURE_DATA_FORMAT_SUPPORT support{};
            support.Format = format;
            if (SUCCEEDED(impl.device->CheckFeatureSupport(D3D12_FEATURE_FORMAT_SUPPORT, &support,
                                                           sizeof(support)))) {
                return (support.Support2 & D3D12_FORMAT_SUPPORT2_UAV_TYPED_STORE) != 0;
            }
            return false;
        };
        std::string detail = "rgba16f=";
        detail += typedStore(DXGI_FORMAT_R16G16B16A16_FLOAT) ? "yes" : "no";
        detail += " rgba8=";
        detail += typedStore(DXGI_FORMAT_R8G8B8A8_UNORM) ? "yes" : "no";
        detail += " typedUavStore";
        Record("format-support", 1, detail);
    }

    HRESULT hr = impl.device->CreateCommittedResource(
        &kDefaultHeap, D3D12_HEAP_FLAG_NONE, &texture, D3D12_RESOURCE_STATE_COMMON, nullptr,
        IID_PPV_ARGS(&impl.color));
    if (FAILED(hr)) {
        error = HResultText("CreateCommittedResource(color)", hr);
        return false;
    }
    hr = impl.device->CreateCommittedResource(&kDefaultHeap, D3D12_HEAP_FLAG_NONE, &texture,
                                              D3D12_RESOURCE_STATE_COMMON, nullptr,
                                              IID_PPV_ARGS(&impl.output));
    if (FAILED(hr)) {
        error = HResultText("CreateCommittedResource(output)", hr);
        return false;
    }

    impl.uploadPitch = static_cast<UINT>(AlignUp(static_cast<UINT64>(width) * 8, kTextureRowAlignment));
    impl.textureBytes = impl.uploadPitch * height;
    const D3D12_RESOURCE_DESC buffer = BufferDesc(impl.textureBytes);
    hr = impl.device->CreateCommittedResource(&kUploadHeap, D3D12_HEAP_FLAG_NONE, &buffer,
                                              D3D12_RESOURCE_STATE_GENERIC_READ, nullptr,
                                              IID_PPV_ARGS(&impl.upload));
    if (FAILED(hr)) {
        error = HResultText("CreateCommittedResource(upload)", hr);
        return false;
    }
    hr = impl.device->CreateCommittedResource(&kReadbackHeap, D3D12_HEAP_FLAG_NONE, &buffer,
                                              D3D12_RESOURCE_STATE_COPY_DEST, nullptr,
                                              IID_PPV_ARGS(&impl.readback));
    if (FAILED(hr)) {
        error = HResultText("CreateCommittedResource(readback)", hr);
        return false;
    }

    D3D12_DESCRIPTOR_HEAP_DESC heapDesc{};
    heapDesc.Type = D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV;
    heapDesc.NumDescriptors = 1;
    heapDesc.Flags = D3D12_DESCRIPTOR_HEAP_FLAG_NONE;
    hr = impl.device->CreateDescriptorHeap(&heapDesc, IID_PPV_ARGS(&impl.uavHeap));
    if (FAILED(hr)) {
        error = HResultText("CreateDescriptorHeap", hr);
        return false;
    }

    D3D12_UNORDERED_ACCESS_VIEW_DESC uav{};
    uav.Format = DXGI_FORMAT_R16G16B16A16_FLOAT;
    uav.ViewDimension = D3D12_UAV_DIMENSION_TEXTURE2D;
    uav.Texture2D.MipSlice = 0;
    uav.Texture2D.PlaneSlice = 0;
    impl.device->CreateUnorderedAccessView(impl.output.Get(), nullptr, &uav,
                                           impl.uavHeap->GetCPUDescriptorHandleForHeapStart());

    impl.width = width;
    impl.height = height;
    impl.colorEverUploaded = false;
    Record("targets", 1, std::to_string(width) + "x" + std::to_string(height));
    return true;
}

bool NgxBackend::WaitForGpu(std::string& error) {
    Impl& impl = *m_impl;
    const UINT64 value = ++impl.fenceValue;
    if (FAILED(impl.queue->Signal(impl.fence.Get(), value))) {
        error = "the command queue could not signal its fence";
        return false;
    }
    if (impl.fence->GetCompletedValue() < value) {
        if (FAILED(impl.fence->SetEventOnCompletion(value, impl.fenceEvent))) {
            error = "the fence event could not be set";
            return false;
        }
        if (WaitForSingleObject(impl.fenceEvent, 30000) != WAIT_OBJECT_0) {
            error = "the GPU did not finish within 30 s";
            return false;
        }
    }
    return true;
}

bool NgxBackend::Process(const uint8_t* pixels, uint32_t width, uint32_t height,
                         PixelBuffer& output, double& gpuMs, std::string& error) {
    Impl& impl = *m_impl;
    output = PixelBuffer{};
    gpuMs = 0.0;
    m_lastOutputChanged = false;

    if (!impl.sessionOpen || !impl.parameters) {
        error = "the NGX session is not open";
        return false;
    }
    if (pixels == nullptr || width == 0 || height == 0) {
        error = "no frame was supplied";
        return false;
    }
    if (width > 16384 || height > 16384) {
        error = "frame size out of range";
        return false;
    }

    if (width != impl.width || height != impl.height) {
        if (impl.handle && impl.release) {
            SafeRelease(impl.release, impl.handle);
            impl.handle = nullptr;
            impl.evaluations = 0;
            Record("release-for-resize", 1, "resolution change");
        }
        ReleaseTargets();
        if (!EnsureTargets(width, height, error)) return false;
    }

    // Upload the frame as RGBA16F. BGRA8 -> float stays display-referred: the
    // community video path declares SDR input and passes it through, and adding
    // a gamma stage here would be a second effect this backend has not measured.
    void* mapped = nullptr;
    D3D12_RANGE range{0, static_cast<SIZE_T>(impl.textureBytes)};
    HRESULT hr = impl.upload->Map(0, &range, &mapped);
    if (FAILED(hr) || !mapped) {
        error = HResultText("Map(upload)", hr);
        return false;
    }
    std::memset(mapped, 0, impl.textureBytes);
    auto* rowBase = static_cast<uint8_t*>(mapped);
    for (uint32_t y = 0; y < height; ++y) {
        auto* row = reinterpret_cast<uint16_t*>(rowBase + static_cast<size_t>(y) * impl.uploadPitch);
        const uint8_t* source = pixels + static_cast<size_t>(y) * width * 4;
        for (uint32_t x = 0; x < width; ++x) {
            const uint8_t* bgra = source + static_cast<size_t>(x) * 4;
            row[x * 4 + 0] = FloatToHalf(static_cast<float>(bgra[2]) / 255.0f);
            row[x * 4 + 1] = FloatToHalf(static_cast<float>(bgra[1]) / 255.0f);
            row[x * 4 + 2] = FloatToHalf(static_cast<float>(bgra[0]) / 255.0f);
            row[x * 4 + 3] = FloatToHalf(static_cast<float>(bgra[3]) / 255.0f);
        }
    }
    impl.upload->Unmap(0, nullptr);

    hr = impl.allocator->Reset();
    if (FAILED(hr)) {
        error = HResultText("CommandAllocator::Reset", hr);
        return false;
    }
    hr = impl.list->Reset(impl.allocator.Get(), nullptr);
    if (FAILED(hr)) {
        error = HResultText("CommandList::Reset", hr);
        return false;
    }

    BarrierTransition(impl.list.Get(), impl.color.Get(),
                      impl.colorEverUploaded ? D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE
                                             : D3D12_RESOURCE_STATE_COMMON,
                      D3D12_RESOURCE_STATE_COPY_DEST);
    D3D12_TEXTURE_COPY_LOCATION destination{};
    destination.pResource = impl.color.Get();
    destination.Type = D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX;
    destination.SubresourceIndex = 0;
    D3D12_TEXTURE_COPY_LOCATION source{};
    source.pResource = impl.upload.Get();
    source.Type = D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT;
    source.PlacedFootprint.Offset = 0;
    source.PlacedFootprint.Footprint.Format = DXGI_FORMAT_R16G16B16A16_FLOAT;
    source.PlacedFootprint.Footprint.Width = width;
    source.PlacedFootprint.Footprint.Height = height;
    source.PlacedFootprint.Footprint.Depth = 1;
    source.PlacedFootprint.Footprint.RowPitch = impl.uploadPitch;
    impl.list->CopyTextureRegion(&destination, 0, 0, 0, &source, nullptr);
    BarrierTransition(impl.list.Get(), impl.color.Get(), D3D12_RESOURCE_STATE_COPY_DEST,
                      D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
    impl.colorEverUploaded = true;

    // A known marker goes into the output first. If the runtime writes anything,
    // the marker is gone; if it silently does nothing, the marker is still there
    // and this backend does not report a frame it did not get.
    BarrierTransition(impl.list.Get(), impl.output.Get(), D3D12_RESOURCE_STATE_COMMON,
                      D3D12_RESOURCE_STATE_UNORDERED_ACCESS);
    impl.list->ClearUnorderedAccessViewFloat(
        impl.uavHeap->GetGPUDescriptorHandleForHeapStart(),
        impl.uavHeap->GetCPUDescriptorHandleForHeapStart(), impl.output.Get(), kOutputMarker, 0,
        nullptr);

    const bool reset = impl.evaluations == 0;
    SetFrameParameters(impl.parameters, width, height, impl.color.Get(), impl.output.Get(), reset,
                       m_options.style, m_options.preset, m_options.intensityPercent);

    if (!impl.handle) {
        DWORD exception = 0;
        NgxHandle* handle = nullptr;
        const NgxResult created = SafeCreate(impl.create, impl.list.Get(),
                                             kNgxNeuralRenderingFeatureId, impl.parameters,
                                             &handle, exception);
        Record("create", created,
               exception != 0 ? "faulted 0x" + std::to_string(static_cast<unsigned long>(exception))
                              : "feature=" + std::to_string(kNgxNeuralRenderingFeatureId));
        Record("modules", 1, NgxModuleInventory());
        if (created != NgxSuccess || !handle) {
            impl.list->Close();
            std::string ignored;
            WaitForGpu(ignored);
            error = "CreateFeature(feature 18) was refused, result=" + std::to_string(created);
            return false;
        }
        impl.handle = handle;
    }

    DWORD exception = 0;
    const NgxResult evaluated =
        SafeEvaluate(impl.evaluate, impl.list.Get(), impl.handle, impl.parameters, exception);
    if (impl.evaluations == 0 || evaluated != NgxSuccess) {
        Record("evaluate", evaluated,
               exception != 0
                   ? "faulted 0x" + std::to_string(static_cast<unsigned long>(exception))
                   : "feature=" + std::to_string(kNgxNeuralRenderingFeatureId));
    }
    if (evaluated != NgxSuccess) {
        impl.list->Close();
        std::string ignored;
        WaitForGpu(ignored);
        error = "EvaluateFeature(feature 18) was refused, result=" + std::to_string(evaluated);
        return false;
    }

    BarrierTransition(impl.list.Get(), impl.output.Get(), D3D12_RESOURCE_STATE_UNORDERED_ACCESS,
                      D3D12_RESOURCE_STATE_COPY_SOURCE);
    D3D12_TEXTURE_COPY_LOCATION readDestination{};
    readDestination.pResource = impl.readback.Get();
    readDestination.Type = D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT;
    readDestination.PlacedFootprint.Offset = 0;
    readDestination.PlacedFootprint.Footprint.Format = DXGI_FORMAT_R16G16B16A16_FLOAT;
    readDestination.PlacedFootprint.Footprint.Width = width;
    readDestination.PlacedFootprint.Footprint.Height = height;
    readDestination.PlacedFootprint.Footprint.Depth = 1;
    readDestination.PlacedFootprint.Footprint.RowPitch = impl.uploadPitch;
    D3D12_TEXTURE_COPY_LOCATION outputSource{};
    outputSource.pResource = impl.output.Get();
    outputSource.Type = D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX;
    outputSource.SubresourceIndex = 0;
    impl.list->CopyTextureRegion(&readDestination, 0, 0, 0, &outputSource, nullptr);
    BarrierTransition(impl.list.Get(), impl.output.Get(), D3D12_RESOURCE_STATE_COPY_SOURCE,
                      D3D12_RESOURCE_STATE_UNORDERED_ACCESS);

    const auto started = std::chrono::steady_clock::now();
    hr = impl.list->Close();
    if (FAILED(hr)) {
        error = HResultText("CommandList::Close", hr);
        return false;
    }
    ID3D12CommandList* lists[] = {impl.list.Get()};
    impl.queue->ExecuteCommandLists(1, lists);
    if (!WaitForGpu(error)) return false;
    const auto finished = std::chrono::steady_clock::now();
    gpuMs = std::chrono::duration<double, std::milli>(finished - started).count();

    D3D12_RANGE readRange{0, static_cast<SIZE_T>(impl.textureBytes)};
    mapped = nullptr;
    hr = impl.readback->Map(0, &readRange, &mapped);
    if (FAILED(hr) || !mapped) {
        error = HResultText("Map(readback)", hr);
        return false;
    }

    output.width = width;
    output.height = height;
    output.bytes.resize(static_cast<size_t>(width) * height * 4);
    bool differsFromMarker = false;
    for (uint32_t y = 0; y < height; ++y) {
        const auto* row =
            reinterpret_cast<const uint16_t*>(static_cast<const uint8_t*>(mapped) +
                                              static_cast<size_t>(y) * impl.uploadPitch);
        uint8_t* target = reinterpret_cast<uint8_t*>(output.bytes.data()) +
                          static_cast<size_t>(y) * width * 4;
        for (uint32_t x = 0; x < width; ++x) {
            float rgba[4];
            for (int channel = 0; channel < 4; ++channel) {
                rgba[channel] = HalfToFloat(row[x * 4 + channel]);
                if (std::fabs(rgba[channel] - kOutputMarker[channel]) > 1e-3f) {
                    differsFromMarker = true;
                }
            }
            for (int channel = 0; channel < 3; ++channel) {
                const float clamped = std::clamp(rgba[channel], 0.0f, 1.0f);
                target[x * 4 + channel] = static_cast<uint8_t>(clamped * 255.0f + 0.5f);
            }
            target[x * 4 + 3] =
                static_cast<uint8_t>(std::clamp(rgba[3], 0.0f, 1.0f) * 255.0f + 0.5f);
        }
    }
    impl.readback->Unmap(0, nullptr);

    m_lastOutputChanged = differsFromMarker;
    ++impl.evaluations;
    // BGRA order out: the overlay is a WriteableBitmap in BGRA8. The float
    // conversion above wrote RGBA order, so swap R and B here.
    for (size_t i = 0; i + 3 < output.bytes.size(); i += 4) {
        std::swap(output.bytes[i], output.bytes[i + 2]);
    }
    return true;
}

}  // namespace dlss5
