// dlss5-bridge: the adapter between mpvw's playback window and a video
// enhancement backend.
//
// Why a separate process: the kernels this bridge is built for live in
// third-party runtimes that a player must be able to do without. A fault in one
// costs a preview, not the player, so every call happens here, behind a pipe
// that can be closed.
//
// Two backends exist in this binary and they are not interchangeable:
//   * `ngx`      -- Neural Rendering, NGX feature 18. Real init/create/evaluate/
//                   release calls against the driver's NGX core and a
//                   user-supplied model. Requires a runtime; refuses to run
//                   otherwise and never falls back to the fixture.
//   * `fixture`  -- the self-check D3D12 pass. Real GPU work, not DLSS, and it
//                   exists so the transport can be measured without a
//                   proprietary kernel. The player never labels it as DLSS.
//
// The runtime scan (files, SHA-256, exports, Authenticode) is shared by both.

#include <windows.h>
#include <fcntl.h>
#include <io.h>
#include <stdio.h>

#include <algorithm>
#include <chrono>
#include <cstdint>
#include <cstring>
#include <string>
#include <vector>

#include "fixture_pass.h"
#include "ngx_backend.h"
#include "runtime_scan.h"

namespace {

const char* const kVersion = "2.0.0";

std::string JsonEscape(const std::string& text);

void PrintLine(const std::string& line) {
    std::fwrite(line.data(), 1, line.size(), stdout);
    std::fputc('\n', stdout);
    std::fflush(stdout);
}

std::string JsonEscape(const std::string& text) {
    std::string out;
    out.reserve(text.size() + 8);
    for (unsigned char c : text) {
        switch (c) {
            case '"': out += "\\\""; break;
            case '\\': out += "\\\\"; break;
            case '\n': out += "\\n"; break;
            case '\r': out += "\\r"; break;
            case '\t': out += "\\t"; break;
            default:
                if (c < 0x20) {
                    char buffer[8];
                    std::snprintf(buffer, sizeof(buffer), "\\u%04x", c);
                    out += buffer;
                } else {
                    out += static_cast<char>(c);
                }
        }
    }
    return out;
}

std::string Quoted(const std::string& text) {
    return "\"" + JsonEscape(text) + "\"";
}

// Minimal readers for the one-line JSON objects that cross the pipe. A full
// parser would be a dependency; the bridge only ever receives objects it
// defined itself, with flat, known keys.
bool JsonFindValue(const std::string& line, const std::string& key, size_t& at) {
    const std::string needle = "\"" + key + "\"";
    size_t pos = line.find(needle);
    if (pos == std::string::npos) return false;
    pos = line.find(':', pos + needle.size());
    if (pos == std::string::npos) return false;
    ++pos;
    while (pos < line.size() && (line[pos] == ' ' || line[pos] == '\t')) ++pos;
    at = pos;
    return true;
}

bool JsonGetInt(const std::string& line, const std::string& key, long long& value) {
    size_t at = 0;
    if (!JsonFindValue(line, key, at)) return false;
    char* end = nullptr;
    value = std::strtoll(line.c_str() + at, &end, 10);
    return end != line.c_str() + at;
}

bool JsonGetString(const std::string& line, const std::string& key, std::string& value) {
    size_t at = 0;
    if (!JsonFindValue(line, key, at)) return false;
    if (at >= line.size() || line[at] != '"') return false;
    ++at;
    std::string out;
    while (at < line.size() && line[at] != '"') {
        if (line[at] == '\\' && at + 1 < line.size()) {
            ++at;
            switch (line[at]) {
                case 'n': out += '\n'; break;
                case 't': out += '\t'; break;
                case 'r': out += '\r'; break;
                default: out += line[at];
            }
        } else {
            out += line[at];
        }
        ++at;
    }
    value = out;
    return true;
}

std::string ExportsJson(const std::vector<dlss5::NgxExport>& exports) {
    std::string json = "{";
    bool first = true;
    for (const auto& entry : exports) {
        if (!first) json += ",";
        first = false;
        json += Quoted(entry.name) + ":" + (entry.present ? "true" : "false");
    }
    return json + "}";
}

std::string ProbeJson(const dlss5::RuntimeScan& scan, const dlss5::NgxProbe& ngx,
                      const dlss5::FixturePass& pass, bool passOpen,
                      const std::string& passError) {
    std::string json;
    json += "{\"schema\":2,\"bridge\":" + Quoted(kVersion);
    json += ",\"runtime\":{";
    json += "\"requested\":" + Quoted(scan.requested);
    json += ",\"resolved\":" + Quoted(scan.resolved);
    json += ",\"found\":";
    json += scan.found ? "true" : "false";
    json += ",\"directory\":";
    json += scan.directory ? "true" : "false";
    json += ",\"files\":[";
    bool first = true;
    for (const auto& file : scan.files) {
        if (!first) json += ",";
        first = false;
        json += "{\"name\":" + Quoted(file.name);
        json += ",\"present\":";
        json += file.present ? "true" : "false";
        json += ",\"bytes\":" + std::to_string(file.bytes);
        json += ",\"sha256\":" + Quoted(file.sha256);
        json += "}";
    }
    json += "]";
    json += ",\"loadable\":";
    json += scan.probe.loadable ? "true" : "false";
    json += ",\"loadError\":" + Quoted(scan.probe.loadError);
    json += ",\"exports\":{";
    first = true;
    for (const auto& entry : scan.probe.exports) {
        if (!first) json += ",";
        first = false;
        json += Quoted(entry.first) + ":" + (entry.second ? "true" : "false");
    }
    json += "}";
    json += ",\"signature\":{\"state\":" + Quoted(scan.signature.state);
    json += ",\"subject\":" + Quoted(scan.signature.subject);
    json += ",\"status\":" + std::to_string(scan.signature.status) + "}";
    json += "}";

    json += ",\"gpu\":{\"open\":";
    json += passOpen ? "true" : "false";
    json += ",\"adapter\":" + Quoted(passOpen ? pass.AdapterName() : std::string());
    json += ",\"vendor\":" + std::to_string(passOpen ? pass.AdapterVendorId() : 0u);
    json += ",\"nvidia\":";
    json += passOpen && pass.IsNvidia() ? "true" : "false";
    json += ",\"error\":" + Quoted(passError);
    json += "}";

    // `ngx` is the compile-time fact ("is the real feature-18 backend in this
    // binary"); `ngxStatus` is the run-time fact ("can it run on this machine
    // with the runtime the user pointed at"). Keeping them apart is what lets
    // the card say "built in, needs your runtime" instead of either pretending
    // to be complete or pretending to be incapable.
    json += ",\"backend\":{\"fixture\":";
    json += passOpen ? "true" : "false";
    json += ",\"ngx\":";
    json += ngx.compiled ? "true" : "false";
    json += ",\"feature\":" + std::to_string(ngx.feature);
    json += ",\"ngxStatus\":" + Quoted(ngx.status);
    json += ",\"ngxDetail\":" + Quoted(ngx.detail);
    json += ",\"ngxCore\":{\"found\":";
    json += ngx.coreFound ? "true" : "false";
    json += ",\"path\":" + Quoted(ngx.corePath);
    json += ",\"loadable\":";
    json += ngx.coreLoadable ? "true" : "false";
    json += ",\"error\":" + Quoted(ngx.coreLoadError);
    json += ",\"exports\":" + ExportsJson(ngx.coreExports);
    json += "}";
    json += ",\"ngxModel\":{\"name\":" + Quoted(ngx.modelName);
    json += ",\"path\":" + Quoted(ngx.modelPath);
    json += ",\"present\":";
    json += ngx.modelPresent ? "true" : "false";
    json += ",\"loadable\":";
    json += ngx.modelLoadable ? "true" : "false";
    json += ",\"contractStub\":";
    json += ngx.modelContractStub ? "true" : "false";
    json += ",\"error\":" + Quoted(ngx.modelLoadError);
    json += ",\"exports\":" + ExportsJson(ngx.modelExports);
    json += "}";
    json += ",\"ngxReason\":" +
        Quoted(ngx.compiled ? std::string("the NGX backend is compiled in; it needs a user-supplied runtime")
                             : std::string("built without the NGX backend"));
    json += "}";
    json += "}";
    return json;
}

bool ReadExact(std::vector<uint8_t>& buffer, size_t bytes) {
    buffer.resize(bytes);
    size_t read = 0;
    while (read < bytes) {
        const size_t got = std::fread(buffer.data() + read, 1, bytes - read, stdin);
        if (got == 0) return false;
        read += got;
    }
    return true;
}

bool ReadLine(std::string& line) {
    line.clear();
    char buffer[4096];
    while (std::fgets(buffer, sizeof(buffer), stdin)) {
        line += buffer;
        if (!line.empty() && line.back() == '\n') {
            line.pop_back();
            if (!line.empty() && line.back() == '\r') line.pop_back();
            return true;
        }
    }
    return !line.empty();
}

struct ServeOptions {
    std::string backend = "fixture";
    std::string runtime;
    std::string core;
    bool contractTest = false;
    std::string projectId;
    std::string ngxLog;
    std::string route = "auto";
    unsigned long long appId = 0x1000000ULL;
    uint32_t strength = 100;
    int style = 1;
    int preset = 3;
};

int Serve(const ServeOptions& options) {
    dlss5::FixturePass pass;
    std::string passError;
    bool passOpen = pass.Open(passError);

    if (options.backend == "ngx") {
        dlss5::NgxOptions ngxOptions;
        ngxOptions.runtimePath = options.runtime;
        ngxOptions.coreOverride = options.core;
        ngxOptions.contractTest = options.contractTest;
        ngxOptions.projectId = options.projectId;
        ngxOptions.intensityPercent = static_cast<int>(options.strength);
        ngxOptions.style = options.style;
        ngxOptions.preset = options.preset;
        ngxOptions.logPath = options.ngxLog;
        ngxOptions.route = options.route;
    ngxOptions.appId = options.appId;

        dlss5::NgxBackend ngx;
        std::string ngxError;
        if (!ngx.Open(ngxOptions, ngxError)) {
            // Refusing to start is the honest outcome: the caller must not see
            // a fixture frame labelled as the runtime's output.
            PrintLine("{\"ready\":false,\"ok\":false,\"backend\":\"ngx\",\"feature\":18,\"error\":" +
                      Quoted(ngxError) + ",\"adapter\":" + Quoted(passOpen ? pass.AdapterName() : std::string()) +
                      "}");
            return 2;
        }

        std::string ready = "{\"ready\":true,\"ok\":true,\"backend\":\"ngx\"";
        ready += ",\"feature\":18,\"contract\":";
        ready += options.contractTest ? "true" : "false";
        ready += ",\"bridge\":" + Quoted(kVersion);
        ready += ",\"gpu\":" + Quoted(ngx.AdapterName());
        ready += ",\"nvidia\":";
        ready += ngx.IsNvidia() ? "true" : "false";
        ready += ",\"ngxAvailable\":";
        ready += ngx.NeuralAvailable() ? "true" : "false";
        ready += "}";
        PrintLine(ready);

        for (;;) {
            std::string header;
            if (!ReadLine(header)) return 0;

            std::string cmd;
            if (!JsonGetString(header, "cmd", cmd)) {
                PrintLine("{\"ok\":false,\"error\":\"header carried no cmd\"}");
                continue;
            }
            if (cmd == "quit") return 0;
            if (cmd == "config") {
                long long value = 0;
                if (JsonGetInt(header, "strength", value)) {
                    std::string configError;
                    ngx.SetIntensity(static_cast<int>(std::clamp<long long>(value, 0, 100)),
                                     configError);
                }
                if (JsonGetInt(header, "intensity", value)) {
                    std::string configError;
                    ngx.SetIntensity(static_cast<int>(std::clamp<long long>(value, 0, 100)),
                                     configError);
                }
                PrintLine("{\"ok\":true}");
                continue;
            }
            if (cmd == "probe") {
                const dlss5::NgxProbe ngxProbe =
                    dlss5::ProbeNgx(options.runtime, options.core, options.contractTest);
                const dlss5::RuntimeScan scan = dlss5::ScanRuntime(options.runtime);
                PrintLine(ProbeJson(scan, ngxProbe, pass, passOpen, passError));
                continue;
            }
            if (cmd != "frame") {
                PrintLine("{\"ok\":false,\"error\":\"unknown cmd\"}");
                continue;
            }

            long long width = 0, height = 0, bytes = 0, pitch = 0, seq = 0;
            JsonGetInt(header, "w", width);
            JsonGetInt(header, "h", height);
            JsonGetInt(header, "bytes", bytes);
            JsonGetInt(header, "pitch", pitch);
            JsonGetInt(header, "seq", seq);
            if (width <= 0 || height <= 0 || width > 8192 || height > 8192) {
                PrintLine("{\"ok\":false,\"error\":\"frame size out of range\"}");
                continue;
            }
            if (pitch != width * 4 || bytes != pitch * height) {
                PrintLine("{\"ok\":false,\"error\":\"frame must be tightly packed BGRA\"}");
                continue;
            }
            std::vector<uint8_t> input;
            if (!ReadExact(input, static_cast<size_t>(bytes))) {
                PrintLine("{\"ok\":false,\"error\":\"frame payload truncated\"}");
                return 1;
            }

            dlss5::PixelBuffer output;
            double gpuMs = 0.0;
            std::string error;
            if (!ngx.Process(input.data(), static_cast<uint32_t>(width),
                             static_cast<uint32_t>(height), output, gpuMs, error)) {
                PrintLine("{\"ok\":false,\"seq\":" + std::to_string(seq) + ",\"error\":" +
                          Quoted(error) + "}");
                continue;
            }
            std::string response = "{\"ok\":true,\"seq\":" + std::to_string(seq);
            response += ",\"w\":" + std::to_string(output.width);
            response += ",\"h\":" + std::to_string(output.height);
            response += ",\"pitch\":" + std::to_string(output.width * 4);
            response += ",\"bytes\":" + std::to_string(output.bytes.size());
            response += ",\"gpu_ms\":" + std::to_string(gpuMs);
            response += ",\"backend\":\"ngx\",\"feature\":18";
            response += ",\"output_written\":";
            response += ngx.LastOutputChanged() ? "true" : "false";
            response += "}";
            PrintLine(response);
            std::fwrite(output.bytes.data(), 1, output.bytes.size(), stdout);
            std::fflush(stdout);
        }
    }

    std::string ready = "{\"ready\":true,\"bridge\":" + Quoted(kVersion);
    ready += ",\"backend\":\"fixture\"";
    ready += ",\"gpu\":" + Quoted(passOpen ? pass.AdapterName() : std::string());
    ready += ",\"ok\":" + std::string(passOpen ? "true" : "false");
    ready += ",\"error\":" + Quoted(passError);
    ready += "}";
    PrintLine(ready);

    uint32_t strength = options.strength;
    for (;;) {
        std::string header;
        if (!ReadLine(header)) return 0;

        std::string cmd;
        if (!JsonGetString(header, "cmd", cmd)) {
            PrintLine("{\"ok\":false,\"error\":\"header carried no cmd\"}");
            continue;
        }
        if (cmd == "quit") return 0;

        if (cmd == "config") {
            long long next = 0;
            if (JsonGetInt(header, "strength", next)) strength = static_cast<uint32_t>(std::clamp<long long>(next, 0, 100));
            PrintLine("{\"ok\":true,\"strength\":" + std::to_string(strength) + "}");
            continue;
        }

        if (cmd == "probe") {
            const dlss5::RuntimeScan scan = dlss5::ScanRuntime(options.runtime);
            const dlss5::NgxProbe ngxProbe = dlss5::ProbeNgx(options.runtime, options.core, options.contractTest);
            PrintLine(ProbeJson(scan, ngxProbe, pass, passOpen, passError));
            continue;
        }

        if (cmd != "frame") {
            PrintLine("{\"ok\":false,\"error\":\"unknown cmd\"}");
            continue;
        }

        long long width = 0, height = 0, bytes = 0, pitch = 0, seq = 0;
        JsonGetInt(header, "w", width);
        JsonGetInt(header, "h", height);
        JsonGetInt(header, "bytes", bytes);
        JsonGetInt(header, "pitch", pitch);
        JsonGetInt(header, "seq", seq);

        if (width <= 0 || height <= 0 || width > 8192 || height > 8192) {
            PrintLine("{\"ok\":false,\"error\":\"frame size out of range\"}");
            continue;
        }
        if (pitch != width * 4 || bytes != pitch * height) {
            PrintLine("{\"ok\":false,\"error\":\"frame must be tightly packed BGRA\"}");
            continue;
        }

        std::vector<uint8_t> input;
        if (!ReadExact(input, static_cast<size_t>(bytes))) {
            PrintLine("{\"ok\":false,\"error\":\"frame payload truncated\"}");
            return 1;
        }

        if (!passOpen) {
            PrintLine("{\"ok\":false,\"seq\":" + std::to_string(seq) +
                      ",\"error\":\"no D3D12 device\",\"detail\":" + Quoted(passError) + "}");
            continue;
        }

        dlss5::PixelBuffer output;
        double gpuMs = 0.0;
        std::string error;
        if (!pass.Process(input.data(), static_cast<uint32_t>(width), static_cast<uint32_t>(height),
                          strength, output, gpuMs, error)) {
            PrintLine("{\"ok\":false,\"seq\":" + std::to_string(seq) +
                      ",\"error\":" + Quoted(error) + "}");
            continue;
        }

        std::string response = "{\"ok\":true,\"seq\":" + std::to_string(seq);
        response += ",\"w\":" + std::to_string(output.width);
        response += ",\"h\":" + std::to_string(output.height);
        response += ",\"pitch\":" + std::to_string(output.width * 4);
        response += ",\"bytes\":" + std::to_string(output.bytes.size());
        response += ",\"gpu_ms\":" + std::to_string(gpuMs);
        response += ",\"strength\":" + std::to_string(strength);
        response += ",\"backend\":\"fixture\"}";
        PrintLine(response);
        std::fwrite(output.bytes.data(), 1, output.bytes.size(), stdout);
        std::fflush(stdout);
    }
}

bool LoadFile(const std::string& path, std::vector<uint8_t>& bytes) {
    FILE* file = nullptr;
    if (fopen_s(&file, path.c_str(), "rb") != 0 || !file) return false;
    fseek(file, 0, SEEK_END);
    const long size = ftell(file);
    fseek(file, 0, SEEK_SET);
    if (size < 0) {
        fclose(file);
        return false;
    }
    bytes.resize(static_cast<size_t>(size));
    const size_t read = bytes.empty() ? 0 : fread(bytes.data(), 1, bytes.size(), file);
    fclose(file);
    return read == bytes.size();
}

bool SaveFile(const std::string& path, const std::string& bytes) {
    FILE* file = nullptr;
    if (fopen_s(&file, path.c_str(), "wb") != 0 || !file) return false;
    const size_t written = fwrite(bytes.data(), 1, bytes.size(), file);
    fclose(file);
    return written == bytes.size();
}

int RenderOne(const std::string& inputPath, const std::string& outputPath, uint32_t width,
              uint32_t height, uint32_t strength) {
    std::vector<uint8_t> input;
    if (!LoadFile(inputPath, input)) {
        PrintLine("{\"ok\":false,\"error\":\"input not readable\"}");
        return 2;
    }
    if (input.size() != static_cast<size_t>(width) * height * 4) {
        PrintLine("{\"ok\":false,\"error\":\"input is not width*height*4 BGRA bytes\"}");
        return 2;
    }

    dlss5::FixturePass pass;
    std::string error;
    if (!pass.Open(error)) {
        PrintLine("{\"ok\":false,\"error\":" + Quoted(error) + "}");
        return 3;
    }

    dlss5::PixelBuffer output;
    double gpuMs = 0.0;
    if (!pass.Process(input.data(), width, height, strength, output, gpuMs, error)) {
        PrintLine("{\"ok\":false,\"error\":" + Quoted(error) + "}");
        return 4;
    }
    if (!SaveFile(outputPath, output.bytes)) {
        PrintLine("{\"ok\":false,\"error\":\"output not writable\"}");
        return 2;
    }

    // Say whether the CPU reference agrees with what the GPU produced. This is
    // the difference between "a frame was written" and "the pass did what it
    // says", and it costs one more pass over the image.
    std::vector<uint8_t> reference(input.size());
    dlss5::FixtureReference(input.data(), reference.data(), width, height, strength);
    const bool matches = reference.size() == output.bytes.size()
        && std::memcmp(reference.data(), output.bytes.data(), reference.size()) == 0;

    std::string json = "{\"ok\":true,\"w\":" + std::to_string(output.width);
    json += ",\"h\":" + std::to_string(output.height);
    json += ",\"bytes\":" + std::to_string(output.bytes.size());
    json += ",\"gpu_ms\":" + std::to_string(gpuMs);
    json += ",\"strength\":" + std::to_string(strength);
    json += ",\"matches_reference\":";
    json += matches ? "true" : "false";
    json += ",\"adapter\":" + Quoted(pass.AdapterName());
    json += ",\"nvidia\":";
    json += pass.IsNvidia() ? "true" : "false";
    json += ",\"backend\":\"fixture\"}";
    PrintLine(json);
    return matches ? 0 : 5;
}

int SelfTest() {
    const uint32_t width = 24, height = 12, strength = 100;
    std::vector<uint8_t> input(static_cast<size_t>(width) * height * 4);
    for (uint32_t i = 0; i < input.size(); ++i) {
        input[i] = static_cast<uint8_t>((i * 37u + 11u) & 0xFFu);
    }

    dlss5::FixturePass pass;
    std::string error;
    if (!pass.Open(error)) {
        PrintLine("{\"ok\":false,\"error\":" + Quoted(error) + "}");
        return 3;
    }
    dlss5::PixelBuffer output;
    double gpuMs = 0.0;
    if (!pass.Process(input.data(), width, height, strength, output, gpuMs, error)) {
        PrintLine("{\"ok\":false,\"error\":" + Quoted(error) + "}");
        return 4;
    }

    std::vector<uint8_t> reference(input.size());
    dlss5::FixtureReference(input.data(), reference.data(), width, height, strength);
    const bool matches = std::memcmp(reference.data(), output.bytes.data(), reference.size()) == 0;

    std::string json = "{\"ok\":true,\"matches_reference\":";
    json += matches ? "true" : "false";
    json += ",\"gpu_ms\":" + std::to_string(gpuMs);
    json += ",\"adapter\":" + Quoted(pass.AdapterName());
    json += ",\"nvidia\":";
    json += pass.IsNvidia() ? "true" : "false";
    json += ",\"backend\":\"fixture\"}";
    PrintLine(json);
    return matches ? 0 : 5;
}

std::string StepsJson(const std::vector<dlss5::NgxStep>& steps) {
    std::string json = "[";
    bool first = true;
    for (const auto& step : steps) {
        if (!first) json += ",";
        first = false;
        json += "{\"step\":" + Quoted(step.step) + ",\"result\":" + std::to_string(step.result) +
                ",\"detail\":" + Quoted(step.detail) + "}";
    }
    return json + "]";
}

// One real feature-18 frame, with the call sequence and what the core said. In
// contract mode the model is the stub: the calls and parameters are real
// requests; the kernel is not NVIDIA's and the output is not claimed to be an
// image. The JSON says which of those happened.
int NgxEvaluate(const ServeOptions& options, const std::string& inputPath,
                const std::string& outputPath, uint32_t width, uint32_t height) {
    std::vector<uint8_t> input;
    if (!inputPath.empty() && !LoadFile(inputPath, input)) {
        PrintLine("{\"ok\":false,\"error\":\"input not readable\"}");
        return 2;
    }
    if (input.size() != static_cast<size_t>(width) * height * 4) {
        PrintLine("{\"ok\":false,\"error\":\"input is not width*height*4 BGRA bytes\"}");
        return 2;
    }

    dlss5::NgxOptions ngxOptions;
    ngxOptions.runtimePath = options.runtime;
    ngxOptions.coreOverride = options.core;
    ngxOptions.contractTest = options.contractTest;
    ngxOptions.projectId = options.projectId;
    ngxOptions.intensityPercent = static_cast<int>(options.strength);
    ngxOptions.style = options.style;
    ngxOptions.preset = options.preset;
    ngxOptions.logPath = options.ngxLog;
    ngxOptions.route = options.route;
    ngxOptions.appId = options.appId;

    dlss5::NgxBackend ngx;
    std::string error;
    if (!ngx.Open(ngxOptions, error)) {
        std::string json = "{\"ok\":false,\"backend\":\"ngx\",\"feature\":18";
        json += ",\"contract\":";
        json += (options.contractTest || ngx.ContractModel()) ? "true" : "false";
        json += ",\"error\":" + Quoted(error);
        json += ",\"steps\":" + StepsJson(ngx.Steps());
        json += "}";
        PrintLine(json);
        return 2;
    }

    dlss5::PixelBuffer output;
    double gpuMs = 0.0;
    const bool contract = options.contractTest || ngx.ContractModel();
    if (!ngx.Process(input.data(), width, height, output, gpuMs, error)) {
        ngx.Close();
        std::string json = "{\"ok\":false,\"backend\":\"ngx\",\"feature\":18";
        json += ",\"contract\":";
        json += contract ? "true" : "false";
        json += ",\"error\":" + Quoted(error);
        json += ",\"steps\":" + StepsJson(ngx.Steps());
        json += "}";
        PrintLine(json);
        return 4;
    }
    if (!outputPath.empty() && !SaveFile(outputPath, output.bytes)) {
        PrintLine("{\"ok\":false,\"error\":\"output not writable\"}");
        return 2;
    }
    ngx.Close();

    std::string json = "{\"ok\":true,\"backend\":\"ngx\",\"feature\":18";
    json += ",\"contract\":";
    json += contract ? "true" : "false";
    json += ",\"kernel\":";
    json += contract ? "\"stub\"" : "\"user-runtime\"";
    json += ",\"w\":" + std::to_string(output.width);
    json += ",\"h\":" + std::to_string(output.height);
    json += ",\"bytes\":" + std::to_string(output.bytes.size());
    json += ",\"gpu_ms\":" + std::to_string(gpuMs);
    json += ",\"output_written\":";
    json += ngx.LastOutputChanged() ? "true" : "false";
    json += ",\"adapter\":" + Quoted(ngx.AdapterName());
    json += ",\"nvidia\":";
    json += ngx.IsNvidia() ? "true" : "false";
    json += ",\"capability\":{\"queried\":";
    json += ngx.QueriedCapability() ? "true" : "false";
    json += ",\"available\":";
    json += ngx.NeuralAvailable() ? "true" : "false";
    json += ",\"needsUpdatedDriver\":";
    json += ngx.NeedsUpdatedDriver() ? "true" : "false";
    json += ",\"minDriverMajor\":" + std::to_string(ngx.MinimumDriverMajor());
    json += ",\"minDriverMinor\":" + std::to_string(ngx.MinimumDriverMinor());
    json += ",\"featureInitResult\":" + std::to_string(ngx.FeatureInitResult());
    json += "},\"steps\":" + StepsJson(ngx.Steps());
    json += "}";
    PrintLine(json);
    return 0;
}

int NgxCoreSession(const ServeOptions& options) {
    dlss5::NgxOptions ngxOptions;
    ngxOptions.coreOverride = options.core;
    ngxOptions.contractTest = options.contractTest;
    ngxOptions.coreOnly = true;
    ngxOptions.projectId = options.projectId;
    ngxOptions.logPath = options.ngxLog;
    ngxOptions.route = options.route;
    ngxOptions.appId = options.appId;

    dlss5::NgxBackend ngx;
    std::string error;
    const bool ok = ngx.Open(ngxOptions, error);
    ngx.Close();

    std::string json = "{\"ok\":";
    json += ok ? "true" : "false";
    json += ",\"backend\":\"ngx-core\",\"feature\":18";
    json += ",\"contract\":";
    json += options.contractTest ? "true" : "false";
    json += ",\"error\":" + Quoted(error);
    json += ",\"adapter\":" + Quoted(ngx.AdapterName());
    json += ",\"nvidia\":";
    json += ngx.IsNvidia() ? "true" : "false";
    json += ",\"capability\":{\"queried\":";
    json += ngx.QueriedCapability() ? "true" : "false";
    json += ",\"available\":";
    json += ngx.NeuralAvailable() ? "true" : "false";
    json += ",\"needsUpdatedDriver\":";
    json += ngx.NeedsUpdatedDriver() ? "true" : "false";
    json += ",\"minDriverMajor\":" + std::to_string(ngx.MinimumDriverMajor());
    json += ",\"minDriverMinor\":" + std::to_string(ngx.MinimumDriverMinor());
    json += ",\"featureInitResult\":" + std::to_string(ngx.FeatureInitResult());
    json += "},\"steps\":" + StepsJson(ngx.Steps());
    json += "}";
    PrintLine(json);
    return ok ? 0 : 3;
}

void Usage() {
    std::fprintf(stderr,
                 "dlss5-bridge %s\n"
                 "  probe  --runtime <dir|dll> [--contract-test --core <dll>]\n"
                 "  render --in <bgra> --w <n> --h <n> --out <bgra> [--strength 0-100]\n"
                 "  ngx-eval --runtime <dir> --w <n> --h <n> [--in <bgra>] [--out <bgra>]\n"
                 "           [--intensity 0-100] [--style n] [--preset n] [--project-id <guid>]\n"
                 "           [--ngx-log <file>] [--route auto|core|model] [--contract-test --core <dll>]\n"
                 "  ngx-core-session [--project-id <guid>] [--ngx-log <file>]\n"
                 "           [--contract-test --core <dll>]\n"
                 "  serve  [--backend fixture|ngx] [--runtime <dir>] [--strength 0-100]\n"
                 "         [--ngx-log <file>]\n"
                 "  selftest\n",
                 kVersion);
}

}  // namespace

int wmain(int argc, wchar_t** argv) {
    _setmode(_fileno(stdin), _O_BINARY);
    _setmode(_fileno(stdout), _O_BINARY);

    std::vector<std::string> args;
    for (int i = 0; i < argc; ++i) {
        const int needed = WideCharToMultiByte(CP_UTF8, 0, argv[i], -1, nullptr, 0, nullptr, nullptr);
        std::string text(static_cast<size_t>(needed > 0 ? needed : 0), '\0');
        if (needed > 0) {
            WideCharToMultiByte(CP_UTF8, 0, argv[i], -1, text.data(), needed, nullptr, nullptr);
            text.pop_back();
        }
        args.push_back(std::move(text));
    }

    if (args.size() < 2) {
        Usage();
        return 1;
    }

    auto flag = [&](const char* name, std::string& value) {
        for (size_t i = 2; i + 1 < args.size(); ++i) {
            if (args[i] == name) {
                value = args[i + 1];
                return true;
            }
        }
        return false;
    };
    auto present = [&](const char* name) {
        for (size_t i = 2; i < args.size(); ++i) {
            if (args[i] == name) return true;
        }
        return false;
    };
    auto number = [&](const char* name, long long fallback) {
        std::string value;
        if (!flag(name, value)) return fallback;
        return static_cast<long long>(std::strtoll(value.c_str(), nullptr, 10));
    };

    ServeOptions options;
    flag("--runtime", options.runtime);
    flag("--core", options.core);
    flag("--project-id", options.projectId);
    flag("--backend", options.backend);
    flag("--ngx-log", options.ngxLog);
    flag("--route", options.route);
    options.appId = static_cast<unsigned long long>(number("--app-id", static_cast<long long>(options.appId)));
    options.contractTest = present("--contract-test");
    options.strength = static_cast<uint32_t>(std::clamp<long long>(number("--intensity", number("--strength", 100)), 0, 100));
    options.style = static_cast<int>(number("--style", 1));
    options.preset = static_cast<int>(number("--preset", 3));

    if (present("--core") && !options.contractTest) {
        PrintLine("{\"ok\":false,\"error\":\"--core is accepted only with --contract-test\"}");
        return 2;
    }

    const std::string command = args[1];

    if (command == "serve") {
        return Serve(options);
    }

    if (command == "probe") {
        if (options.runtime.empty()) {
            PrintLine("{\"ok\":false,\"error\":\"--runtime is required\"}");
            return 2;
        }
        const dlss5::RuntimeScan scan = dlss5::ScanRuntime(options.runtime);
        const dlss5::NgxProbe ngx =
            dlss5::ProbeNgx(options.runtime, options.core, options.contractTest);
        dlss5::FixturePass pass;
        std::string passError;
        const bool passOpen = pass.Open(passError);
        PrintLine(ProbeJson(scan, ngx, pass, passOpen, passError));
        return 0;
    }

    if (command == "selftest") {
        return SelfTest();
    }

    if (command == "ngx-core-session") {
        return NgxCoreSession(options);
    }

    if (command == "ngx-eval") {
        std::string input, output;
        flag("--in", input);
        flag("--out", output);
        const long long width = number("--w", 0);
        const long long height = number("--h", 0);
        if (width <= 0 || height <= 0) {
            Usage();
            return 2;
        }
        return NgxEvaluate(options, input, output, static_cast<uint32_t>(width),
                           static_cast<uint32_t>(height));
    }

    if (command == "render") {
        std::string input, output;
        if (!flag("--in", input) || !flag("--out", output)) {
            Usage();
            return 2;
        }
        const long long width = number("--w", 0);
        const long long height = number("--h", 0);
        if (width <= 0 || height <= 0) {
            Usage();
            return 2;
        }
        return RenderOne(input, output, static_cast<uint32_t>(width), static_cast<uint32_t>(height),
                         static_cast<uint32_t>(std::clamp<long long>(number("--strength", 100), 0, 100)));
    }

    Usage();
    return 1;
}
