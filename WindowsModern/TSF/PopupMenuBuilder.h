//
// PopupMenuBuilder.h
// Single Source of Truth for KeyKey context menu command IDs, localized strings,
// and Win32 HMENU construction shared by KeyKeyLangBarButton and KeyKeyUIHost.exe.
// KeyKeyWin created by Keith Li. MIT License.
//

#pragma once

#include "UiTypes.h"

#include <windows.h>
#include <string>
#include <vector>

namespace KeyKeyWin {

constexpr UINT kKeyKeyMenuIdToggleAlpha = 1001;
constexpr UINT kKeyKeyMenuIdToggleFullWidth = 1002;
constexpr UINT kKeyKeyMenuIdToggleSimplified = 1003;
constexpr UINT kKeyKeyMenuIdOpenSymbols = 1004;
constexpr UINT kKeyKeyMenuIdOpenPhraseEditor = 1005;
constexpr UINT kKeyKeyMenuIdOpenPreferences = 1006;
constexpr UINT kKeyKeyMenuIdOpenGeneric = 1007;
constexpr UINT kKeyKeyMenuIdToggleFloatingBar = 1008;
constexpr UINT kKeyKeyMenuIdToggleMiniMode = 1009;
constexpr UINT kKeyKeyMenuIdOpenPunctKeyboard = 1010;
constexpr UINT kKeyKeyMenuIdCheckUpdates = 1011;
constexpr UINT kKeyKeyMenuIdInputMethodBase = 2000;

struct KeyKeyPopupMenuEntrySpec {
    UINT id = 0;
    bool separator = false;
    bool checked = false;
    bool radioChecked = false;
    bool grayed = false;
    std::wstring text;
};

struct KeyKeyPopupMenuSnapshot {
    std::vector<KeyKeyInputMethodInfo> inputMethods;
    std::string primaryInputMethod;
    std::string uiLanguage = "zh_HK";
    std::string chineseConverterToggleKey;
    bool ignoreShiftToggle = true;
    bool capsLockAlphanumericMode = false;
    bool alphanumericMode = false;
    bool simplifiedChineseEnabled = false;
    bool fullWidthMode = false;
    bool symbolPickerAvailable = true;
    bool punctuationKeyboardAvailable = true;
    bool floatingBarEnabled = true;
    bool floatingBarMiniMode = false;
};

inline bool IsKeyKeyPreferencesLaunchMenuId(UINT wID) {
    return wID == kKeyKeyMenuIdOpenGeneric ||
           wID == kKeyKeyMenuIdOpenPhraseEditor ||
           wID == kKeyKeyMenuIdOpenPreferences ||
           wID == kKeyKeyMenuIdCheckUpdates;
}

inline const wchar_t* KeyKeyMenuTextTr(const std::string& uiLang,
                                       const wchar_t* hk,
                                       const wchar_t* cn,
                                       const wchar_t* en) {
    if (IsEnglishUiLocaleTagInline(uiLang)) {
        return en;
    }
    if (IsSimplifiedChineseUiLocaleTagInline(uiLang)) {
        return cn;
    }
    return hk;
}

inline wchar_t ResolveKeyKeyConverterKeyUpper(const std::string& raw) {
    for (char ch : raw) {
        if ((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9')) {
            return static_cast<wchar_t>((ch >= 'a' && ch <= 'z') ? (ch - 'a' + 'A') : ch);
        }
    }
    return 0;
}

inline std::vector<KeyKeyPopupMenuEntrySpec> BuildKeyKeyMenuSpecs(const KeyKeyPopupMenuSnapshot& snap,
                                                                  bool includeMiniMode = false,
                                                                  bool includeInputMethods = true) {
    std::vector<KeyKeyPopupMenuEntrySpec> specs;

    if (includeInputMethods) {
        UINT idx = 0;
        for (const auto& im : snap.inputMethods) {
            if (im.suppressed && im.identifier != snap.primaryInputMethod) {
                ++idx;
                continue;
            }
            KeyKeyPopupMenuEntrySpec entry;
            entry.id = kKeyKeyMenuIdInputMethodBase + idx;
            entry.radioChecked = (im.identifier == snap.primaryInputMethod);
            entry.text = im.localizedName;
            specs.push_back(std::move(entry));
            ++idx;
        }

        KeyKeyPopupMenuEntrySpec sep1;
        sep1.separator = true;
        specs.push_back(sep1);
    }

    const wchar_t scKey = ResolveKeyKeyConverterKeyUpper(snap.chineseConverterToggleKey);

    if (!snap.capsLockAlphanumericMode) {
        KeyKeyPopupMenuEntrySpec alpha;
        alpha.id = kKeyKeyMenuIdToggleAlpha;
        if (snap.ignoreShiftToggle) {
            alpha.text = snap.alphanumericMode
                ? KeyKeyMenuTextTr(snap.uiLanguage,
                                   L"\u5207\u63DB\u81F3\u4E2D\u6587\u6A21\u5F0F",
                                   L"\u5207\u6362\u5230\u4E2D\u6587\u6A21\u5F0F",
                                   L"Switch to Chinese Mode")
                : KeyKeyMenuTextTr(snap.uiLanguage,
                                   L"\u5207\u63DB\u81F3\u82F1\u6587\u6A21\u5F0F",
                                   L"\u5207\u6362\u5230\u82F1\u6587\u6A21\u5F0F",
                                   L"Switch to English Mode");
        } else {
            alpha.text = snap.alphanumericMode
                ? KeyKeyMenuTextTr(snap.uiLanguage,
                                   L"\u5207\u63DB\u81F3\u4E2D\u6587\u6A21\u5F0F (Shift)",
                                   L"\u5207\u6362\u5230\u4E2D\u6587\u6A21\u5F0F (Shift)",
                                   L"Switch to Chinese Mode (Shift)")
                : KeyKeyMenuTextTr(snap.uiLanguage,
                                   L"\u5207\u63DB\u81F3\u82F1\u6587\u6A21\u5F0F (Shift)",
                                   L"\u5207\u6362\u5230\u82F1\u6587\u6A21\u5F0F (Shift)",
                                   L"Switch to English Mode (Shift)");
        }
        specs.push_back(std::move(alpha));
    }

    KeyKeyPopupMenuEntrySpec sc;
    sc.id = kKeyKeyMenuIdToggleSimplified;
    sc.checked = snap.simplifiedChineseEnabled;
    if (scKey != 0) {
        sc.text = std::wstring(KeyKeyMenuTextTr(
                      snap.uiLanguage,
                      L"\u7C21\u9AD4\u4E2D\u6587\u8F38\u51FA (Ctrl+Alt+",
                      L"\u7B80\u4F53\u4E2D\u6587\u8F93\u51FA (Ctrl+Alt+",
                      L"Simplified Chinese Output (Ctrl+Alt+")) +
                  scKey + L")";
    } else {
        sc.text = KeyKeyMenuTextTr(snap.uiLanguage,
                                   L"\u7C21\u9AD4\u4E2D\u6587\u8F38\u51FA",
                                   L"\u7B80\u4F53\u4E2D\u6587\u8F93\u51FA",
                                   L"Simplified Chinese Output");
    }
    specs.push_back(std::move(sc));

    KeyKeyPopupMenuEntrySpec fw;
    fw.id = kKeyKeyMenuIdToggleFullWidth;
    fw.checked = snap.fullWidthMode;
    fw.text = KeyKeyMenuTextTr(snap.uiLanguage,
                               L"\u5168\u5F62\u6A21\u5F0F (Shift+Space)",
                               L"\u5168\u89D2\u6A21\u5F0F (Shift+Space)",
                               L"Full-Width Mode (Shift+Space)");
    specs.push_back(std::move(fw));

    KeyKeyPopupMenuEntrySpec sep2;
    sep2.separator = true;
    specs.push_back(sep2);

    KeyKeyPopupMenuEntrySpec sym;
    sym.id = kKeyKeyMenuIdOpenSymbols;
    sym.grayed = !snap.symbolPickerAvailable;
    sym.text = KeyKeyMenuTextTr(snap.uiLanguage,
                                L"\u7B26\u865F\u8868 / \u7F50\u982D\u8A0A\u606F (Ctrl+Alt+.)",
                                L"\u7B26\u53F7\u8868 / \u5E38\u7528\u7247\u8BED (Ctrl+Alt+.)",
                                L"Symbols & Snippets (Ctrl+Alt+.)");
    specs.push_back(std::move(sym));

    KeyKeyPopupMenuEntrySpec kbd;
    kbd.id = kKeyKeyMenuIdOpenPunctKeyboard;
    kbd.grayed = !snap.punctuationKeyboardAvailable;
    kbd.text = KeyKeyMenuTextTr(snap.uiLanguage,
                                L"\u6A19\u9EDE\u7B26\u865F\u9375\u76E4 (Ctrl+Alt+,)",
                                L"\u6807\u70B9\u7B26\u53F7\u952E\u76D8 (Ctrl+Alt+,)",
                                L"Punctuation Keyboard (Ctrl+Alt+,)");
    specs.push_back(std::move(kbd));

    KeyKeyPopupMenuEntrySpec gen;
    gen.id = kKeyKeyMenuIdOpenGeneric;
    gen.text = KeyKeyMenuTextTr(snap.uiLanguage,
                                L"\u901A\u7528\u8F38\u5165\u6CD5 / \u532F\u5165 .cin...",
                                L"\u901A\u7528\u8F93\u5165\u6CD5 / \u5BFC\u5165 .cin...",
                                L"Generic & Import .cin...");
    specs.push_back(std::move(gen));

    KeyKeyPopupMenuEntrySpec phrase;
    phrase.id = kKeyKeyMenuIdOpenPhraseEditor;
    phrase.text = KeyKeyMenuTextTr(snap.uiLanguage,
                                   L"\u8A5E\u5F59\u7DE8\u8F2F\u5668...",
                                   L"\u8BCD\u6C47\u7F16\u8F91\u5668...",
                                   L"User Phrase Editor...");
    specs.push_back(std::move(phrase));

    KeyKeyPopupMenuEntrySpec sep3;
    sep3.separator = true;
    specs.push_back(sep3);

    KeyKeyPopupMenuEntrySpec floatBar;
    floatBar.id = kKeyKeyMenuIdToggleFloatingBar;
    floatBar.checked = snap.floatingBarEnabled;
    floatBar.text = KeyKeyMenuTextTr(snap.uiLanguage,
                                     L"\u986F\u793A\u6D6E\u52D5\u8A9E\u8A00\u5217",
                                     L"\u663E\u793A\u6D6E\u52A8\u8BED\u8A00\u680F",
                                     L"Show Floating Language Bar");
    specs.push_back(std::move(floatBar));

    if (includeMiniMode) {
        KeyKeyPopupMenuEntrySpec mini;
        mini.id = kKeyKeyMenuIdToggleMiniMode;
        mini.checked = snap.floatingBarMiniMode;
        mini.text = KeyKeyMenuTextTr(snap.uiLanguage,
                                     L"\u8FF7\u4F60\u6A21\u5F0F",
                                     L"\u8FF7\u4F60\u6A21\u5F0F",
                                     L"Mini Mode");
        specs.push_back(std::move(mini));
    }

    KeyKeyPopupMenuEntrySpec upd;
    upd.id = kKeyKeyMenuIdCheckUpdates;
    upd.text = KeyKeyMenuTextTr(snap.uiLanguage,
                                L"\u6AA2\u67E5\u66F4\u65B0...",
                                L"\u68C0\u67E5\u66F4\u65B0...",
                                L"Check for Updates...");
    specs.push_back(std::move(upd));

    KeyKeyPopupMenuEntrySpec pref;
    pref.id = kKeyKeyMenuIdOpenPreferences;
    pref.text = KeyKeyMenuTextTr(snap.uiLanguage,
                                 L"\u504F\u597D\u8A2D\u5B9A...",
                                 L"\u504F\u597D\u8BBE\u7F6E...",
                                 L"Preferences...");
    specs.push_back(std::move(pref));

    return specs;
}

inline HMENU BuildKeyKeyWin32PopupMenu(const KeyKeyPopupMenuSnapshot& snap,
                                       bool includeMiniMode = false,
                                       bool includeInputMethods = true) {
    HMENU hMenu = CreatePopupMenu();
    if (!hMenu) {
        return nullptr;
    }

    auto specs = BuildKeyKeyMenuSpecs(snap, includeMiniMode, includeInputMethods);
    UINT firstImId = 0;
    UINT lastImId = 0;
    UINT checkedImId = 0;

    for (const auto& entry : specs) {
        if (entry.separator) {
            AppendMenuW(hMenu, MF_SEPARATOR, 0, nullptr);
            continue;
        }
        UINT flags = MF_STRING;
        if (entry.grayed) {
            flags |= MF_GRAYED;
        }
        if (entry.checked) {
            flags |= MF_CHECKED;
        }
        AppendMenuW(hMenu, flags, entry.id, entry.text.c_str());
        if (entry.id >= kKeyKeyMenuIdInputMethodBase) {
            if (firstImId == 0) {
                firstImId = entry.id;
            }
            lastImId = entry.id;
            if (entry.radioChecked) {
                checkedImId = entry.id;
            }
        }
    }

    if (firstImId != 0 && checkedImId != 0) {
        CheckMenuRadioItem(hMenu, firstImId, lastImId, checkedImId, MF_BYCOMMAND);
    }
    return hMenu;
}

inline HMENU BuildKeyKeyInputMethodPopupMenu(const KeyKeyPopupMenuSnapshot& snap) {
    HMENU hMenu = CreatePopupMenu();
    if (!hMenu) {
        return nullptr;
    }
    UINT idx = 0;
    UINT firstImId = 0;
    UINT lastImId = 0;
    UINT checkedImId = 0;
    for (const auto& im : snap.inputMethods) {
        if (im.suppressed && im.identifier != snap.primaryInputMethod) {
            ++idx;
            continue;
        }
        UINT id = kKeyKeyMenuIdInputMethodBase + idx;
        AppendMenuW(hMenu, MF_STRING, id, im.localizedName.c_str());
        if (firstImId == 0) {
            firstImId = id;
        }
        lastImId = id;
        if (im.identifier == snap.primaryInputMethod) {
            checkedImId = id;
        }
        ++idx;
    }
    if (firstImId != 0 && checkedImId != 0) {
        CheckMenuRadioItem(hMenu, firstImId, lastImId, checkedImId, MF_BYCOMMAND);
    }
    AppendMenuW(hMenu, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(hMenu, MF_STRING, kKeyKeyMenuIdOpenGeneric,
                KeyKeyMenuTextTr(snap.uiLanguage,
                                 L"\u7BA1\u7406\u8F38\u5165\u6CD5 / \u532F\u5165 .cin...",
                                 L"\u7BA1\u7406\u8F93\u5165\u6CD5 / \u5BFC\u5165 .cin...",
                                 L"Manage Input Methods / Import .cin..."));
    return hMenu;
}

} // namespace KeyKeyWin
