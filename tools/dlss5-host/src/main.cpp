// dlss5-host: the process that owns the ReShade-injected swap chain.
//
// The player must never load ReShade's dxgi proxy: in a WinUI 3 process the
// Windows compositor client (dwmcorei.dll) aborts the process with 0x88990003
// as soon as ReShade takes over the SwapChainPanel's composition swap chain
// (H12 R14-D). This host is an ordinary Win32 D3D11 process with the same kind
// of composition swap chain the R14-B probe proved works, so the community
// Feeder/RenoDX route runs here instead of in the player.
//
// Per frame: upload the player's picture, draw it to the swap chain, Present
// (ReShade hooks this Present; Feeder runs DLSS SR and RenoDX creates and
// evaluates NGX feature 18 on the back buffer), then read back the buffer that
// was just presented. The readback is therefore the picture *after* the effect
// chain, not the frame that was uploaded.
//
// Protocol: one JSON line, then a payload of the announced length, both ways.
//   in : {"cmd":"frame","w":1920,"h":1080,"pitch":7680,"bytes":8294400} + BGRA
//        {"cmd":"quit"}
//   out: {"ok":true,"backend":"host","adapter":"...","mode":"ready"}
//        {"ok":true,"seq":N,"w":..,"h":..,"bytes":..,"present":N,"in_ms":..,
//         "present_ms":..,"read_ms":..,"convert_ms":..}
//        {"ok":false,"stage":"...","error":"..."}
//
// The frame's own width, height and pitch are what the upload uses. The host
// used to resize by drawing the frame through a quad into a smaller swap chain
// while uploading it as if it already had that smaller size, which read half of
// every other source row: the returned picture was stripes. It no longer scales
// at all -- the caller sends the size it wants processed, --max-width/height are
// a limit that is refused rather than faked, and the swap chain is created at
// exactly the frame's size.
#define NOMINMAX
#include <windows.h>
#include <d3d11.h>
#include <d3dcompiler.h>
#include <dxgi1_2.h>
#include <dxgi1_4.h>
#include <dcomp.h>
#include <cstdio>
#include <cstdint>
#include <cstring>
#include <cstdlib>
#include <string>
#include <vector>
#include <chrono>
#include <io.h>
#include <fcntl.h>

#pragma comment(lib, "d3d11.lib")
#pragma comment(lib, "dxgi.lib")
#pragma comment(lib, "d3dcompiler.lib")
#pragma comment(lib, "dcomp.lib")
#pragma comment(lib, "user32.lib")

static const char* kShaderSource = R"(
struct VSOut { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
VSOut VSMain(uint id : SV_VertexID)
{
    // One triangle that covers the viewport; no vertex buffer, no input layout.
    float2 uv = float2(id == 1 ? 2.0 : 0.0, id == 2 ? 2.0 : 0.0);
    VSOut o;
    o.pos = float4(uv.x * 2.0 - 1.0, 1.0 - uv.y * 2.0, 0.0, 1.0);
    o.uv = uv;
    return o;
}
Texture2D Source : register(t0);
SamplerState Linear : register(s0);
float4 PSMain(VSOut i) : SV_TARGET
{
    return Source.Sample(Linear, i.uv);
}
)";

static double NowMs()
{
    using namespace std::chrono;
    static const auto epoch = steady_clock::now();
    (void)epoch;
    return duration_cast<duration<double, std::milli>>(steady_clock::now().time_since_epoch()).count();
}

static std::string Utf8(const wchar_t* w)
{
    if (!w) return {};
    int n = WideCharToMultiByte(CP_UTF8, 0, w, -1, nullptr, 0, nullptr, nullptr);
    if (n <= 1) return {};
    std::string s((size_t)n - 1, '\0');
    WideCharToMultiByte(CP_UTF8, 0, w, -1, &s[0], n, nullptr, nullptr);
    return s;
}

static std::string JsonEscape(const std::string& in)
{
    std::string out;
    out.reserve(in.size() + 8);
    for (char c : in)
    {
        switch (c)
        {
        case '"': out += "\\\""; break;
        case '\\': out += "\\\\"; break;
        case '\n': out += "\\n"; break;
        case '\r': out += "\\r"; break;
        case '\t': out += "\\t"; break;
        default:
            if ((unsigned char)c < 0x20) { char b[8]; sprintf_s(b, "\\u%04x", (unsigned char)c); out += b; }
            else out += c;
        }
    }
    return out;
}

static long long JInt(const std::string& line, const char* key)
{
    std::string needle = std::string("\"") + key + "\":";
    auto at = line.find(needle);
    if (at == std::string::npos) return -1;
    return _strtoi64(line.c_str() + at + needle.size(), nullptr, 10);
}

static std::string JStr(const std::string& line, const char* key)
{
    std::string needle = std::string("\"") + key + "\":\"";
    auto at = line.find(needle);
    if (at == std::string::npos) return {};
    at += needle.size();
    auto end = line.find('"', at);
    if (end == std::string::npos) return {};
    return line.substr(at, end - at);
}

// A tiny hidden window: DirectComposition needs a target HWND, and ReShade
// behaves the same whether that window is visible or not. Nothing is ever shown.
static HWND CreateHiddenWindow()
{
    WNDCLASSEXW wc{};
    wc.cbSize = sizeof(wc);
    wc.lpfnWndProc = DefWindowProcW;
    wc.hInstance = GetModuleHandleW(nullptr);
    wc.lpszClassName = L"mpvw-dlss5-host-window";
    RegisterClassExW(&wc);
    HWND hwnd = CreateWindowExW(WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW, wc.lpszClassName, L"dlss5-host",
                                WS_POPUP, 0, 0, 8, 8, nullptr, nullptr, wc.hInstance, nullptr);
    return hwnd;
}

struct Host
{
    ID3D11Device* device = nullptr;
    ID3D11DeviceContext* context = nullptr;
    IDXGIFactory2* factory = nullptr;
    IDXGISwapChain1* swapChain = nullptr;
    IDCompositionDevice* composition = nullptr;
    IDCompositionTarget* target = nullptr;
    IDCompositionVisual* visual = nullptr;
    HWND hwnd = nullptr;

    ID3D11VertexShader* vs = nullptr;
    ID3D11PixelShader* ps = nullptr;
    ID3D11SamplerState* sampler = nullptr;
    ID3D11Texture2D* source = nullptr;
    ID3D11ShaderResourceView* sourceView = nullptr;

    // Readback path: the presented buffer is 10-bit, the player speaks BGRA8,
    // so one offscreen pass converts it on the GPU instead of on the CPU.
    ID3D11Texture2D* capturedColor = nullptr;      // R10G10B10A2 copy of the presented buffer
    ID3D11ShaderResourceView* capturedView = nullptr;
    ID3D11Texture2D* convertedColor = nullptr;     // BGRA8 render target
    ID3D11RenderTargetView* convertedView = nullptr;
    ID3D11Texture2D* readback = nullptr;           // BGRA8 staging

    int width = 0;
    int height = 0;
    int presentCount = 0;
    bool hdr = false;
    std::string adapter;
    std::string lastError;
};

static void Fail(Host& host, const char* stage, const std::string& error)
{
    host.lastError = error;
    std::printf("{\"ok\":false,\"stage\":\"%s\",\"error\":\"%s\"}\n", stage, JsonEscape(error).c_str());
    std::fflush(stdout);
}

static bool CreateDevice(Host& host)
{
    UINT flags = D3D11_CREATE_DEVICE_BGRA_SUPPORT;
    D3D_FEATURE_LEVEL levels[] = {D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL_11_0};
    D3D_FEATURE_LEVEL got{};
    HRESULT hr = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, flags, levels, 2,
                                   D3D11_SDK_VERSION, &host.device, &got, &host.context);
    if (FAILED(hr))
    {
        char b[96];
        sprintf_s(b, "D3D11CreateDevice 0x%08lX", (unsigned long)hr);
        Fail(host, "device", b);
        return false;
    }

    IDXGIDevice* dxgiDevice = nullptr;
    if (FAILED(host.device->QueryInterface(__uuidof(IDXGIDevice), (void**)&dxgiDevice)))
    {
        Fail(host, "device", "no IDXGIDevice");
        return false;
    }
    IDXGIAdapter* adapter = nullptr;
    dxgiDevice->GetAdapter(&adapter);
    DXGI_ADAPTER_DESC desc{};
    if (adapter) adapter->GetDesc(&desc);
    host.adapter = Utf8(desc.Description);
    IDXGIFactory2* factory = nullptr;
    if (adapter) adapter->GetParent(__uuidof(IDXGIFactory2), (void**)&factory);
    if (!factory)
    {
        Fail(host, "factory", "no IDXGIFactory2");
        if (adapter) adapter->Release();
        dxgiDevice->Release();
        return false;
    }
    host.factory = factory;
    if (adapter) adapter->Release();
    dxgiDevice->Release();
    return true;
}

static bool CompileShaders(Host& host)
{
    ID3DBlob* vsBlob = nullptr;
    ID3DBlob* psBlob = nullptr;
    ID3DBlob* errors = nullptr;
    HRESULT hr = D3DCompile(kShaderSource, strlen(kShaderSource), "dlss5-host", nullptr, nullptr,
                            "VSMain", "vs_5_0", D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, &vsBlob, &errors);
    if (FAILED(hr))
    {
        Fail(host, "shader", errors ? (const char*)errors->GetBufferPointer() : "vs compile failed");
        if (errors) errors->Release();
        return false;
    }
    if (errors) { errors->Release(); errors = nullptr; }
    hr = D3DCompile(kShaderSource, strlen(kShaderSource), "dlss5-host", nullptr, nullptr,
                    "PSMain", "ps_5_0", D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, &psBlob, &errors);
    if (FAILED(hr))
    {
        Fail(host, "shader", errors ? (const char*)errors->GetBufferPointer() : "ps compile failed");
        vsBlob->Release();
        if (errors) errors->Release();
        return false;
    }
    if (errors) errors->Release();

    host.device->CreateVertexShader(vsBlob->GetBufferPointer(), vsBlob->GetBufferSize(), nullptr, &host.vs);
    host.device->CreatePixelShader(psBlob->GetBufferPointer(), psBlob->GetBufferSize(), nullptr, &host.ps);
    vsBlob->Release();
    psBlob->Release();

    D3D11_SAMPLER_DESC sd{};
    sd.Filter = D3D11_FILTER_MIN_MAG_MIP_LINEAR;
    sd.AddressU = sd.AddressV = sd.AddressW = D3D11_TEXTURE_ADDRESS_CLAMP;
    sd.MaxLOD = D3D11_FLOAT32_MAX;
    host.device->CreateSamplerState(&sd, &host.sampler);
    return host.vs && host.ps && host.sampler;
}

static void ReleaseSizeDependent(Host& host)
{
    auto drop = [](auto*& p) { if (p) { p->Release(); p = nullptr; } };
    if (host.context) host.context->ClearState();
    drop(host.sourceView);
    drop(host.source);
    drop(host.capturedView);
    drop(host.capturedColor);
    drop(host.convertedView);
    drop(host.convertedColor);
    drop(host.readback);
    if (host.swapChain)
    {
        host.swapChain->Release();
        host.swapChain = nullptr;
    }
}

// Creates the composition swap chain ReShade is known to work on: a composition
// target (no HWND-backed chain), R10G10B10A2, three buffers, flip sequential —
// the shape mpv creates and the R14-B probe measured.
static bool CreateSwapChain(Host& host, int width, int height)
{
    ReleaseSizeDependent(host);

    DXGI_SWAP_CHAIN_DESC1 desc{};
    desc.Width = (UINT)width;
    desc.Height = (UINT)height;
    desc.Format = DXGI_FORMAT_R10G10B10A2_UNORM;
    desc.Stereo = FALSE;
    desc.SampleDesc.Count = 1;
    desc.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
    desc.BufferCount = 3;
    desc.Scaling = DXGI_SCALING_STRETCH;
    desc.SwapEffect = DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL;
    desc.AlphaMode = DXGI_ALPHA_MODE_IGNORE;
    desc.Flags = 0;

    HRESULT hr = host.factory->CreateSwapChainForComposition(host.device, &desc, nullptr, &host.swapChain);
    if (FAILED(hr))
    {
        char b[128];
        sprintf_s(b, "CreateSwapChainForComposition 0x%08lX", (unsigned long)hr);
        Fail(host, "swapchain", b);
        return false;
    }

    // The swap chain is 10-bit in both modes; the colour space is what
    // Feeder's HDR10 bridge reads. SDR keeps the P709 space the probe
    // measured; HDR declares PQ BT.2020, which is what engages the bridge.
    IDXGISwapChain3* sc3 = nullptr;
    if (SUCCEEDED(host.swapChain->QueryInterface(__uuidof(IDXGISwapChain3), (void**)&sc3)))
    {
        sc3->SetColorSpace1(host.hdr ? DXGI_COLOR_SPACE_RGB_FULL_G2084_NONE_P2020
                                      : DXGI_COLOR_SPACE_RGB_FULL_G22_NONE_P709);
        sc3->Release();
    }

    // The visual target is what makes the chain a real composition surface.
    // A failure here is not fatal for the DLSS path: the present and the
    // readback do not depend on the frame being displayed anywhere.
    if (host.hwnd && host.composition)
    {
        if (SUCCEEDED(host.composition->CreateVisual(&host.visual)) && host.visual)
        {
            host.visual->SetContent(host.swapChain);
            host.target->SetRoot(host.visual);
            host.composition->Commit();
        }
    }

    D3D11_TEXTURE2D_DESC td{};
    td.Width = (UINT)width;
    td.Height = (UINT)height;
    td.MipLevels = 1;
    td.ArraySize = 1;
    td.SampleDesc.Count = 1;
    td.Usage = D3D11_USAGE_DEFAULT;
    td.BindFlags = D3D11_BIND_SHADER_RESOURCE;
    td.Format = host.hdr ? DXGI_FORMAT_R10G10B10A2_UNORM : DXGI_FORMAT_B8G8R8A8_UNORM;
    hr = host.device->CreateTexture2D(&td, nullptr, &host.source);
    if (SUCCEEDED(hr))
        hr = host.device->CreateShaderResourceView(host.source, nullptr, &host.sourceView);
    if (FAILED(hr))
    {
        Fail(host, "source", "source texture");
        return false;
    }

    D3D11_TEXTURE2D_DESC cd = td;
    cd.Format = DXGI_FORMAT_R10G10B10A2_UNORM;
    cd.BindFlags = D3D11_BIND_SHADER_RESOURCE;
    hr = host.device->CreateTexture2D(&cd, nullptr, &host.capturedColor);
    if (SUCCEEDED(hr))
        hr = host.device->CreateShaderResourceView(host.capturedColor, nullptr, &host.capturedView);
    if (FAILED(hr))
    {
        Fail(host, "capture", "captured texture");
        return false;
    }

    if (!host.hdr)
    {
        D3D11_TEXTURE2D_DESC conv = td;
        conv.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
        conv.BindFlags = D3D11_BIND_RENDER_TARGET;
        hr = host.device->CreateTexture2D(&conv, nullptr, &host.convertedColor);
        if (SUCCEEDED(hr))
            hr = host.device->CreateRenderTargetView(host.convertedColor, nullptr, &host.convertedView);
        if (FAILED(hr))
        {
            Fail(host, "convert", "converted texture");
            return false;
        }
    }

    D3D11_TEXTURE2D_DESC st = td;
    st.BindFlags = 0;
    st.Usage = D3D11_USAGE_STAGING;
    st.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    hr = host.device->CreateTexture2D(&st, nullptr, &host.readback);
    if (FAILED(hr))
    {
        Fail(host, "staging", "staging texture");
        return false;
    }

    host.width = width;
    host.height = height;
    return true;
}

static void DrawFullscreenQuad(Host& host, ID3D11ShaderResourceView* source, ID3D11RenderTargetView* target,
                               int width, int height)
{
    D3D11_VIEWPORT vp{};
    vp.Width = (float)width;
    vp.Height = (float)height;
    vp.MaxDepth = 1.0f;
    host.context->RSSetViewports(1, &vp);
    host.context->OMSetRenderTargets(1, &target, nullptr);
    host.context->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    host.context->PSSetShaderResources(0, 1, &source);
    host.context->PSSetSamplers(0, 1, &host.sampler);
    host.context->VSSetShader(host.vs, nullptr, 0);
    host.context->PSSetShader(host.ps, nullptr, 0);
    host.context->Draw(3, 0);
}

struct FrameStats
{
    double uploadMs = 0;
    double presentMs = 0;
    double readMs = 0;
    double convertMs = 0;
};

// Returns true when `out` holds the picture that was presented, after ReShade,
// Feeder and RenoDX have run on it. `width`, `height` and `pitch` describe the
// uploaded frame; the swap chain is always exactly that size.
static bool ProcessFrame(Host& host, const uint8_t* pixels, int width, int height, int pitch,
                         std::vector<uint8_t>& out, FrameStats& stats)
{
    if (width != host.width || height != host.height)
    {
        if (!CreateSwapChain(host, width, height)) return false;
    }

    double t0 = NowMs();
    D3D11_BOX box{};
    box.left = 0;
    box.top = 0;
    box.right = (UINT)width;
    box.bottom = (UINT)height;
    box.front = 0;
    box.back = 1;
    host.context->UpdateSubresource(host.source, 0, &box, pixels, (UINT)pitch, 0);
    double t1 = NowMs();

    ID3D11Texture2D* backBuffer = nullptr;
    HRESULT hr = host.swapChain->GetBuffer(0, __uuidof(ID3D11Texture2D), (void**)&backBuffer);
    if (FAILED(hr) || !backBuffer)
    {
        Fail(host, "backbuffer", "GetBuffer(0)");
        return false;
    }
    ID3D11RenderTargetView* rtv = nullptr;
    hr = host.device->CreateRenderTargetView(backBuffer, nullptr, &rtv);
    if (FAILED(hr))
    {
        backBuffer->Release();
        Fail(host, "backbuffer", "CreateRenderTargetView");
        return false;
    }
    DrawFullscreenQuad(host, host.sourceView, rtv, width, height);
    double t2 = NowMs();

    // Present is where ReShade's effect chain and the two add-ons run.
    hr = host.swapChain->Present(0, 0);
    double t3 = NowMs();
    rtv->Release();
    if (FAILED(hr))
    {
        backBuffer->Release();
        char b[128];
        sprintf_s(b, "Present 0x%08lX", (unsigned long)hr);
        Fail(host, "present", b);
        return false;
    }

    // The buffer that was just presented is the one holding the effect output.
    // Flip-model keeps it alive until it rotates back, so the copy happens
    // before the next Present.
    UINT index = 0;
    IDXGISwapChain3* sc3 = nullptr;
    if (SUCCEEDED(host.swapChain->QueryInterface(__uuidof(IDXGISwapChain3), (void**)&sc3)))
    {
        index = sc3->GetCurrentBackBufferIndex();
        sc3->Release();
    }
    const UINT count = 3;
    UINT presented = (index + count - 1) % count;
    ID3D11Texture2D* presentedTexture = nullptr;
    hr = host.swapChain->GetBuffer(presented, __uuidof(ID3D11Texture2D), (void**)&presentedTexture);
    if (FAILED(hr) || !presentedTexture)
    {
        backBuffer->Release();
        Fail(host, "readback", "GetBuffer(presented)");
        return false;
    }
    host.context->CopyResource(host.capturedColor, presentedTexture);
    presentedTexture->Release();
    backBuffer->Release();

    if (host.hdr)
    {
        // HDR stays in the PQ R10G10B10A2 domain all the way to the player.
        // Feeder's HDR10 bridge has already done PQ -> linear for DLSS and
        // linear -> PQ on the way back; converting to BGRA8 here would be the
        // silent SDR downgrade this path exists to avoid.
        host.context->CopyResource(host.readback, host.capturedColor);
    }
    else
    {
        DrawFullscreenQuad(host, host.capturedView, host.convertedView, width, height);
        host.context->CopyResource(host.readback, host.convertedColor);
    }
    double t4 = NowMs();

    D3D11_MAPPED_SUBRESOURCE map{};
    hr = host.context->Map(host.readback, 0, D3D11_MAP_READ, 0, &map);
    if (FAILED(hr))
    {
        Fail(host, "map", "Map(staging)");
        return false;
    }
    double t5 = NowMs();

    out.resize((size_t)width * height * 4);
    for (int y = 0; y < height; ++y)
    {
        memcpy(out.data() + (size_t)y * width * 4,
               static_cast<const uint8_t*>(map.pData) + (size_t)y * map.RowPitch,
               (size_t)width * 4);
    }
    host.context->Unmap(host.readback, 0);
    ++host.presentCount;

    stats.uploadMs = t1 - t0;
    stats.presentMs = t3 - t2;
    stats.readMs = t5 - t3;
    stats.convertMs = t4 - t3;
    return true;
}

// Diagnostic only: two bitmaps per frame, the uploaded picture and what came
// back. Used by the round's evidence to show that the returned frame is the
// post-effect one; off by default.
static void DumpFrame(const std::string& dir, int index, const char* kind, const uint8_t* bgra, int width, int height)
{
    char name[512];
    sprintf_s(name, "%s\\%s-%04d.bmp", dir.c_str(), kind, index);
    const size_t row = (size_t)width * 4;
    BITMAPFILEHEADER fh{};
    BITMAPINFOHEADER ih{};
    fh.bfType = 0x4D42;
    fh.bfOffBits = sizeof(fh) + sizeof(ih);
    fh.bfSize = (DWORD)(fh.bfOffBits + row * height);
    ih.biSize = sizeof(ih);
    ih.biWidth = width;
    ih.biHeight = height;
    ih.biPlanes = 1;
    ih.biBitCount = 32;
    ih.biCompression = BI_RGB;
    ih.biSizeImage = (DWORD)(row * height);
    FILE* fp = nullptr;
    if (fopen_s(&fp, name, "wb") != 0 || !fp) return;
    fwrite(&fh, 1, sizeof(fh), fp);
    fwrite(&ih, 1, sizeof(ih), fp);
    for (int y = height - 1; y >= 0; --y) fwrite(bgra + (size_t)y * row, 1, row, fp);
    fclose(fp);
}

static bool ReadLine(std::string& line)
{
    line.clear();
    char c = 0;
    while (true)
    {
        size_t got = fread(&c, 1, 1, stdin);
        if (got != 1) return !line.empty();
        if (c == '\n') return true;
        if (c != '\r') line.push_back(c);
        if (line.size() > 65536) return true;
    }
}

// The entry points a caller of the D3D12 NGX API needs. Presence is a fact
// about the file; whether the driver accepts a feature is decided later, by a
// real frame, and the player only calls that verified after one came out.
static bool HasNgxEntryPoints(const wchar_t* path)
{
    HMODULE module = LoadLibraryW(path);
    if (!module) return false;
    const char* names[] = {
        "NVSDK_NGX_D3D12_Init",
        "NVSDK_NGX_D3D12_CreateFeature",
        "NVSDK_NGX_D3D12_EvaluateFeature",
        "NVSDK_NGX_D3D12_Shutdown",
    };
    bool all = true;
    for (const char* name : names)
    {
        if (!GetProcAddress(module, name)) all = false;
    }
    FreeLibrary(module);
    return all;
}

// Base path of this exe, which is also where ReShade and the payload live.
static std::wstring ExeDirectory()
{
    wchar_t path[MAX_PATH * 2]{};
    GetModuleFileNameW(nullptr, path, (DWORD)(sizeof(path) / sizeof(path[0])));
    std::wstring dir(path);
    auto slash = dir.find_last_of(L"\\/");
    if (slash != std::wstring::npos) dir.resize(slash);
    return dir;
}

int main(int argc, char** argv)
{
    _setmode(_fileno(stdin), _O_BINARY);
    _setmode(_fileno(stdout), _O_BINARY);
    setvbuf(stdout, nullptr, _IONBF, 0);

    int maxWidth = 0;
    int maxHeight = 0;
    bool probeOnly = false;
    std::string dumpDir;
    bool hdr = false;
    for (int i = 1; i < argc; ++i)
    {
        if (!strcmp(argv[i], "--max-width") && i + 1 < argc) maxWidth = atoi(argv[++i]);
        else if (!strcmp(argv[i], "--max-height") && i + 1 < argc) maxHeight = atoi(argv[++i]);
        else if (!strcmp(argv[i], "--dump-dir") && i + 1 < argc) dumpDir = argv[++i];
        else if (!strcmp(argv[i], "--probe")) probeOnly = true;
        else if (!strcmp(argv[i], "--hdr")) hdr = true;
    }

    Host host;
    host.hdr = hdr;
    host.hwnd = CreateHiddenWindow();
    if (!CreateDevice(host)) return 2;
    if (host.hwnd)
    {
        IDXGIDevice* dxgiDevice = nullptr;
        if (SUCCEEDED(host.device->QueryInterface(__uuidof(IDXGIDevice), (void**)&dxgiDevice)))
        {
            if (SUCCEEDED(DCompositionCreateDevice(dxgiDevice, __uuidof(IDCompositionDevice), (void**)&host.composition))
                && host.composition)
            {
                if (FAILED(host.composition->CreateTargetForHwnd(host.hwnd, TRUE, &host.target)))
                {
                    host.target = nullptr;
                }
            }
            dxgiDevice->Release();
        }
    }

    if (probeOnly)
    {
        // What a probe can honestly answer without pretending to be a frame:
        // the adapter this process opened, and whether the payload beside it
        // carries the NGX D3D12 entry points. The frame itself is the
        // verification, and that is not this mode.
        std::wstring dir = ExeDirectory();
        std::wstring dlss = dir + L"\\nvngx_dlss.dll";
        std::wstring dlssnr = dir + L"\\nvngx_dlssnr.dll";
        const bool hasDlss = HasNgxEntryPoints(dlss.c_str());
        const bool hasNr = HasNgxEntryPoints(dlssnr.c_str());
        std::printf("{\"ok\":true,\"backend\":\"host\",\"mode\":\"probe\",\"adapter\":\"%s\","
                    "\"ngx_exports\":%d,\"nr_exports\":%d}\n",
                    JsonEscape(host.adapter).c_str(), hasDlss ? 1 : 0, hasNr ? 1 : 0);
        std::fflush(stdout);
        if (host.composition) host.composition->Release();
        if (host.target) host.target->Release();
        if (host.context) host.context->Release();
        if (host.device) host.device->Release();
        if (host.hwnd) DestroyWindow(host.hwnd);
        return 0;
    }

    if (!CompileShaders(host)) return 3;


    std::printf("{\"ok\":true,\"backend\":\"host\",\"mode\":\"ready\",\"adapter\":\"%s\",\"max_w\":%d,\"max_h\":%d,\"hdr\":%d}\n",
                JsonEscape(host.adapter).c_str(), maxWidth, maxHeight, host.hdr ? 1 : 0);
    std::fflush(stdout);

    int seq = 0;
    int dumped = 0;
    std::string line;
    std::vector<uint8_t> input;
    std::vector<uint8_t> output;

    while (ReadLine(line))
    {
        if (line.empty()) continue;
        std::string cmd = JStr(line, "cmd");
        if (cmd == "quit")
        {
            break;
        }
        if (cmd != "frame")
        {
            std::printf("{\"ok\":false,\"stage\":\"protocol\",\"error\":\"unknown command\"}\n");
            std::fflush(stdout);
            continue;
        }

        long long w = JInt(line, "w");
        long long h = JInt(line, "h");
        long long pitch = JInt(line, "pitch");
        long long bytes = JInt(line, "bytes");
        if (pitch <= 0) pitch = w * 4;
        if (w <= 0 || h <= 0 || pitch < w * 4 || bytes != pitch * h)
        {
            // The payload length cannot be trusted, so the stream cannot be
            // resynchronised: say so and end the process instead of reading the
            // next frame out of the middle of this one's bytes.
            Fail(host, "protocol", "inconsistent frame header");
            return 0;
        }

        input.resize((size_t)bytes);
        size_t read = 0;
        while (read < input.size())
        {
            size_t got = fread(input.data() + read, 1, input.size() - read, stdin);
            if (got == 0) return 0;   // the player is gone
            read += got;
        }

        // The payload is consumed before any refusal, so one rejected frame does
        // not shift every frame after it.
        if ((maxWidth > 0 && w > maxWidth) || (maxHeight > 0 && h > maxHeight))
        {
            char b[128];
            sprintf_s(b, "frame %lldx%lld exceeds the host limit %dx%d", w, h, maxWidth, maxHeight);
            Fail(host, "size", b);
            continue;
        }

        // The swap chain is the processing size, and it is the frame's own size:
        // no scaling happens in this process any more.
        if ((int)w != host.width || (int)h != host.height)
        {
            if (!CreateSwapChain(host, (int)w, (int)h))
            {
                continue;
            }
        }

        FrameStats stats;
        if (!ProcessFrame(host, input.data(), (int)w, (int)h, (int)pitch, output, stats))
        {
            continue;
        }

        if (!dumpDir.empty() && dumped < 4)
        {
            DumpFrame(dumpDir, dumped, "in", input.data(), (int)w, (int)h);
            DumpFrame(dumpDir, dumped, "out", output.data(), (int)w, (int)h);
        }
        if (!dumpDir.empty()) ++dumped;

        std::printf("{\"ok\":true,\"seq\":%d,\"w\":%d,\"h\":%d,\"bytes\":%zu,\"present\":%d,\"hdr\":%d,"
                    "\"in_ms\":%.3f,\"present_ms\":%.3f,\"read_ms\":%.3f,\"convert_ms\":%.3f}\n",
                    seq, (int)w, (int)h, output.size(), host.presentCount, host.hdr ? 1 : 0,
                    stats.uploadMs, stats.presentMs, stats.readMs, stats.convertMs);
        std::fwrite(output.data(), 1, output.size(), stdout);
        std::fflush(stdout);
        ++seq;
    }

    ReleaseSizeDependent(host);
    if (host.visual) host.visual->Release();
    if (host.target) host.target->Release();
    if (host.composition) host.composition->Release();
    if (host.factory) host.factory->Release();
    if (host.ps) host.ps->Release();
    if (host.vs) host.vs->Release();
    if (host.sampler) host.sampler->Release();
    if (host.context) host.context->Release();
    if (host.device) host.device->Release();
    if (host.hwnd) DestroyWindow(host.hwnd);
    return 0;
}
