//
// UiTypes.h
// Shared lightweight UI data structures and UI locale-tag helpers used by
// KeyKeyCore, KeyKeyTSF, and the standalone Medium-IL KeyKeyUIHost broker.
// KeyKeyWin created by Keith Li. MIT License.
//

#pragma once

#include <string>
#include <vector>

namespace KeyKeyWin {

struct KeyKeyInputMethodInfo {
    std::string identifier;
    std::wstring localizedName;
    bool suppressed = false;
};

struct KeyKeySymbolCategory {
    std::wstring name;
    std::vector<std::wstring> items;
    std::vector<std::wstring> itemLabels;
    bool isButtonList = false;
};

// Mode-switch status toast placement (`NotifyWindowPosition` in the loader plist). Values are
// part of the UIHost ShowNotify wire format: append new ones, never renumber.
enum class ToastPlacement : unsigned char {
    TopRight = 0,    // Top-right of the monitor work area (classic default)
    BottomRight = 1, // Bottom-right of the work area, just above the taskbar
    NearCaret = 2    // Next to the text cursor
};

inline ToastPlacement ToastPlacementFromSetting(const std::string& value) {
    if (value == "BottomRight") return ToastPlacement::BottomRight;
    if (value == "NearCaret") return ToastPlacement::NearCaret;
    return ToastPlacement::TopRight;
}

inline std::string TrimAsciiUiTagInline(const std::string& raw) {
    size_t start = 0;
    while (start < raw.size() &&
           (raw[start] == ' ' || raw[start] == '\t' || raw[start] == '\r' || raw[start] == '\n')) {
        ++start;
    }
    size_t end = raw.size();
    while (end > start &&
           (raw[end - 1] == ' ' || raw[end - 1] == '\t' || raw[end - 1] == '\r' || raw[end - 1] == '\n')) {
        --end;
    }
    return raw.substr(start, end - start);
}

inline bool AsciiEqualsIgnoreCaseUiTagInline(const std::string& a, const char* b) {
    size_t i = 0;
    for (; i < a.size() && b[i] != '\0'; ++i) {
        char ca = (a[i] >= 'A' && a[i] <= 'Z') ? static_cast<char>(a[i] - 'A' + 'a') : a[i];
        char cb = (b[i] >= 'A' && b[i] <= 'Z') ? static_cast<char>(b[i] - 'A' + 'a') : b[i];
        if (ca != cb) {
            return false;
        }
    }
    return i == a.size() && b[i] == '\0';
}

inline bool AsciiStartsWithIgnoreCaseUiTagInline(const std::string& a, const char* prefix) {
    size_t i = 0;
    for (; prefix[i] != '\0'; ++i) {
        if (i >= a.size()) {
            return false;
        }
        char ca = (a[i] >= 'A' && a[i] <= 'Z') ? static_cast<char>(a[i] - 'A' + 'a') : a[i];
        char cb = (prefix[i] >= 'A' && prefix[i] <= 'Z') ? static_cast<char>(prefix[i] - 'A' + 'a') : prefix[i];
        if (ca != cb) {
            return false;
        }
    }
    return true;
}

inline bool IsEnglishUiLocaleTagInline(const std::string& tag) {
    std::string t = TrimAsciiUiTagInline(tag);
    return AsciiEqualsIgnoreCaseUiTagInline(t, "en") ||
           AsciiStartsWithIgnoreCaseUiTagInline(t, "en-") ||
           AsciiStartsWithIgnoreCaseUiTagInline(t, "en_");
}

inline bool IsSimplifiedChineseUiLocaleTagInline(const std::string& tag) {
    std::string t = TrimAsciiUiTagInline(tag);
    return AsciiEqualsIgnoreCaseUiTagInline(t, "zh-CN") ||
           AsciiEqualsIgnoreCaseUiTagInline(t, "zh_CN") ||
           AsciiEqualsIgnoreCaseUiTagInline(t, "zh-SG") ||
           AsciiEqualsIgnoreCaseUiTagInline(t, "zh_SG") ||
           AsciiStartsWithIgnoreCaseUiTagInline(t, "zh-Hans") ||
           AsciiStartsWithIgnoreCaseUiTagInline(t, "zh_Hans");
}

} // namespace KeyKeyWin
