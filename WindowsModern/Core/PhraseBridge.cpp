//
// PhraseBridge.cpp
// C-ABI user phrase database bridge backed by the pure-Rust `user_db` module
// and Windows 11 inbox `winsqlite3.dll` (WAL + cross-process epoch coherency).
//

#include "PhraseBridge.h"
#include "KeyKeyEngine.h"
#include "KeyKeyRustFfi.h"

#include <climits>
#include <cstdint>
#include <cstring>
#include <cwchar>
#include <objbase.h>
#include <string>

using namespace KeyKeyWin;

namespace {

void CopyWideString(const std::wstring& src, wchar_t* dst, int cap) {
    if (!dst || cap <= 0) {
        return;
    }
    const size_t maxChars = static_cast<size_t>(cap - 1);
    size_t n = (src.size() < maxChars) ? src.size() : maxChars;
    // Never split a UTF-16 surrogate pair (e.g. HKSCS Plane-2 glyphs like 𨋢) on buffer truncation.
    if (n > 0 && n < src.size() && src[n - 1] >= 0xD800 && src[n - 1] <= 0xDBFF) {
        --n;
    }
    if (n > 0) {
        std::wmemcpy(dst, src.data(), n);
    }
    dst[n] = L'\0';
}

} // namespace

int __stdcall KeyKeyPhrase_GetCount(const wchar_t* userDbPath) {
    if (!userDbPath || !*userDbPath) {
        return -1;
    }
    std::string dbUtf8 = KeyKeyEngineRuntime::WideToUtf8(userDbPath);
    return kk_phrase_get_count(reinterpret_cast<const uint8_t*>(dbUtf8.data()), dbUtf8.size());
}

int __stdcall KeyKeyPhrase_GetRow(const wchar_t* userDbPath,
                                  int rowIndex,
                                  wchar_t* phraseOut,
                                  int phraseCap,
                                  wchar_t* readingOut,
                                  int readingCap) {
    if (!userDbPath || !*userDbPath || rowIndex < 0) {
        return 0;
    }
    std::string dbUtf8 = KeyKeyEngineRuntime::WideToUtf8(userDbPath);
    KkBytes raw = kk_phrase_get_row(reinterpret_cast<const uint8_t*>(dbUtf8.data()),
                                    dbUtf8.size(),
                                    rowIndex);
    if (!raw.ptr || raw.len < 8) {
        kk_bytes_free(raw);
        return 0;
    }

    size_t pos = 0;
    uint32_t pLen = 0;
    std::memcpy(&pLen, raw.ptr + pos, 4);
    pos += 4;
    if (pLen > raw.len - pos || 4 > raw.len - pos - pLen) {
        kk_bytes_free(raw);
        return 0;
    }
    std::string phraseUtf8(reinterpret_cast<const char*>(raw.ptr + pos), pLen);
    pos += pLen;

    uint32_t rLen = 0;
    std::memcpy(&rLen, raw.ptr + pos, 4);
    pos += 4;
    if (rLen > raw.len - pos) {
        kk_bytes_free(raw);
        return 0;
    }
    std::string readingUtf8(reinterpret_cast<const char*>(raw.ptr + pos), rLen);
    kk_bytes_free(raw);

    CopyWideString(KeyKeyEngineRuntime::Utf8ToWide(phraseUtf8), phraseOut, phraseCap);
    CopyWideString(KeyKeyEngineRuntime::Utf8ToWide(readingUtf8), readingOut, readingCap);
    return 1;
}

int __stdcall KeyKeyPhrase_GetAll(const wchar_t* userDbPath,
                                  unsigned char** packedUtf8Out,
                                  int* packedByteLenOut) {
    if (packedUtf8Out) {
        *packedUtf8Out = nullptr;
    }
    if (packedByteLenOut) {
        *packedByteLenOut = 0;
    }
    if (!userDbPath || !*userDbPath || !packedUtf8Out || !packedByteLenOut) {
        return -1;
    }
    std::string dbUtf8 = KeyKeyEngineRuntime::WideToUtf8(userDbPath);
    KkBytes raw = kk_phrase_get_all(reinterpret_cast<const uint8_t*>(dbUtf8.data()), dbUtf8.size());
    if (!raw.ptr || raw.len < 4) {
        kk_bytes_free(raw);
        return -1;
    }
    uint32_t count = 0;
    std::memcpy(&count, raw.ptr, 4);
    if (count > static_cast<uint32_t>(INT_MAX)) {
        kk_bytes_free(raw);
        return -1;
    }
    if (count == 0) {
        kk_bytes_free(raw);
        return 0;
    }
    const size_t payloadLen = raw.len - 4;
    if (payloadLen == 0 || payloadLen > static_cast<size_t>(INT_MAX)) {
        kk_bytes_free(raw);
        return -1;
    }
    void* buf = CoTaskMemAlloc(payloadLen);
    if (!buf) {
        kk_bytes_free(raw);
        return -1;
    }
    std::memcpy(buf, raw.ptr + 4, payloadLen);
    kk_bytes_free(raw);
    *packedUtf8Out = static_cast<unsigned char*>(buf);
    *packedByteLenOut = static_cast<int>(payloadLen);
    return static_cast<int>(count);
}

void __stdcall KeyKeyPhrase_FreeBuffer(void* buffer) {
    if (buffer) {
        CoTaskMemFree(buffer);
    }
}

int __stdcall KeyKeyPhrase_GetReadingsForChar(const wchar_t* systemDbPath,
                                              const wchar_t* singleChar,
                                              wchar_t* readingsOut,
                                              int readingsCap) {
    const bool isPureInMemoryConvert =
        (singleChar && std::wcsncmp(singleChar, L"@CANTO_CONVERT:", 15) == 0);
    if ((!isPureInMemoryConvert && (!systemDbPath || !*systemDbPath)) || !singleChar || !*singleChar) {
        return 0;
    }
    std::string dbUtf8 = (systemDbPath && *systemDbPath)
        ? KeyKeyEngineRuntime::WideToUtf8(systemDbPath)
        : std::string();
    std::string chUtf8 = KeyKeyEngineRuntime::WideToUtf8(singleChar);
    KkBytes raw = kk_phrase_get_readings_for_char(
        reinterpret_cast<const uint8_t*>(dbUtf8.data()), dbUtf8.size(),
        reinterpret_cast<const uint8_t*>(chUtf8.data()), chUtf8.size());
    std::string joined;
    if (raw.ptr && raw.len > 0) {
        joined.assign(reinterpret_cast<const char*>(raw.ptr), raw.len);
    }
    kk_bytes_free(raw);
    CopyWideString(KeyKeyEngineRuntime::Utf8ToWide(joined), readingsOut, readingsCap);
    return joined.empty() ? 0 : 1;
}

int __stdcall KeyKeyPhrase_AddOrUpdate(const wchar_t* userDbPath,
                                       const wchar_t* phrase,
                                       const wchar_t* bpmfReading) {
    if (!userDbPath || !*userDbPath || !phrase || !*phrase || !bpmfReading || !*bpmfReading) {
        return 0;
    }
    std::string dbUtf8 = KeyKeyEngineRuntime::WideToUtf8(userDbPath);
    std::string phraseUtf8 = KeyKeyEngineRuntime::WideToUtf8(phrase);
    std::string readingUtf8 = KeyKeyEngineRuntime::WideToUtf8(bpmfReading);
    return kk_phrase_add_or_update(
        reinterpret_cast<const uint8_t*>(dbUtf8.data()), dbUtf8.size(),
        reinterpret_cast<const uint8_t*>(phraseUtf8.data()), phraseUtf8.size(),
        reinterpret_cast<const uint8_t*>(readingUtf8.data()), readingUtf8.size());
}

int __stdcall KeyKeyPhrase_DeleteRow(const wchar_t* userDbPath, int rowIndex) {
    if (!userDbPath || !*userDbPath || rowIndex < 0) {
        return 0;
    }
    std::string dbUtf8 = KeyKeyEngineRuntime::WideToUtf8(userDbPath);
    return kk_phrase_delete_row(reinterpret_cast<const uint8_t*>(dbUtf8.data()),
                                dbUtf8.size(),
                                rowIndex);
}

int __stdcall KeyKeyPhrase_DeletePhrase(const wchar_t* userDbPath,
                                        const wchar_t* phrase,
                                        const wchar_t* bpmfReading) {
    if (!userDbPath || !*userDbPath || !phrase || !*phrase || !bpmfReading || !*bpmfReading) {
        return 0;
    }
    std::string dbUtf8 = KeyKeyEngineRuntime::WideToUtf8(userDbPath);
    std::string phraseUtf8 = KeyKeyEngineRuntime::WideToUtf8(phrase);
    std::string readingUtf8 = KeyKeyEngineRuntime::WideToUtf8(bpmfReading);
    return kk_phrase_delete_phrase(
        reinterpret_cast<const uint8_t*>(dbUtf8.data()), dbUtf8.size(),
        reinterpret_cast<const uint8_t*>(phraseUtf8.data()), phraseUtf8.size(),
        reinterpret_cast<const uint8_t*>(readingUtf8.data()), readingUtf8.size());
}

int __stdcall KeyKeyPhrase_ImportFile(const wchar_t* userDbPath, const wchar_t* filePath) {
    if (!userDbPath || !*userDbPath || !filePath || !*filePath) {
        return 0;
    }
    std::string dbUtf8 = KeyKeyEngineRuntime::WideToUtf8(userDbPath);
    std::string fileUtf8 = KeyKeyEngineRuntime::WideToUtf8(filePath);
    return kk_phrase_import_file(
        reinterpret_cast<const uint8_t*>(dbUtf8.data()), dbUtf8.size(),
        reinterpret_cast<const uint8_t*>(fileUtf8.data()), fileUtf8.size());
}

int __stdcall KeyKeyPhrase_ExportFile(const wchar_t* userDbPath, const wchar_t* filePath) {
    if (!userDbPath || !*userDbPath || !filePath || !*filePath) {
        return 0;
    }
    std::string dbUtf8 = KeyKeyEngineRuntime::WideToUtf8(userDbPath);
    std::string fileUtf8 = KeyKeyEngineRuntime::WideToUtf8(filePath);
    return kk_phrase_export_file(
        reinterpret_cast<const uint8_t*>(dbUtf8.data()), dbUtf8.size(),
        reinterpret_cast<const uint8_t*>(fileUtf8.data()), fileUtf8.size());
}

int __stdcall KeyKeyPhrase_GetExclusionCount(const wchar_t* userDbPath) {
    if (!userDbPath || !*userDbPath) {
        return -1;
    }
    std::string dbUtf8 = KeyKeyEngineRuntime::WideToUtf8(userDbPath);
    return kk_phrase_get_exclusion_count(
        reinterpret_cast<const uint8_t*>(dbUtf8.data()), dbUtf8.size());
}

int __stdcall KeyKeyPhrase_GetExclusionRow(const wchar_t* userDbPath,
                                           int rowIndex,
                                           wchar_t* phraseOut,
                                           int phraseCap,
                                           wchar_t* readingOut,
                                           int readingCap) {
    if (!userDbPath || !*userDbPath || rowIndex < 0) {
        return 0;
    }
    std::string dbUtf8 = KeyKeyEngineRuntime::WideToUtf8(userDbPath);
    KkBytes raw = kk_phrase_get_exclusion_row(
        reinterpret_cast<const uint8_t*>(dbUtf8.data()), dbUtf8.size(), rowIndex);
    if (!raw.ptr || raw.len < 8) {
        kk_bytes_free(raw);
        return 0;
    }

    size_t pos = 0;
    uint32_t pLen = 0;
    std::memcpy(&pLen, raw.ptr + pos, 4);
    pos += 4;
    if (pLen > raw.len - pos || 4 > raw.len - pos - pLen) {
        kk_bytes_free(raw);
        return 0;
    }
    std::string phraseUtf8(reinterpret_cast<const char*>(raw.ptr + pos), pLen);
    pos += pLen;

    uint32_t rLen = 0;
    std::memcpy(&rLen, raw.ptr + pos, 4);
    pos += 4;
    if (rLen > raw.len - pos) {
        kk_bytes_free(raw);
        return 0;
    }
    std::string readingUtf8(reinterpret_cast<const char*>(raw.ptr + pos), rLen);
    kk_bytes_free(raw);

    CopyWideString(KeyKeyEngineRuntime::Utf8ToWide(phraseUtf8), phraseOut, phraseCap);
    CopyWideString(KeyKeyEngineRuntime::Utf8ToWide(readingUtf8), readingOut, readingCap);
    return 1;
}

int __stdcall KeyKeyPhrase_AddExclusion(const wchar_t* userDbPath,
                                        const wchar_t* phrase,
                                        const wchar_t* bpmfReading) {
    if (!userDbPath || !*userDbPath || !phrase || !*phrase || !bpmfReading || !*bpmfReading) {
        return 0;
    }
    std::string dbUtf8 = KeyKeyEngineRuntime::WideToUtf8(userDbPath);
    std::string phraseUtf8 = KeyKeyEngineRuntime::WideToUtf8(phrase);
    std::string readingUtf8 = KeyKeyEngineRuntime::WideToUtf8(bpmfReading);
    return kk_phrase_add_exclusion(
        reinterpret_cast<const uint8_t*>(dbUtf8.data()), dbUtf8.size(),
        reinterpret_cast<const uint8_t*>(phraseUtf8.data()), phraseUtf8.size(),
        reinterpret_cast<const uint8_t*>(readingUtf8.data()), readingUtf8.size());
}

int __stdcall KeyKeyPhrase_RemoveExclusion(const wchar_t* userDbPath,
                                           const wchar_t* phrase,
                                           const wchar_t* bpmfReading) {
    if (!userDbPath || !*userDbPath || !phrase || !*phrase || !bpmfReading || !*bpmfReading) {
        return 0;
    }
    std::string dbUtf8 = KeyKeyEngineRuntime::WideToUtf8(userDbPath);
    std::string phraseUtf8 = KeyKeyEngineRuntime::WideToUtf8(phrase);
    std::string readingUtf8 = KeyKeyEngineRuntime::WideToUtf8(bpmfReading);
    return kk_phrase_remove_exclusion(
        reinterpret_cast<const uint8_t*>(dbUtf8.data()), dbUtf8.size(),
        reinterpret_cast<const uint8_t*>(phraseUtf8.data()), phraseUtf8.size(),
        reinterpret_cast<const uint8_t*>(readingUtf8.data()), readingUtf8.size());
}
