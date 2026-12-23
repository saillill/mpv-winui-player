// A real D3D12 pass that stands in for the Neural Rendering kernel.
//
// It is not DLSS and never claims to be: it is the *host side* of the bridge --
// device selection, upload, dispatch, fence, readback -- executed for real on
// the GPU so the transport, timing, failure and fallback paths of the adapter
// can be measured without a proprietary runtime. The status line says which
// backend produced a frame, and the fixture backend is labelled as such.
//
// The pixel rule is integer-only on purpose: it is exactly reproducible on the
// CPU, so a test can compare every byte the GPU produced against an independent
// reference implementation instead of trusting a tolerance.

#pragma once

#include <cstdint>
#include <string>

namespace dlss5 {

struct PixelBuffer {
    uint32_t width = 0;
    uint32_t height = 0;
    // Tightly packed BGRA8, width * height * 4 bytes.
    std::string bytes;
};

// Long-lived D3D12 device + command objects. One instance per process; the
// bridge opens it once and reuses it for every frame, which is what keeps the
// per-frame cost to a dispatch instead of a device creation.
class FixturePass {
public:
    FixturePass();
    ~FixturePass();

    FixturePass(const FixturePass&) = delete;
    FixturePass& operator=(const FixturePass&) = delete;

    // Selects the first adapter whose vendor id matches NVIDIA (0x10DE), falling
    // back to the default adapter. Returns false and fills `error` when no
    // D3D12 device can be created at all -- on a machine without a driver this
    // is reported, not hidden.
    bool Open(std::string& error);

    // Runs the pass on one BGRA8 frame. `strength` is the one parameter the
    // fixture honours, in percent: 0 is an exact passthrough, 100 is the full
    // rule. It exists so the adapter's parameter path is exercised by something
    // that changes the output and can be checked, rather than by a number that
    // is stored and ignored. Thread-affine: call from one thread.
    bool Process(const uint8_t* pixels, uint32_t width, uint32_t height, uint32_t strength,
                 PixelBuffer& output, double& gpuMs, std::string& error);

    const std::string& AdapterName() const { return m_adapterName; }
    uint32_t AdapterVendorId() const { return m_vendorId; }
    bool IsNvidia() const { return m_vendorId == 0x10DE; }

private:
    bool EnsureShaders(std::string& error);
    bool EnsureTargets(uint32_t width, uint32_t height, std::string& error);
    void ReleaseTargets();
    bool WaitForGpu(std::string& error);

    struct Impl;
    Impl* m_impl = nullptr;
    std::string m_adapterName;
    uint32_t m_vendorId = 0;
    uint32_t m_width = 0;
    uint32_t m_height = 0;
};

// The reference implementation of the fixture's pixel rule, shared by the
// bridge's own self-check and by the tests. `width`/`height` are the frame
// size; edges are clamped the same way the shader clamps them, and `strength`
// is the same percentage. Integer arithmetic only, so GPU and CPU agree byte
// for byte instead of within a tolerance.
void FixtureReference(const uint8_t* in, uint8_t* out, uint32_t width, uint32_t height,
                      uint32_t strength);

}  // namespace dlss5
