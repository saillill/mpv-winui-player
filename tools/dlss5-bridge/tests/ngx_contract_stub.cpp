// The contract stub: a stand-in for both the NGX core and the NR model.
//
// It is not NVIDIA's code and it does not render anything. Its only job is to
// make the bridge's real call sequence observable without a proprietary runtime
// on the machine: it exports the same entry points with the same signatures,
// records every call and the parameter block it received, and returns the same
// success values the real core returns.
//
// That turns "we compiled a backend" into "we can prove which feature id was
// created, with which resources bound and which parameters set" -- which is the
// most a machine without a runtime can honestly prove.
//
// The log path comes from DLSS5_NGX_CONTRACT_LOG. One call per line:
//   INIT_PROJECTID project=... version=0x13
//   ALLOCATE
//   CREATE feature=18 width=64 height=36 intensity=0.75 color=1 output=1 ...
//   EVALUATE feature=18 reset=1 color=1 output=1 ...
//   RELEASE / DESTROY / SHUTDOWN

#include <windows.h>
#include <d3d12.h>

#include <cstdio>
#include <cstring>
#include <map>
#include <string>

struct ID3D11Resource;

namespace {

constexpr int kNgxSuccess = 1;
constexpr int kNgxFail = 0;

struct NgxHandle {
    unsigned int id;
};

struct NgxParameter {
    virtual void Set(const char*, unsigned long long) = 0;
    virtual void Set(const char*, float) = 0;
    virtual void Set(const char*, double) = 0;
    virtual void Set(const char*, unsigned int) = 0;
    virtual void Set(const char*, int) = 0;
    virtual void Set(const char*, ID3D11Resource*) = 0;
    virtual void Set(const char*, ID3D12Resource*) = 0;
    virtual void Set(const char*, void*) = 0;
    virtual int Get(const char*, unsigned long long*) const = 0;
    virtual int Get(const char*, float*) const = 0;
    virtual int Get(const char*, double*) const = 0;
    virtual int Get(const char*, unsigned int*) const = 0;
    virtual int Get(const char*, int*) const = 0;
    virtual int Get(const char*, ID3D11Resource**) const = 0;
    virtual int Get(const char*, ID3D12Resource**) const = 0;
    virtual int Get(const char*, void**) const = 0;
    virtual void Reset() = 0;
};

struct Value {
    long long integer = 0;
    double real = 0.0;
    void* pointer = nullptr;
    bool isReal = false;
    bool isPointer = false;
};

class StubParameter final : public NgxParameter {
public:
    explicit StubParameter(bool owned) : m_owned(owned) {}

    void Set(const char* name, unsigned long long value) override { Store(name, value); }
    void Set(const char* name, float value) override { Store(name, value); }
    void Set(const char* name, double value) override { Store(name, value); }
    void Set(const char* name, unsigned int value) override { Store(name, value); }
    void Set(const char* name, int value) override { Store(name, value); }
    void Set(const char* name, ID3D11Resource* value) override { Store(name, value); }
    void Set(const char* name, ID3D12Resource* value) override { Store(name, value); }
    void Set(const char* name, void* value) override { Store(name, value); }

    int Get(const char* name, unsigned long long* out) const override {
        const Value* value = Find(name);
        if (!value || !out) return kNgxFail;
        *out = static_cast<unsigned long long>(value->integer);
        return kNgxSuccess;
    }
    int Get(const char* name, float* out) const override {
        const Value* value = Find(name);
        if (!value || !out) return kNgxFail;
        *out = static_cast<float>(value->isReal ? value->real : static_cast<double>(value->integer));
        return kNgxSuccess;
    }
    int Get(const char* name, double* out) const override {
        const Value* value = Find(name);
        if (!value || !out) return kNgxFail;
        *out = value->isReal ? value->real : static_cast<double>(value->integer);
        return kNgxSuccess;
    }
    int Get(const char* name, unsigned int* out) const override {
        const Value* value = Find(name);
        if (!value || !out) return kNgxFail;
        *out = static_cast<unsigned int>(value->integer);
        return kNgxSuccess;
    }
    int Get(const char* name, int* out) const override {
        const Value* value = Find(name);
        if (!value || !out) return kNgxFail;
        *out = static_cast<int>(value->integer);
        return kNgxSuccess;
    }
    int Get(const char* name, ID3D11Resource** out) const override {
        const Value* value = Find(name);
        if (!value || !out) return kNgxFail;
        *out = static_cast<ID3D11Resource*>(value->pointer);
        return kNgxSuccess;
    }
    int Get(const char* name, ID3D12Resource** out) const override {
        const Value* value = Find(name);
        if (!value || !out) return kNgxFail;
        *out = static_cast<ID3D12Resource*>(value->pointer);
        return kNgxSuccess;
    }
    int Get(const char* name, void** out) const override {
        const Value* value = Find(name);
        if (!value || !out) return kNgxFail;
        *out = value->pointer;
        return kNgxSuccess;
    }

    void Reset() override { m_values.clear(); }

    bool Owned() const { return m_owned; }

    bool Has(const char* name) const { return m_values.find(name) != m_values.end(); }
    long long Integer(const char* name, long long fallback = 0) const {
        const Value* value = Find(name);
        return value ? value->integer : fallback;
    }
    bool Pointer(const char* name) const {
        const Value* value = Find(name);
        return value && value->pointer != nullptr;
    }

private:
    void StoreInteger(const char* name, long long value) {
        Value entry;
        entry.integer = value;
        m_values[name] = entry;
    }
    void Store(const char* name, unsigned long long value) { StoreInteger(name, static_cast<long long>(value)); }
    void Store(const char* name, unsigned int value) { StoreInteger(name, value); }
    void Store(const char* name, int value) { StoreInteger(name, value); }
    void Store(const char* name, float value) {
        Value entry;
        entry.isReal = true;
        entry.real = value;
        m_values[name] = entry;
    }
    void Store(const char* name, double value) {
        Value entry;
        entry.isReal = true;
        entry.real = value;
        m_values[name] = entry;
    }
    void Store(const char* name, ID3D11Resource* value) {
        Value entry;
        entry.isPointer = true;
        entry.pointer = value;
        m_values[name] = entry;
    }
    void Store(const char* name, ID3D12Resource* value) {
        Value entry;
        entry.isPointer = true;
        entry.pointer = value;
        m_values[name] = entry;
    }
    void Store(const char* name, void* value) {
        Value entry;
        entry.isPointer = true;
        entry.pointer = value;
        m_values[name] = entry;
    }

    const Value* Find(const char* name) const {
        if (!name) return nullptr;
        const auto found = m_values.find(name);
        return found == m_values.end() ? nullptr : &found->second;
    }

    std::map<std::string, Value> m_values;
    bool m_owned = true;
};

StubParameter g_capabilities(false);
StubParameter* g_lastAllocated = nullptr;
bool g_initDone = false;

void Log(const std::string& line) {
    wchar_t path[1024]{};
    const DWORD length = GetEnvironmentVariableW(L"DLSS5_NGX_CONTRACT_LOG", path, 1024);
    if (length == 0 || length >= 1024) return;
    FILE* file = nullptr;
    if (_wfopen_s(&file, path, L"a") != 0 || !file) return;
    std::fputs(line.c_str(), file);
    std::fputc('\n', file);
    std::fclose(file);
}

std::string HexVersion(int version) {
    char buffer[32];
    std::snprintf(buffer, sizeof(buffer), "0x%02X", version);
    return buffer;
}

}  // namespace

extern "C" {

__declspec(dllexport) int NVSDK_NGX_D3D12_Init_Ext(unsigned long long appId, const wchar_t* path,
                                                  ID3D12Device* device, int version,
                                                  const void* commonInfo) {
    (void)path;
    (void)commonInfo;
    if (!device) return kNgxFail;
    Log("INIT_EXT appid=" + std::to_string(appId) + " version=" + HexVersion(version));
    g_initDone = true;
    return kNgxSuccess;
}

__declspec(dllexport) int NVSDK_NGX_D3D12_Init_ProjectID(const char* projectId, int engineType,
                                                         const char* engineVersion,
                                                         const wchar_t* path, ID3D12Device* device,
                                                         int version, const void* commonInfo) {
    (void)path;
    (void)commonInfo;
    if (!device || !projectId) return kNgxFail;
    Log("INIT_PROJECTID project=" + std::string(projectId) +
        " engine=" + std::to_string(engineType) + " engineVersion=" +
        (engineVersion ? engineVersion : "") + " version=" + HexVersion(version));
    g_initDone = true;
    return kNgxSuccess;
}

__declspec(dllexport) int NVSDK_NGX_D3D12_AllocateParameters(NgxParameter** out) {
    if (!out) return kNgxFail;
    auto* parameters = new StubParameter(true);
    g_lastAllocated = parameters;
    *out = parameters;
    Log("ALLOCATE");
    return kNgxSuccess;
}

__declspec(dllexport) int NVSDK_NGX_D3D12_GetCapabilityParameters(NgxParameter** out) {
    if (!out) return kNgxFail;
    g_capabilities.Reset();
    // The stub says available: a contract test is about the calls, not about
    // whether this machine could run NVIDIA's kernel.
    g_capabilities.Set("DLSSNR.Available", 1);
    g_capabilities.Set("DLSSNR.NeedsUpdatedDriver", 0);
    g_capabilities.Set("DLSSNR.MinDriverVersionMajor", 615u);
    g_capabilities.Set("DLSSNR.MinDriverVersionMinor", 64u);
    g_capabilities.Set("DLSSNR.FeatureInitResult", 1);
    g_capabilities.Set("SuperSamplingDenoising.Available", 0);
    *out = &g_capabilities;
    Log("CAPABILITIES available=1");
    return kNgxSuccess;
}

__declspec(dllexport) int NVSDK_NGX_D3D12_DestroyParameters(NgxParameter* parameters) {
    if (!parameters) return kNgxFail;
    auto* stub = static_cast<StubParameter*>(parameters);
    if (stub->Owned()) {
        if (stub == g_lastAllocated) g_lastAllocated = nullptr;
        delete stub;
    }
    Log("DESTROY");
    return kNgxSuccess;
}

__declspec(dllexport) int NVSDK_NGX_D3D12_CreateFeature(ID3D12GraphicsCommandList* list, int feature,
                                                        NgxParameter* parameters,
                                                        NgxHandle** out) {
    if (!list || !parameters || !out) return kNgxFail;
    auto* stub = static_cast<StubParameter*>(parameters);
    const long long width = stub->Integer("DLSSNR.Width");
    const long long height = stub->Integer("DLSSNR.Height");
    const bool color = stub->Pointer("DLSSNR.Color");
    const bool output = stub->Pointer("DLSSNR.Output");
    const bool backbuffer = stub->Pointer("DLSSNR.Backbuffer");
    const long long subrectWidth = stub->Integer("DLSSNR.ColorSubrectWidth");
    const long long subrectHeight = stub->Integer("DLSSNR.ColorSubrectHeight");
    const bool enabled = stub->Integer("DLSSNR.Enabled") != 0;
    Log("CREATE feature=" + std::to_string(feature) + " width=" + std::to_string(width) +
        " height=" + std::to_string(height) + " enabled=" + (enabled ? "1" : "0") +
        " color=" + (color ? "1" : "0") + " output=" + (output ? "1" : "0") +
        " backbuffer=" + (backbuffer ? "1" : "0") + " subrect=" +
        std::to_string(subrectWidth) + "x" + std::to_string(subrectHeight));
    if (feature != 18) return kNgxFail;
    if (width <= 0 || height <= 0) return kNgxFail;
    if (!color || !output) return kNgxFail;

    auto* handle = new NgxHandle{1};
    *out = handle;
    return kNgxSuccess;
}

__declspec(dllexport) int NVSDK_NGX_D3D12_EvaluateFeature(ID3D12GraphicsCommandList* list,
                                                          const NgxHandle* handle,
                                                          const NgxParameter* parameters,
                                                          void* callback) {
    (void)callback;
    if (!list || !handle || !parameters) return kNgxFail;
    const auto* stub = static_cast<const StubParameter*>(parameters);
    const bool color = stub->Pointer("DLSSNR.Color");
    const bool output = stub->Pointer("DLSSNR.Output");
    const long long reset = stub->Integer("DLSSNR.Reset");
    const long long width = stub->Integer("DLSSNR.Width");
    const long long height = stub->Integer("DLSSNR.Height");
    Log("EVALUATE feature=18 handle=" + std::to_string(handle->id) + " reset=" +
        std::to_string(reset) + " color=" + (color ? "1" : "0") + " output=" +
        (output ? "1" : "0") + " width=" + std::to_string(width) +
        " height=" + std::to_string(height));
    if (!color || !output) return kNgxFail;
    return kNgxSuccess;
}

__declspec(dllexport) int NVSDK_NGX_D3D12_ReleaseFeature(NgxHandle* handle) {
    if (!handle) return kNgxFail;
    Log("RELEASE handle=" + std::to_string(handle->id));
    delete handle;
    return kNgxSuccess;
}

__declspec(dllexport) int NVSDK_NGX_D3D12_Shutdown1(ID3D12Device* device) {
    (void)device;
    Log("SHUTDOWN");
    g_initDone = false;
    return kNgxSuccess;
}

__declspec(dllexport) int NVSDK_NGX_D3D12_Shutdown(ID3D12Device* device) {
    (void)device;
    Log("SHUTDOWN");
    return kNgxSuccess;
}

// A marker the bridge can read: a payload carrying this export is this fixture,
// not NVIDIA's model. It keeps a test-only DLL from ever being described as an
// executed Neural Rendering kernel.
__declspec(dllexport) int DLSS5_ContractStub(void) { return 1; }

}  // extern "C"
