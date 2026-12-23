#include "runtime_scan.h"

#include <windows.h>
#include <bcrypt.h>
#include <softpub.h>
#include <wintrust.h>
#include <wincrypt.h>

#include <algorithm>
#include <cstdio>
#include <cwctype>

#pragma comment(lib, "bcrypt.lib")
#pragma comment(lib, "wintrust.lib")
#pragma comment(lib, "crypt32.lib")

namespace dlss5 {
namespace {

std::wstring Widen(const std::string& text) {
    if (text.empty()) return {};
    const int needed = MultiByteToWideChar(CP_UTF8, 0, text.c_str(), -1, nullptr, 0);
    std::wstring wide(static_cast<size_t>(needed > 0 ? needed : 0), L'\0');
    if (needed > 0) MultiByteToWideChar(CP_UTF8, 0, text.c_str(), -1, wide.data(), needed);
    if (!wide.empty() && wide.back() == L'\0') wide.pop_back();
    return wide;
}

std::string Narrow(const std::wstring& text) {
    if (text.empty()) return {};
    const int needed = WideCharToMultiByte(CP_UTF8, 0, text.c_str(), -1, nullptr, 0, nullptr, nullptr);
    std::string narrow(static_cast<size_t>(needed > 0 ? needed : 0), '\0');
    if (needed > 0) WideCharToMultiByte(CP_UTF8, 0, text.c_str(), -1, narrow.data(), needed, nullptr, nullptr);
    if (!narrow.empty() && narrow.back() == '\0') narrow.pop_back();
    return narrow;
}

std::wstring Lower(std::wstring text) {
    std::transform(text.begin(), text.end(), text.begin(),
                   [](wchar_t c) { return static_cast<wchar_t>(std::towlower(c)); });
    return text;
}

// The names a user-supplied payload arrives under. The first is the one the
// community packages use for the Neural Rendering model; the rest are the
// loaders/shim that sit in front of it.
const wchar_t* const kRuntimeNames[] = {
    L"nvngx_dlssnr.dll",
    L"nvngx.dll_dlssnr.dll",
    L"nvngx.dll",
    L"sl.dlss_nr.dll",
};

// NGX D3D12 entry points, resolved by name. A payload that exports none of the
// first four is not an NGX runtime at all.
const char* const kRequiredExports[] = {
    "NVSDK_NGX_D3D12_Init",
    "NVSDK_NGX_D3D12_CreateFeature",
    "NVSDK_NGX_D3D12_EvaluateFeature",
    "NVSDK_NGX_D3D12_ReleaseFeature",
};

const char* const kOptionalExports[] = {
    "NVSDK_NGX_D3D12_Init_Ext",
    "NVSDK_NGX_D3D12_GetCapabilityParameters",
    "NVSDK_NGX_D3D12_AllocateParameters",
    "NVSDK_NGX_D3D12_PopulateParameters_Impl",
    "NVSDK_NGX_D3D11_CreateFeature",
};

const char* const kUtf8Bom = "\xEF\xBB\xBF";

void AppendUtf8(std::string& out, const std::wstring& text) {
    const std::string narrow = Narrow(text);
    out += narrow;
}

std::string EscapeJson(const std::string& text) {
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
                    char buf[8];
                    std::snprintf(buf, sizeof(buf), "\\u%04x", c);
                    out += buf;
                } else {
                    out += static_cast<char>(c);
                }
        }
    }
    return out;
}

bool FileExists(const std::wstring& path) {
    const DWORD attributes = GetFileAttributesW(path.c_str());
    return attributes != INVALID_FILE_ATTRIBUTES && (attributes & FILE_ATTRIBUTE_DIRECTORY) == 0;
}

bool DirectoryExists(const std::wstring& path) {
    const DWORD attributes = GetFileAttributesW(path.c_str());
    return attributes != INVALID_FILE_ATTRIBUTES && (attributes & FILE_ATTRIBUTE_DIRECTORY) != 0;
}

unsigned long long FileBytes(const std::wstring& path) {
    WIN32_FILE_ATTRIBUTE_DATA data{};
    if (!GetFileAttributesExW(path.c_str(), GetFileExInfoStandard, &data)) return 0;
    ULARGE_INTEGER size{};
    size.LowPart = data.nFileSizeLow;
    size.HighPart = data.nFileSizeHigh;
    return size.QuadPart;
}

SignatureState VerifySignature(const std::wstring& path) {
    SignatureState result;
    WINTRUST_FILE_INFO fileInfo{};
    fileInfo.cbStruct = sizeof(fileInfo);
    fileInfo.pcwszFilePath = path.c_str();

    WINTRUST_DATA data{};
    data.cbStruct = sizeof(data);
    data.dwUIChoice = WTD_UI_NONE;
    data.fdwRevocationChecks = WTD_REVOKE_NONE;
    data.dwUnionChoice = WTD_CHOICE_FILE;
    data.pFile = &fileInfo;
    data.dwStateAction = WTD_STATEACTION_VERIFY;
    data.dwProvFlags = WTD_CACHE_ONLY_URL_RETRIEVAL;

    GUID action = WINTRUST_ACTION_GENERIC_VERIFY_V2;
    result.status = WinVerifyTrust(nullptr, &action, &data);
    data.dwStateAction = WTD_STATEACTION_CLOSE;
    WinVerifyTrust(nullptr, &action, &data);

    if (result.status == ERROR_SUCCESS) {
        result.state = "signed";
    } else if (result.status == TRUST_E_NOSIGNATURE || result.status == TRUST_E_SUBJECT_FORM_UNKNOWN) {
        result.state = "unsigned";
    } else {
        result.state = "untrusted";
    }
    return result;
}

void ReadSignatureSubject(const std::wstring& path, SignatureState& state) {
    // The signer's name is useful evidence for "official vs community", but a
    // failure to read it must not turn a verified signature into an unsigned
    // one -- the state above is already decided.
    HCERTSTORE store = nullptr;
    HCRYPTMSG message = nullptr;
    DWORD encoding = 0, contentType = 0, formatType = 0;
    if (!CryptQueryObject(CERT_QUERY_OBJECT_FILE, path.c_str(),
                          CERT_QUERY_CONTENT_FLAG_PKCS7_SIGNED_EMBED,
                          CERT_QUERY_FORMAT_FLAG_BINARY, 0, &encoding, &contentType,
                          &formatType, &store, &message, nullptr)) {
        return;
    }

    DWORD infoBytes = 0;
    if (CryptMsgGetParam(message, CMSG_SIGNER_INFO_PARAM, 0, nullptr, &infoBytes) && infoBytes > 0) {
        std::vector<BYTE> buffer(infoBytes);
        if (CryptMsgGetParam(message, CMSG_SIGNER_INFO_PARAM, 0, buffer.data(), &infoBytes)) {
            auto* info = reinterpret_cast<CMSG_SIGNER_INFO*>(buffer.data());
            CERT_INFO certInfo{};
            certInfo.Issuer = info->Issuer;
            certInfo.SerialNumber = info->SerialNumber;
            PCCERT_CONTEXT cert = CertFindCertificateInStore(
                store, encoding, 0, CERT_FIND_SUBJECT_CERT, &certInfo, nullptr);
            if (cert) {
                wchar_t name[512]{};
                if (CertGetNameStringW(cert, CERT_NAME_SIMPLE_DISPLAY_TYPE, 0, nullptr, name, 512) > 0) {
                    state.subject = Narrow(name);
                }
                CertFreeCertificateContext(cert);
            }
        }
    }

    if (message) CryptMsgClose(message);
    if (store) CertCloseStore(store, 0);
}

ExportProbe ProbeExports(const std::wstring& path) {
    ExportProbe probe;
    // LOAD_LIBRARY_AS_DATAFILE would not resolve exports; a real load is what a
    // caller does, so that is what is tested. The DLL is loaded from its own
    // directory: LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR puts that directory first and
    // LOAD_LIBRARY_SEARCH_DEFAULT_DIRS keeps the standard search behind it.
    //
    // The pair has to be exactly this one. LOAD_WITH_ALTERED_SEARCH_PATH cannot
    // be combined with the LOAD_LIBRARY_SEARCH_* flags at all, and the first
    // version of this call combined them: LoadLibraryEx failed with
    // ERROR_INVALID_PARAMETER (87) for every file, which made every real runtime
    // read as "present but Windows refused to load it". The same pair is what
    // the session's own loader uses, so a probe cannot disagree with it.
    HMODULE module = LoadLibraryExW(path.c_str(), nullptr,
                                    LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR |
                                        LOAD_LIBRARY_SEARCH_DEFAULT_DIRS);
    if (!module) {
        probe.loadable = false;
        probe.loadError = "LoadLibraryEx failed, GetLastError=" + std::to_string(GetLastError());
        for (const char* name : kRequiredExports) probe.exports.emplace_back(name, false);
        for (const char* name : kOptionalExports) probe.exports.emplace_back(name, false);
        return probe;
    }

    probe.loadable = true;
    for (const char* name : kRequiredExports) {
        probe.exports.emplace_back(name, GetProcAddress(module, name) != nullptr);
    }
    for (const char* name : kOptionalExports) {
        probe.exports.emplace_back(name, GetProcAddress(module, name) != nullptr);
    }
    FreeLibrary(module);
    return probe;
}

}  // namespace

std::string Sha256OfFile(const std::string& path) {
    const std::wstring wide = Widen(path);
    HANDLE file = CreateFileW(wide.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE,
                              nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (file == INVALID_HANDLE_VALUE) return {};

    BCRYPT_ALG_HANDLE algorithm = nullptr;
    BCRYPT_HASH_HANDLE hash = nullptr;
    std::string hex;
    DWORD objectSize = 0, hashSize = 0, produced = 0;
    std::vector<BYTE> object, digest;

    if (BCryptOpenAlgorithmProvider(&algorithm, BCRYPT_SHA256_ALGORITHM, nullptr, 0) == 0
        && BCryptGetProperty(algorithm, BCRYPT_OBJECT_LENGTH, reinterpret_cast<PUCHAR>(&objectSize),
                             sizeof(objectSize), &produced, 0) == 0
        && BCryptGetProperty(algorithm, BCRYPT_HASH_LENGTH, reinterpret_cast<PUCHAR>(&hashSize),
                             sizeof(hashSize), &produced, 0) == 0) {
        object.resize(objectSize);
        digest.resize(hashSize);
        if (BCryptCreateHash(algorithm, &hash, object.data(), objectSize, nullptr, 0, 0) == 0) {
            std::vector<BYTE> chunk(1 << 20);
            DWORD read = 0;
            bool ok = true;
            while (ReadFile(file, chunk.data(), static_cast<DWORD>(chunk.size()), &read, nullptr) && read > 0) {
                if (BCryptHashData(hash, chunk.data(), read, 0) != 0) { ok = false; break; }
            }
            if (ok && BCryptFinishHash(hash, digest.data(), hashSize, 0) == 0) {
                static const char* kHex = "0123456789abcdef";
                hex.reserve(hashSize * 2);
                for (BYTE b : digest) {
                    hex += kHex[b >> 4];
                    hex += kHex[b & 0xF];
                }
            }
        }
    }

    if (hash) BCryptDestroyHash(hash);
    if (algorithm) BCryptCloseAlgorithmProvider(algorithm, 0);
    CloseHandle(file);
    return hex;
}

RuntimeScan ScanRuntime(const std::string& path) {
    RuntimeScan scan;
    scan.requested = path;
    if (path.empty()) return scan;

    const std::wstring wide = Widen(path);
    if (DirectoryExists(wide)) {
        scan.directory = true;
        scan.resolved = path;
        for (const wchar_t* name : kRuntimeNames) {
            const std::wstring candidate = wide + L"\\" + name;
            ScannedFile file;
            file.name = Narrow(name);
            file.present = FileExists(candidate);
            if (file.present) {
                file.bytes = FileBytes(candidate);
                file.sha256 = Sha256OfFile(Narrow(candidate));
                if (!scan.found) {
                    // The first present name wins: it is the model, then the
                    // shim. Scanning all of them keeps the manifest complete.
                    scan.probe = ProbeExports(candidate);
                    scan.signature = VerifySignature(candidate);
                    if (scan.probe.loadable) ReadSignatureSubject(candidate, scan.signature);
                    scan.found = true;
                }
            }
            scan.files.push_back(std::move(file));
        }
        return scan;
    }

    if (!FileExists(wide)) {
        return scan;
    }

    scan.resolved = path;
    ScannedFile file;
    const size_t slash = path.find_last_of("\\/");
    file.name = slash == std::string::npos ? path : path.substr(slash + 1);
    file.present = true;
    file.bytes = FileBytes(wide);
    file.sha256 = Sha256OfFile(path);
    scan.files.push_back(file);
    scan.probe = ProbeExports(wide);
    scan.signature = VerifySignature(wide);
    if (scan.probe.loadable) ReadSignatureSubject(wide, scan.signature);
    scan.found = true;
    return scan;
}

}  // namespace dlss5
