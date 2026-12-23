// The real NGX backend: Neural Rendering, NGX feature id 18.
//
// This is not the self-check pass. It opens the driver's NGX core
// (`_nvngx.dll`, a driver component this app never ships), loads the
// user-supplied model (`nvngx_dlssnr.dll`, never shipped or copied here), opens
// an NGX session, creates feature 18, binds the resources the community call
// sequence binds, evaluates one frame, and releases everything it created.
//
// The entry points are resolved by name at run time rather than linked, because
// neither the model nor the core is a build dependency: there is no NVIDIA SDK
// on the build machine and this app may not redistribute either binary. The
// declarations below are the ABI facts the community projects expose in their
// source; no code from them is copied. Where their license is unclear
// (`dlss5-nr-player` has no LICENSE file) only the call sequence, parameter
// names and feature id are used, which are interface facts rather than
// expression.
//
// What this backend can and cannot say:
//   * without a user-supplied model it reports `runtime-missing` and refuses to
//     create a feature; it never substitutes the fixture pass or a shader;
//   * when a model is present it runs the real calls, and only a successful
//     Evaluate is reported as a real NGX frame;
//   * it cannot prove image quality. That is a separate, visual claim.

#pragma once

#include <cstdint>
#include <string>
#include <utility>
#include <vector>

#include "fixture_pass.h"

namespace dlss5 {

// The feature id the Neon/RenoDX-style community runtimes create for DLSS 5
// Neural Rendering. Pinned in one place so a probe, a log line and a test cannot
// disagree about what was requested.
constexpr int kNgxNeuralRenderingFeatureId = 18;

// This translation unit exists, so the backend is compiled in. `probe` reports
// it as `backend.ngx=true` regardless of whether a runtime was found.
constexpr bool kNgxBackendCompiled = true;

struct NgxExport {
    std::string name;
    bool present = false;
};

struct NgxProbe {
    bool compiled = kNgxBackendCompiled;
    int feature = kNgxNeuralRenderingFeatureId;

    bool coreFound = false;
    std::string corePath;
    bool coreLoadable = false;
    bool coreOk = false;
    std::string coreLoadError;
    std::vector<NgxExport> coreExports;

    std::string modelName = "nvngx_dlssnr.dll";
    std::string modelPath;
    bool modelPresent = false;
    bool modelLoadable = false;
    bool modelContractStub = false;
    std::string modelLoadError;
    std::vector<NgxExport> modelExports;

    // "ready" | "core-missing" | "core-unloadable" | "core-incomplete" |
    // "runtime-missing" | "runtime-unloadable" | "runtime-without-ngx-exports"
    std::string status;
    std::string detail;
};

// File and export facts only. This does not open an NGX session, so it is cheap
// enough to run on every visit to the settings card. `coreOverride` is honoured
// only when `allowCoreOverride` is true, which the CLI sets for the contract
// test alone: a normal probe must look at the driver's own core.
NgxProbe ProbeNgx(const std::string& runtimePath, const std::string& coreOverride,
                  bool allowCoreOverride);

// Core-only facts: used by the session diagnostic, which must not need a model
// to answer whether the driver's NGX core can be opened on this machine.
NgxProbe ProbeNgxCore(const std::string& coreOverride, bool allowCoreOverride);

struct NgxOptions {
    std::string runtimePath;
    std::string coreOverride;
    bool contractTest = false;
    // Open the driver's core and read its capability block only: no model, no
    // feature. This is the diagnostic that can run on a machine that has no
    // runtime at all, and it is the only place a real NGX capability value is
    // read.
    bool coreOnly = false;
    // Stable, unregistered identity for a custom-engine session. Overridable so
    // an owner of an NVIDIA project id can supply their own; nothing is
    // downloaded or impersonated.
    std::string projectId;
    int intensityPercent = 100;
    int style = 1;
    int preset = 3;
    // When set, the core and the model are asked to report through their own
    // logging block, and those lines are appended here. This is how a refusal
    // stops being a bare result code: the driver's core says which feature it
    // looked for and what it could not initialise.
    std::string logPath;
    // Which call shape to use: "auto" (the core's create, the documented route),
    // "core" forced, or "model" (the payload's own create/evaluate, which is the
    // route a caller shim exists for). Recorded in the steps either way, because
    // the two shapes fail with different result codes and the difference is the
    // diagnosis.
    std::string route = "auto";
    // The application id given to the core's Init_Ext and, on the model route, to
    // the payload's own init. The default is this app's unregistered identity;
    // the switch exists because the payload may only accept the id the driver's
    // own log attributes to a working session, and that is a measurement, not a
    // guess to hard-code.
    unsigned long long appId = 0x1000000ULL;
};

struct NgxStep {
    std::string step;
    int result = 0;
    std::string detail;
};

// One session. Thread-affine: the player's preview loop calls it from one
// worker thread, and the tests call it from one thread.
class NgxBackend {
public:
    NgxBackend();
    ~NgxBackend();

    NgxBackend(const NgxBackend&) = delete;
    NgxBackend& operator=(const NgxBackend&) = delete;

    bool Open(const NgxOptions& options, std::string& error);

    // Runs feature 18 on one BGRA8 frame. `gpuMs` is measured around the command
    // list execution, not estimated.
    bool Process(const uint8_t* pixels, uint32_t width, uint32_t height, PixelBuffer& output,
                 double& gpuMs, std::string& error);

    // Releases the feature, the parameter block and the session, in that order,
    // and records each result. Called explicitly so the release sequence is part
    // of the reported steps instead of happening after the result was printed.
    void Close();

    bool SetIntensity(int percent, std::string& error);

    const std::string& AdapterName() const { return m_adapterName; }
    bool IsNvidia() const { return m_vendorId == 0x10DE; }
    bool IsContractTest() const { return m_options.contractTest; }
    bool ContractModel() const { return m_contractModel; }
    const std::vector<NgxStep>& Steps() const { return m_steps; }

    // What the core's capability block said, if a session was opened.
    bool QueriedCapability() const { return m_queriedCapability; }
    bool NeuralAvailable() const { return m_neuralAvailable; }
    bool NeedsUpdatedDriver() const { return m_needsUpdatedDriver; }
    unsigned int MinimumDriverMajor() const { return m_minimumDriverMajor; }
    unsigned int MinimumDriverMinor() const { return m_minimumDriverMinor; }
    int FeatureInitResult() const { return m_featureInitResult; }

    // Last evaluate's output differed from its input. Evidence that something
    // wrote the output resource, not evidence that the image is correct.
    bool LastOutputChanged() const { return m_lastOutputChanged; }

private:
    struct Impl;
    Impl* m_impl = nullptr;

    bool EnsureTargets(uint32_t width, uint32_t height, std::string& error);
    void ReleaseTargets();
    bool WaitForGpu(std::string& error);    NgxOptions m_options;
    std::vector<NgxStep> m_steps;
    std::string m_adapterName;
    uint32_t m_vendorId = 0;
    bool m_queriedCapability = false;
    bool m_neuralAvailable = false;
    bool m_needsUpdatedDriver = false;
    unsigned int m_minimumDriverMajor = 0;
    unsigned int m_minimumDriverMinor = 0;
    int m_featureInitResult = 0;
    bool m_lastOutputChanged = false;
    bool m_contractModel = false;

    void Record(const std::string& step, int result, const std::string& detail = std::string());
};

}  // namespace dlss5
