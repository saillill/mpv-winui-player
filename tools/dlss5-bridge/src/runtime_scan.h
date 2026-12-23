// Runtime scanning: what a user-supplied NGX/DLSS-NR payload actually is.
//
// Nothing here redistributes or wraps a proprietary binary. The scan answers
// three questions about files the user already has on disk:
//   1. is it there, and what is its SHA-256
//   2. is it loadable, and does it export the NGX entry points a caller needs
//   3. is it Authenticode-signed (official) or unsigned/patched (community)
//
// Point 3 is the one that keeps "official" and "community" apart instead of
// letting a status line blur them together.

#pragma once

#include <cstdint>
#include <string>
#include <vector>

namespace dlss5 {

struct ScannedFile {
    std::string name;
    unsigned long long bytes = 0;
    std::string sha256;
    bool present = false;
};

struct ExportProbe {
    // NGX entry points a D3D12 caller has to resolve before it can create a
    // feature. Missing ones are reported by name rather than folded into a
    // single boolean: "which symbol" is what tells a shim from a runtime.
    std::vector<std::pair<std::string, bool>> exports;
    bool loadable = false;
    std::string loadError;
};

struct SignatureState {
    // "signed"     - Authenticode verified against a trusted root
    // "unsigned"   - no signature at all
    // "untrusted"  - a signature exists but does not verify (patched binary)
    std::string state = "unsigned";
    std::string subject;
    long status = 0;
};

struct RuntimeScan {
    std::string requested;
    std::string resolved;
    bool directory = false;
    std::vector<ScannedFile> files;
    ExportProbe probe;
    SignatureState signature;
    bool found = false;
};

// Scans one path (a directory or a single DLL). A directory is searched for the
// known runtime file names; a file is scanned as-is.
RuntimeScan ScanRuntime(const std::string& path);

// SHA-256 of a file, lowercase hex. Empty on failure.
std::string Sha256OfFile(const std::string& path);

}  // namespace dlss5
