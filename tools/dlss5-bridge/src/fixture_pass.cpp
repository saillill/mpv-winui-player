#include "fixture_pass.h"

#include <windows.h>
#include <d3d12.h>
#include <d3dcompiler.h>
#include <dxgi1_6.h>
#include <wrl/client.h>

#include <chrono>
#include <cstdio>
#include <cstring>
#include <vector>

#pragma comment(lib, "d3d12.lib")
#pragma comment(lib, "dxgi.lib")
#pragma comment(lib, "d3dcompiler.lib")

using Microsoft::WRL::ComPtr;

namespace dlss5 {
namespace {

const char* const kShader = R"HLSL(
RWStructuredBuffer<uint> FrameIn  : register(u0);
RWStructuredBuffer<uint> FrameOut : register(u1);

cbuffer Params : register(b0)
{
    uint W;
    uint H;
    uint Strength;
    uint Pad0;
};

uint Pixel(int x, int y)
{
    x = clamp(x, 0, (int)W - 1);
    y = clamp(y, 0, (int)H - 1);
    return FrameIn[y * W + x];
}

uint Channel(uint c, int shift) { return (c >> shift) & 0xFFu; }

uint Mix(uint centre, uint a, uint b, uint c, uint d)
{
    uint sum = a + b + c + d + 2u;
    int average = (int)(sum >> 2);
    int delta = (int)centre - average;
    int adjusted = (int)centre + (delta * (int)Strength) / 100;
    if (adjusted < 0) adjusted = 0;
    if (adjusted > 255) adjusted = 255;
    return (uint)adjusted;
}

[numthreads(8, 8, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
    if (id.x >= W || id.y >= H) return;

    uint c = FrameIn[id.y * W + id.x];
    uint l = Pixel((int)id.x - 1, (int)id.y);
    uint r = Pixel((int)id.x + 1, (int)id.y);
    uint u = Pixel((int)id.x, (int)id.y - 1);
    uint d = Pixel((int)id.x, (int)id.y + 1);

    uint b = Mix(Channel(c, 0),  Channel(l, 0),  Channel(r, 0),  Channel(u, 0),  Channel(d, 0));
    uint g = Mix(Channel(c, 8),  Channel(l, 8),  Channel(r, 8),  Channel(u, 8),  Channel(d, 8));
    uint rr = Mix(Channel(c, 16), Channel(l, 16), Channel(r, 16), Channel(u, 16), Channel(d, 16));
    uint a = Channel(c, 24);

    FrameOut[id.y * W + id.x] = b | (g << 8) | (rr << 16) | (a << 24);
}
)HLSL";

constexpr UINT kBufferAlignment = 256;

UINT64 AlignUp(UINT64 value, UINT64 alignment) {
    return (value + alignment - 1) & ~(alignment - 1);
}

std::string HResultText(const char* what, HRESULT hr) {
    char buffer[256];
    std::snprintf(buffer, sizeof(buffer), "%s failed, hr=0x%08lX", what,
                  static_cast<unsigned long>(hr));
    return buffer;
}

}  // namespace

struct FixturePass::Impl {
    ComPtr<ID3D12Device> device;
    ComPtr<ID3D12CommandQueue> queue;
    ComPtr<ID3D12CommandAllocator> allocator;
    ComPtr<ID3D12GraphicsCommandList> list;
    ComPtr<ID3D12RootSignature> root;
    ComPtr<ID3D12PipelineState> pipeline;
    ComPtr<ID3D12Fence> fence;
    HANDLE fenceEvent = nullptr;
    UINT64 fenceValue = 0;

    ComPtr<ID3D12Resource> input;
    ComPtr<ID3D12Resource> upload;
    ComPtr<ID3D12Resource> output;
    ComPtr<ID3D12Resource> readback;
    UINT64 bufferBytes = 0;
    bool recorded = false;
};

FixturePass::FixturePass() : m_impl(new Impl()) {}

FixturePass::~FixturePass() {
    ReleaseTargets();
    if (m_impl) {
        if (m_impl->fenceEvent) CloseHandle(m_impl->fenceEvent);
        delete m_impl;
        m_impl = nullptr;
    }
}

bool FixturePass::Open(std::string& error) {
    ComPtr<IDXGIFactory6> factory;
    HRESULT hr = CreateDXGIFactory2(0, IID_PPV_ARGS(&factory));
    if (FAILED(hr)) {
        error = HResultText("CreateDXGIFactory2", hr);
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
        return false;
    }

    DXGI_ADAPTER_DESC1 chosenDesc{};
    chosen->GetDesc1(&chosenDesc);
    m_vendorId = chosenDesc.VendorId;
    {
        char name[256]{};
        WideCharToMultiByte(CP_UTF8, 0, chosenDesc.Description, -1, name, sizeof(name) - 1,
                            nullptr, nullptr);
        m_adapterName = name;
    }

    hr = D3D12CreateDevice(chosen.Get(), D3D_FEATURE_LEVEL_11_0, IID_PPV_ARGS(&m_impl->device));
    if (FAILED(hr)) {
        error = HResultText("D3D12CreateDevice", hr);
        return false;
    }

    D3D12_COMMAND_QUEUE_DESC queueDesc{};
    queueDesc.Type = D3D12_COMMAND_LIST_TYPE_COMPUTE;
    hr = m_impl->device->CreateCommandQueue(&queueDesc, IID_PPV_ARGS(&m_impl->queue));
    if (FAILED(hr)) {
        error = HResultText("CreateCommandQueue", hr);
        return false;
    }

    hr = m_impl->device->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_COMPUTE,
                                                IID_PPV_ARGS(&m_impl->allocator));
    if (FAILED(hr)) {
        error = HResultText("CreateCommandAllocator", hr);
        return false;
    }

    hr = m_impl->device->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_COMPUTE,
                                           m_impl->allocator.Get(), nullptr,
                                           IID_PPV_ARGS(&m_impl->list));
    if (FAILED(hr)) {
        error = HResultText("CreateCommandList", hr);
        return false;
    }
    m_impl->list->Close();

    hr = m_impl->device->CreateFence(0, D3D12_FENCE_FLAG_NONE, IID_PPV_ARGS(&m_impl->fence));
    if (FAILED(hr)) {
        error = HResultText("CreateFence", hr);
        return false;
    }
    m_impl->fenceEvent = CreateEventW(nullptr, FALSE, FALSE, nullptr);
    if (!m_impl->fenceEvent) {
        error = "CreateEvent failed";
        return false;
    }

    return EnsureShaders(error);
}

bool FixturePass::EnsureShaders(std::string& error) {
    D3D12_ROOT_PARAMETER parameters[3]{};

    // Root UAVs rather than a descriptor table: one buffer per slot means a
    // heap would be a pool of one, and a root descriptor keeps the dispatch to
    // "set the two GPU addresses" with no allocation in the frame loop.
    parameters[0].ParameterType = D3D12_ROOT_PARAMETER_TYPE_UAV;
    parameters[0].Descriptor.ShaderRegister = 0;
    parameters[0].Descriptor.RegisterSpace = 0;
    parameters[0].ShaderVisibility = D3D12_SHADER_VISIBILITY_ALL;

    parameters[1].ParameterType = D3D12_ROOT_PARAMETER_TYPE_UAV;
    parameters[1].Descriptor.ShaderRegister = 1;
    parameters[1].Descriptor.RegisterSpace = 0;
    parameters[1].ShaderVisibility = D3D12_SHADER_VISIBILITY_ALL;

    parameters[2].ParameterType = D3D12_ROOT_PARAMETER_TYPE_32BIT_CONSTANTS;
    parameters[2].Constants.ShaderRegister = 0;
    parameters[2].Constants.RegisterSpace = 0;
    parameters[2].Constants.Num32BitValues = 4;
    parameters[2].ShaderVisibility = D3D12_SHADER_VISIBILITY_ALL;

    D3D12_ROOT_SIGNATURE_DESC rootDesc{};
    rootDesc.NumParameters = 3;
    rootDesc.pParameters = parameters;
    rootDesc.Flags = D3D12_ROOT_SIGNATURE_FLAG_NONE;

    ComPtr<ID3DBlob> signature;
    ComPtr<ID3DBlob> signatureError;
    HRESULT hr = D3D12SerializeRootSignature(&rootDesc, D3D_ROOT_SIGNATURE_VERSION_1,
                                             &signature, &signatureError);
    if (FAILED(hr)) {
        error = HResultText("D3D12SerializeRootSignature", hr);
        if (signatureError) error += std::string(": ") + static_cast<const char*>(signatureError->GetBufferPointer());
        return false;
    }

    hr = m_impl->device->CreateRootSignature(0, signature->GetBufferPointer(),
                                             signature->GetBufferSize(), IID_PPV_ARGS(&m_impl->root));
    if (FAILED(hr)) {
        error = HResultText("CreateRootSignature", hr);
        return false;
    }

    ComPtr<ID3DBlob> shader;
    ComPtr<ID3DBlob> shaderError;
    hr = D3DCompile(kShader, std::strlen(kShader), "dlss5-fixture-pass.hlsl", nullptr, nullptr,
                    "main", "cs_5_0", D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, &shader, &shaderError);
    if (FAILED(hr)) {
        error = HResultText("D3DCompile", hr);
        if (shaderError) error += std::string(": ") + static_cast<const char*>(shaderError->GetBufferPointer());
        return false;
    }

    D3D12_COMPUTE_PIPELINE_STATE_DESC pipelineDesc{};
    pipelineDesc.pRootSignature = m_impl->root.Get();
    pipelineDesc.CS.pShaderBytecode = shader->GetBufferPointer();
    pipelineDesc.CS.BytecodeLength = shader->GetBufferSize();
    hr = m_impl->device->CreateComputePipelineState(&pipelineDesc, IID_PPV_ARGS(&m_impl->pipeline));
    if (FAILED(hr)) {
        error = HResultText("CreateComputePipelineState", hr);
        return false;
    }

    return true;
}

void FixturePass::ReleaseTargets() {
    if (!m_impl) return;
    m_impl->input.Reset();
    m_impl->upload.Reset();
    m_impl->output.Reset();
    m_impl->readback.Reset();
    m_impl->bufferBytes = 0;
    m_width = 0;
    m_height = 0;
}

bool FixturePass::WaitForGpu(std::string& error) {
    const UINT64 target = ++m_impl->fenceValue;
    HRESULT hr = m_impl->queue->Signal(m_impl->fence.Get(), target);
    if (FAILED(hr)) {
        error = HResultText("queue->Signal", hr);
        return false;
    }
    if (m_impl->fence->GetCompletedValue() < target) {
        hr = m_impl->fence->SetEventOnCompletion(target, m_impl->fenceEvent);
        if (FAILED(hr)) {
            error = HResultText("SetEventOnCompletion", hr);
            return false;
        }
        if (WaitForSingleObject(m_impl->fenceEvent, 10000) != WAIT_OBJECT_0) {
            error = "the GPU did not finish within 10 s";
            return false;
        }
    }
    return true;
}

bool FixturePass::EnsureTargets(uint32_t width, uint32_t height, std::string& error) {
    if (m_impl->input && m_width == width && m_height == height) return true;

    ReleaseTargets();

    const UINT64 bytes = static_cast<UINT64>(width) * height * 4ull;
    m_impl->bufferBytes = bytes;

    D3D12_HEAP_PROPERTIES defaultHeap{};
    defaultHeap.Type = D3D12_HEAP_TYPE_DEFAULT;

    D3D12_HEAP_PROPERTIES uploadHeap{};
    uploadHeap.Type = D3D12_HEAP_TYPE_UPLOAD;

    D3D12_HEAP_PROPERTIES readbackHeap{};
    readbackHeap.Type = D3D12_HEAP_TYPE_READBACK;

    D3D12_RESOURCE_DESC bufferDesc{};
    bufferDesc.Dimension = D3D12_RESOURCE_DIMENSION_BUFFER;
    bufferDesc.Width = bytes;
    bufferDesc.Height = 1;
    bufferDesc.DepthOrArraySize = 1;
    bufferDesc.MipLevels = 1;
    bufferDesc.SampleDesc.Count = 1;
    bufferDesc.Layout = D3D12_TEXTURE_LAYOUT_ROW_MAJOR;
    bufferDesc.Flags = D3D12_RESOURCE_FLAG_ALLOW_UNORDERED_ACCESS;

    HRESULT hr = m_impl->device->CreateCommittedResource(
        &defaultHeap, D3D12_HEAP_FLAG_NONE, &bufferDesc, D3D12_RESOURCE_STATE_COPY_DEST,
        nullptr, IID_PPV_ARGS(&m_impl->input));
    if (FAILED(hr)) {
        error = HResultText("CreateCommittedResource(input)", hr);
        return false;
    }

    D3D12_RESOURCE_DESC stagingDesc = bufferDesc;
    stagingDesc.Flags = D3D12_RESOURCE_FLAG_NONE;
    hr = m_impl->device->CreateCommittedResource(
        &uploadHeap, D3D12_HEAP_FLAG_NONE, &stagingDesc, D3D12_RESOURCE_STATE_GENERIC_READ,
        nullptr, IID_PPV_ARGS(&m_impl->upload));
    if (FAILED(hr)) {
        error = HResultText("CreateCommittedResource(upload)", hr);
        return false;
    }

    hr = m_impl->device->CreateCommittedResource(
        &defaultHeap, D3D12_HEAP_FLAG_NONE, &bufferDesc, D3D12_RESOURCE_STATE_COPY_DEST,
        nullptr, IID_PPV_ARGS(&m_impl->output));
    if (FAILED(hr)) {
        error = HResultText("CreateCommittedResource(output)", hr);
        return false;
    }

    hr = m_impl->device->CreateCommittedResource(
        &readbackHeap, D3D12_HEAP_FLAG_NONE, &stagingDesc, D3D12_RESOURCE_STATE_COPY_DEST,
        nullptr, IID_PPV_ARGS(&m_impl->readback));
    if (FAILED(hr)) {
        error = HResultText("CreateCommittedResource(readback)", hr);
        return false;
    }

    m_width = width;
    m_height = height;
    return true;
}

bool FixturePass::Process(const uint8_t* pixels, uint32_t width, uint32_t height,
                          uint32_t strength, PixelBuffer& output, double& gpuMs,
                          std::string& error) {
    if (!m_impl->device || width == 0 || height == 0) {
        error = "fixture pass is not open";
        return false;
    }
    if (!EnsureTargets(width, height, error)) return false;

    const UINT64 bytes = m_impl->bufferBytes;

    void* mapped = nullptr;
    D3D12_RANGE readRange{0, 0};
    HRESULT hr = m_impl->upload->Map(0, &readRange, &mapped);
    if (FAILED(hr)) {
        error = HResultText("upload->Map", hr);
        return false;
    }
    std::memcpy(mapped, pixels, static_cast<size_t>(bytes));
    m_impl->upload->Unmap(0, nullptr);

    hr = m_impl->allocator->Reset();
    if (FAILED(hr)) {
        error = HResultText("allocator->Reset", hr);
        return false;
    }
    hr = m_impl->list->Reset(m_impl->allocator.Get(), nullptr);
    if (FAILED(hr)) {
        error = HResultText("list->Reset", hr);
        return false;
    }

    m_impl->list->CopyBufferRegion(m_impl->input.Get(), 0, m_impl->upload.Get(), 0, bytes);

    D3D12_RESOURCE_BARRIER barriers[2]{};
    barriers[0].Type = D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
    barriers[0].Transition.pResource = m_impl->input.Get();
    barriers[0].Transition.Subresource = D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES;
    barriers[0].Transition.StateBefore = D3D12_RESOURCE_STATE_COPY_DEST;
    barriers[0].Transition.StateAfter = D3D12_RESOURCE_STATE_UNORDERED_ACCESS;

    barriers[1].Type = D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
    barriers[1].Transition.pResource = m_impl->output.Get();
    barriers[1].Transition.Subresource = D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES;
    barriers[1].Transition.StateBefore = D3D12_RESOURCE_STATE_COPY_DEST;
    barriers[1].Transition.StateAfter = D3D12_RESOURCE_STATE_UNORDERED_ACCESS;

    m_impl->list->ResourceBarrier(2, barriers);

    m_impl->list->SetComputeRootSignature(m_impl->root.Get());
    m_impl->list->SetPipelineState(m_impl->pipeline.Get());
    m_impl->list->SetComputeRootUnorderedAccessView(0, m_impl->input->GetGPUVirtualAddress());
    m_impl->list->SetComputeRootUnorderedAccessView(1, m_impl->output->GetGPUVirtualAddress());
    const UINT constants[4] = {width, height, strength > 100 ? 100u : strength, 0};
    m_impl->list->SetComputeRoot32BitConstants(2, 4, constants, 0);
    m_impl->list->Dispatch((width + 7) / 8, (height + 7) / 8, 1);

    D3D12_RESOURCE_BARRIER toCopy[2]{};
    toCopy[0].Type = D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
    toCopy[0].Transition.pResource = m_impl->input.Get();
    toCopy[0].Transition.Subresource = D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES;
    toCopy[0].Transition.StateBefore = D3D12_RESOURCE_STATE_UNORDERED_ACCESS;
    toCopy[0].Transition.StateAfter = D3D12_RESOURCE_STATE_COPY_DEST;

    toCopy[1].Type = D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
    toCopy[1].Transition.pResource = m_impl->output.Get();
    toCopy[1].Transition.Subresource = D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES;
    toCopy[1].Transition.StateBefore = D3D12_RESOURCE_STATE_UNORDERED_ACCESS;
    toCopy[1].Transition.StateAfter = D3D12_RESOURCE_STATE_COPY_SOURCE;

    m_impl->list->ResourceBarrier(2, toCopy);
    m_impl->list->CopyBufferRegion(m_impl->readback.Get(), 0, m_impl->output.Get(), 0, bytes);

    // The output goes back to COPY_DEST: the next frame copies the upload buffer
    // into it again, and leaving it in COPY_SOURCE would make that copy a
    // validation error rather than a frame.
    D3D12_RESOURCE_BARRIER back{};
    back.Type = D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
    back.Transition.pResource = m_impl->output.Get();
    back.Transition.Subresource = D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES;
    back.Transition.StateBefore = D3D12_RESOURCE_STATE_COPY_SOURCE;
    back.Transition.StateAfter = D3D12_RESOURCE_STATE_COPY_DEST;
    m_impl->list->ResourceBarrier(1, &back);

    hr = m_impl->list->Close();
    if (FAILED(hr)) {
        error = HResultText("list->Close", hr);
        return false;
    }

    const auto started = std::chrono::steady_clock::now();
    ID3D12CommandList* lists[] = {m_impl->list.Get()};
    m_impl->queue->ExecuteCommandLists(1, lists);
    if (!WaitForGpu(error)) return false;
    const auto finished = std::chrono::steady_clock::now();
    gpuMs = std::chrono::duration<double, std::milli>(finished - started).count();

    D3D12_RANGE written{0, static_cast<SIZE_T>(bytes)};
    hr = m_impl->readback->Map(0, &written, &mapped);
    if (FAILED(hr)) {
        error = HResultText("readback->Map", hr);
        return false;
    }
    output.width = width;
    output.height = height;
    output.bytes.assign(static_cast<const char*>(mapped), static_cast<size_t>(bytes));
    D3D12_RANGE none{0, 0};
    m_impl->readback->Unmap(0, &none);
    return true;
}

void FixtureReference(const uint8_t* in, uint8_t* out, uint32_t width, uint32_t height,
                      uint32_t strength) {
    if (strength > 100) strength = 100;
    auto pixel = [&](int x, int y) -> const uint8_t* {
        if (x < 0) x = 0;
        if (y < 0) y = 0;
        if (x >= static_cast<int>(width)) x = static_cast<int>(width) - 1;
        if (y >= static_cast<int>(height)) y = static_cast<int>(height) - 1;
        return in + (static_cast<size_t>(y) * width + static_cast<size_t>(x)) * 4;
    };

    for (uint32_t y = 0; y < height; ++y) {
        for (uint32_t x = 0; x < width; ++x) {
            const uint8_t* c = pixel(static_cast<int>(x), static_cast<int>(y));
            const uint8_t* l = pixel(static_cast<int>(x) - 1, static_cast<int>(y));
            const uint8_t* r = pixel(static_cast<int>(x) + 1, static_cast<int>(y));
            const uint8_t* u = pixel(static_cast<int>(x), static_cast<int>(y) - 1);
            const uint8_t* d = pixel(static_cast<int>(x), static_cast<int>(y) + 1);
            uint8_t* o = out + (static_cast<size_t>(y) * width + x) * 4;
            for (int channel = 0; channel < 3; ++channel) {
                const int sum = l[channel] + r[channel] + u[channel] + d[channel] + 2;
                const int average = sum >> 2;
                const int delta = static_cast<int>(c[channel]) - average;
                int adjusted = static_cast<int>(c[channel])
                    + (delta * static_cast<int>(strength)) / 100;
                if (adjusted < 0) adjusted = 0;
                if (adjusted > 255) adjusted = 255;
                o[channel] = static_cast<uint8_t>(adjusted);
            }
            o[3] = c[3];
        }
    }
}

}  // namespace dlss5
