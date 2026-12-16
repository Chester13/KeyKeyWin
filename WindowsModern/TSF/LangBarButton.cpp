//
// LangBarButton.cpp
// Windows 11 taskbar system tray input mode indicator (GUID_LBI_INPUTMODE) & context menu.
//

#include "LangBarButton.h"
#include "ComServer.h"
#include "Guids.h"
#include "TextService.h"
#include "ThemeHelper.h"

#include <oleauto.h>
#include <olectl.h>
#include <strsafe.h>

#include <algorithm>
#include <cmath>
#include <vector>

namespace KeyKeyWin {

namespace {

constexpr UINT kMenuIdToggleAlpha = 1001;
constexpr UINT kMenuIdToggleFullWidth = 1002;
constexpr UINT kMenuIdToggleSimplified = 1003;
constexpr UINT kMenuIdOpenSymbols = 1004;
constexpr UINT kMenuIdOpenPhraseEditor = 1005;
constexpr UINT kMenuIdOpenPreferences = 1006;
constexpr UINT kMenuIdOpenGeneric = 1007;
constexpr UINT kMenuIdToggleFloatingBar = 1008;
constexpr UINT kMenuIdToggleMiniMode = 1009;
constexpr UINT kMenuIdOpenPunctKeyboard = 1010;
constexpr UINT kMenuIdCheckUpdates = 1011;
constexpr UINT kMenuIdInputMethodBase = 2000;

enum class TrayLang { ZhHk, ZhCn, En };

TrayLang ResolveTrayLang(const std::string& raw) {
    if (KeyKeyEngineRuntime::IsEnglishUiLocaleTag(raw)) {
        return TrayLang::En;
    }
    if (KeyKeyEngineRuntime::IsSimplifiedChineseUiLocaleTag(raw)) {
        return TrayLang::ZhCn;
    }
    return TrayLang::ZhHk;
}

const wchar_t* Tr(TrayLang lang, const wchar_t* hk, const wchar_t* cn, const wchar_t* en) {
    switch (lang) {
        case TrayLang::ZhCn: return cn;
        case TrayLang::En: return en;
        default: return hk;
    }
}

wchar_t ResolveConverterKeyUpper(const std::string& raw) {
    for (char ch : raw) {
        if ((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9')) {
            return static_cast<wchar_t>((ch >= 'a' && ch <= 'z') ? (ch - 'a' + 'A') : ch);
        }
    }
    return 0;
}

} // namespace

KeyKeyLangBarButton::KeyKeyLangBarButton(KeyKeyTextService* owner)
    : m_refCount(1)
    , m_owner(owner) {
    DllAddRef();
}

KeyKeyLangBarButton::~KeyKeyLangBarButton() {
    if (m_sink) {
        m_sink->Release();
        m_sink = nullptr;
    }
    DllRelease();
}

void KeyKeyLangBarButton::detachOwner() {
    m_owner = nullptr;
}

void KeyKeyLangBarButton::notifyUpdate() {
    if (m_sink) {
        m_sink->OnUpdate(TF_LBI_ICON | TF_LBI_TEXT | TF_LBI_TOOLTIP | TF_LBI_STATUS);
    }
}

STDMETHODIMP KeyKeyLangBarButton::QueryInterface(REFIID riid, void** ppvObj) {
    if (!ppvObj) {
        return E_INVALIDARG;
    }
    *ppvObj = nullptr;
    if (IsEqualIID(riid, IID_IUnknown) ||
        IsEqualIID(riid, IID_ITfLangBarItem) ||
        IsEqualIID(riid, IID_ITfLangBarItemButton)) {
        *ppvObj = static_cast<ITfLangBarItemButton*>(this);
        AddRef();
        return S_OK;
    }
    if (IsEqualIID(riid, IID_ITfSource)) {
        *ppvObj = static_cast<ITfSource*>(this);
        AddRef();
        return S_OK;
    }
    return E_NOINTERFACE;
}

STDMETHODIMP_(ULONG) KeyKeyLangBarButton::AddRef() {
    return static_cast<ULONG>(InterlockedIncrement(&m_refCount));
}

STDMETHODIMP_(ULONG) KeyKeyLangBarButton::Release() {
    LONG c = InterlockedDecrement(&m_refCount);
    if (c == 0) {
        delete this;
    }
    return static_cast<ULONG>(c);
}

STDMETHODIMP KeyKeyLangBarButton::GetInfo(TF_LANGBARITEMINFO* pInfo) {
    if (!pInfo) {
        return E_INVALIDARG;
    }
    ZeroMemory(pInfo, sizeof(*pInfo));
    pInfo->clsidService = CLSID_KeyKeyTextService;
    pInfo->guidItem = kGUID_LBI_INPUTMODE;
    pInfo->dwStyle = TF_LBI_STYLE_BTN_BUTTON | TF_LBI_STYLE_SHOWNINTRAY;
    pInfo->ulSort = 0;
    StringCchCopyW(pInfo->szDescription, ARRAYSIZE(pInfo->szDescription), L"KeyKey Mode");
    return S_OK;
}

STDMETHODIMP KeyKeyLangBarButton::GetStatus(DWORD* pdwStatus) {
    if (!pdwStatus) {
        return E_INVALIDARG;
    }
    *pdwStatus = 0;
    return S_OK;
}

STDMETHODIMP KeyKeyLangBarButton::Show(BOOL /*fShow*/) {
    return E_NOTIMPL;
}

STDMETHODIMP KeyKeyLangBarButton::GetTooltipString(BSTR* pbstrToolTip) {
    if (!pbstrToolTip) {
        return E_INVALIDARG;
    }
    std::wstring tip = m_owner ? m_owner->currentModeTooltip() : L"KeyKey";
    *pbstrToolTip = SysAllocString(tip.c_str());
    return *pbstrToolTip ? S_OK : E_OUTOFMEMORY;
}

std::vector<KeyKeyLangBarButton::MenuEntrySpec> KeyKeyLangBarButton::buildMenuSpecs(bool includeMiniMode, bool includeInputMethods) const {
    std::vector<MenuEntrySpec> specs;
    if (!m_owner) {
        return specs;
    }

    if (includeInputMethods) {
        auto ims = m_owner->availableInputMethods();
        std::string primary = m_owner->primaryInputMethod();
        UINT idx = 0;
        for (const auto& im : ims) {
            if (im.suppressed && im.identifier != primary) {
                ++idx;
                continue;
            }
            MenuEntrySpec entry;
            entry.id = kMenuIdInputMethodBase + idx;
            entry.radioChecked = (im.identifier == primary);
            entry.text = im.localizedName;
            specs.push_back(std::move(entry));
            ++idx;
        }

        MenuEntrySpec sep1;
        sep1.separator = true;
        specs.push_back(sep1);
    }

    const TrayLang lang = ResolveTrayLang(m_owner->uiLanguage());
    const wchar_t scKey = ResolveConverterKeyUpper(m_owner->chineseConverterToggleKey());

    if (!m_owner->isCapsLockAlphanumericMode()) {
        MenuEntrySpec alpha;
        alpha.id = kMenuIdToggleAlpha;
        alpha.text = m_owner->isAlphanumericMode()
            ? Tr(lang, L"\u5207\u63DB\u81F3\u4E2D\u6587\u6A21\u5F0F (Shift)", L"\u5207\u6362\u5230\u4E2D\u6587\u6A21\u5F0F (Shift)", L"Switch to Chinese Mode (Shift)")
            : Tr(lang, L"\u5207\u63DB\u81F3\u82F1\u6587\u6A21\u5F0F (Shift)", L"\u5207\u6362\u5230\u82F1\u6587\u6A21\u5F0F (Shift)", L"Switch to English Mode (Shift)");
        specs.push_back(std::move(alpha));
    }

    MenuEntrySpec sc;
    sc.id = kMenuIdToggleSimplified;
    sc.checked = m_owner->isSimplifiedChineseEnabled();
    if (scKey != 0) {
        sc.text = std::wstring(Tr(lang, L"\u7C21\u9AD4\u4E2D\u6587\u8F38\u51FA (Ctrl+Alt+", L"\u7B80\u4F53\u4E2D\u6587\u8F93\u51FA (Ctrl+Alt+", L"Simplified Chinese Output (Ctrl+Alt+")) + scKey + L")";
    } else {
        sc.text = Tr(lang, L"\u7C21\u9AD4\u4E2D\u6587\u8F38\u51FA", L"\u7B80\u4F53\u4E2D\u6587\u8F93\u51FA", L"Simplified Chinese Output");
    }
    specs.push_back(std::move(sc));

    MenuEntrySpec fw;
    fw.id = kMenuIdToggleFullWidth;
    fw.checked = m_owner->isFullWidthMode();
    fw.text = Tr(lang, L"\u5168\u5F62\u6A21\u5F0F (Shift+Space)", L"\u5168\u89D2\u6A21\u5F0F (Shift+Space)", L"Full-Width Mode (Shift+Space)");
    specs.push_back(std::move(fw));

    MenuEntrySpec sep2;
    sep2.separator = true;
    specs.push_back(sep2);

    MenuEntrySpec sym;
    sym.id = kMenuIdOpenSymbols;
    sym.grayed = !m_owner->isSymbolPickerAvailable();
    sym.text = Tr(lang, L"\u7B26\u865F\u8868 / \u7F50\u982D\u8A0A\u606F (Ctrl+Alt+.)", L"\u7B26\u53F7\u8868 / \u5E38\u7528\u7247\u8BED (Ctrl+Alt+.)", L"Symbols & Snippets (Ctrl+Alt+.)");
    specs.push_back(std::move(sym));

    MenuEntrySpec kbd;
    kbd.id = kMenuIdOpenPunctKeyboard;
    kbd.grayed = !m_owner->isPunctuationKeyboardAvailable();
    kbd.text = Tr(lang, L"\u6A19\u9EDE\u7B26\u865F\u9375\u76E4 (Ctrl+Alt+,)", L"\u6807\u70B9\u7B26\u53F7\u952E\u76D8 (Ctrl+Alt+,)", L"Punctuation Keyboard (Ctrl+Alt+,)");
    specs.push_back(std::move(kbd));

    MenuEntrySpec gen;
    gen.id = kMenuIdOpenGeneric;
    gen.text = Tr(lang, L"\u901A\u7528\u8F38\u5165\u6CD5 / \u532F\u5165 .cin...", L"\u901A\u7528\u8F93\u5165\u6CD5 / \u5BFC\u5165 .cin...", L"Generic & Import .cin...");
    specs.push_back(std::move(gen));

    MenuEntrySpec phrase;
    phrase.id = kMenuIdOpenPhraseEditor;
    phrase.text = Tr(lang, L"\u8A5E\u5F59\u7DE8\u8F2F\u5668...", L"\u8BCD\u6C47\u7F16\u8F91\u5668...", L"User Phrase Editor...");
    specs.push_back(std::move(phrase));

    MenuEntrySpec sep3;
    sep3.separator = true;
    specs.push_back(sep3);

    MenuEntrySpec floatBar;
    floatBar.id = kMenuIdToggleFloatingBar;
    floatBar.checked = m_owner->isFloatingBarEnabled();
    floatBar.text = Tr(lang, L"\u986F\u793A\u6D6E\u52D5\u8A9E\u8A00\u5217", L"\u663E\u793A\u6D6E\u52A8\u8BED\u8A00\u680F", L"Show Floating Language Bar");
    specs.push_back(std::move(floatBar));

    if (includeMiniMode) {
        MenuEntrySpec mini;
        mini.id = kMenuIdToggleMiniMode;
        mini.checked = m_owner->isFloatingBarMiniMode();
        mini.text = Tr(lang, L"\u8FF7\u4F60\u6A21\u5F0F", L"\u8FF7\u4F60\u6A21\u5F0F", L"Mini Mode");
        specs.push_back(std::move(mini));
    }

    MenuEntrySpec upd;
    upd.id = kMenuIdCheckUpdates;
    upd.text = Tr(lang, L"\u6AA2\u67E5\u66F4\u65B0...", L"\u68C0\u67E5\u66F4\u65B0...", L"Check for Updates...");
    specs.push_back(std::move(upd));

    MenuEntrySpec pref;
    pref.id = kMenuIdOpenPreferences;
    pref.text = Tr(lang, L"\u504F\u597D\u8A2D\u5B9A...", L"\u504F\u597D\u8BBE\u7F6E...", L"Preferences...");
    specs.push_back(std::move(pref));

    return specs;
}

HMENU KeyKeyLangBarButton::buildWin32PopupMenu(bool includeMiniMode, bool includeInputMethods) const {
    if (!m_owner) {
        return nullptr;
    }
    HMENU hMenu = CreatePopupMenu();
    if (!hMenu) {
        return nullptr;
    }

    auto specs = buildMenuSpecs(includeMiniMode, includeInputMethods);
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
        if (entry.id >= kMenuIdInputMethodBase) {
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

HMENU KeyKeyLangBarButton::buildInputMethodPopupMenu() const {
    if (!m_owner) {
        return nullptr;
    }
    HMENU hMenu = CreatePopupMenu();
    if (!hMenu) {
        return nullptr;
    }
    auto ims = m_owner->availableInputMethods();
    std::string primary = m_owner->primaryInputMethod();
    UINT idx = 0;
    UINT firstImId = 0;
    UINT lastImId = 0;
    UINT checkedImId = 0;
    for (const auto& im : ims) {
        if (im.suppressed && im.identifier != primary) {
            ++idx;
            continue;
        }
        UINT id = kMenuIdInputMethodBase + idx;
        AppendMenuW(hMenu, MF_STRING, id, im.localizedName.c_str());
        if (firstImId == 0) {
            firstImId = id;
        }
        lastImId = id;
        if (im.identifier == primary) {
            checkedImId = id;
        }
        ++idx;
    }
    if (firstImId != 0 && checkedImId != 0) {
        CheckMenuRadioItem(hMenu, firstImId, lastImId, checkedImId, MF_BYCOMMAND);
    }
    const TrayLang lang = ResolveTrayLang(m_owner->uiLanguage());
    AppendMenuW(hMenu, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(hMenu, MF_STRING, kMenuIdOpenGeneric,
                Tr(lang, L"\u7BA1\u7406\u8F38\u5165\u6CD5 / \u532F\u5165 .cin...",
                   L"\u7BA1\u7406\u8F93\u5165\u6CD5 / \u5BFC\u5165 .cin...",
                   L"Manage Input Methods / Import .cin..."));
    return hMenu;
}

bool KeyKeyLangBarButton::IsPreferencesLaunchMenuId(UINT wID) {
    return wID == kMenuIdOpenGeneric ||
           wID == kMenuIdOpenPhraseEditor ||
           wID == kMenuIdOpenPreferences ||
           wID == kMenuIdCheckUpdates;
}

HRESULT KeyKeyLangBarButton::executeMenuCommand(UINT wID) {
    return OnMenuSelect(wID);
}

STDMETHODIMP KeyKeyLangBarButton::OnClick(TfLBIClick click, POINT pt, const RECT* /*prcArea*/) {
    if (!m_owner) {
        return S_OK;
    }
    if (click == TF_LBI_CLK_LEFT) {
        m_owner->toggleAlphanumericFromLangBar();
        return S_OK;
    }
    if (click == TF_LBI_CLK_RIGHT) {
        if (m_owner->isSecureMode()) {
            return S_OK;
        }
        struct SelfRefGuard {
            KeyKeyLangBarButton* ptr;
            explicit SelfRefGuard(KeyKeyLangBarButton* p) : ptr(p) { ptr->AddRef(); }
            ~SelfRefGuard() { ptr->Release(); }
        } selfGuard(this);

        HMENU hMenu = buildWin32PopupMenu();
        if (!hMenu) {
            return S_OK;
        }
        HINSTANCE hInst = g_hInstance ? g_hInstance : GetModuleHandleW(nullptr);
        HWND menuHwnd = CreateWindowExW(
            WS_EX_TOOLWINDOW | WS_EX_TOPMOST,
            L"STATIC",
            L"",
            WS_POPUP,
            pt.x, pt.y, 1, 1,
            nullptr, nullptr, hInst, nullptr);
        if (menuHwnd) {
            SetForegroundWindow(menuHwnd);
            UINT cmd = static_cast<UINT>(TrackPopupMenuEx(
                hMenu,
                TPM_RIGHTBUTTON | TPM_RETURNCMD | TPM_NONOTIFY,
                pt.x, pt.y,
                menuHwnd,
                nullptr));
            PostMessageW(menuHwnd, WM_NULL, 0, 0);
            DestroyWindow(menuHwnd);
            DestroyMenu(hMenu);
            if (cmd != 0) {
                OnMenuSelect(cmd);
            }
        } else {
            DestroyMenu(hMenu);
        }
    }
    return S_OK;
}

STDMETHODIMP KeyKeyLangBarButton::InitMenu(ITfMenu* pMenu) {
    if (!pMenu || !m_owner) {
        return E_INVALIDARG;
    }

    auto specs = buildMenuSpecs();
    for (const auto& entry : specs) {
        if (entry.separator) {
            pMenu->AddMenuItem(0, TF_LBMENUF_SEPARATOR, nullptr, nullptr, nullptr, 0, nullptr);
            continue;
        }
        DWORD flags = 0;
        if (entry.radioChecked) {
            flags |= TF_LBMENUF_RADIOCHECKED;
        }
        if (entry.checked) {
            flags |= TF_LBMENUF_CHECKED;
        }
        if (entry.grayed) {
            flags |= TF_LBMENUF_GRAYED;
        }
        pMenu->AddMenuItem(entry.id, flags, nullptr, nullptr,
                           entry.text.c_str(), static_cast<ULONG>(entry.text.size()), nullptr);
    }

    return S_OK;
}

STDMETHODIMP KeyKeyLangBarButton::OnMenuSelect(UINT wID) {
    if (!m_owner) {
        return S_OK;
    }
    if (wID >= kMenuIdInputMethodBase) {
        size_t idx = wID - kMenuIdInputMethodBase;
        auto ims = m_owner->availableInputMethods();
        if (idx < ims.size()) {
            m_owner->selectInputMethodFromLangBar(ims[idx].identifier);
        }
        return S_OK;
    }
    switch (wID) {
        case kMenuIdToggleAlpha:      m_owner->toggleAlphanumericFromLangBar(); break;
        case kMenuIdToggleFullWidth:  m_owner->toggleFullWidthFromLangBar(); break;
        case kMenuIdToggleSimplified: m_owner->toggleSimplifiedFromLangBar(); break;
        case kMenuIdOpenSymbols:
            if (m_owner->isSymbolPickerAvailable()) {
                m_owner->openSymbolPopupFromLangBar();
            }
            break;
        case kMenuIdOpenPunctKeyboard:
            if (m_owner->isPunctuationKeyboardAvailable()) {
                m_owner->openPunctuationKeyboardFromLangBar();
            }
            break;
        case kMenuIdOpenGeneric:        m_owner->launchPreferencesApp(L"/generic"); break;
        case kMenuIdOpenPhraseEditor:   m_owner->launchPreferencesApp(L"/phrases"); break;
        case kMenuIdCheckUpdates:       m_owner->launchPreferencesApp(L"/update"); break;
        case kMenuIdOpenPreferences:    m_owner->launchPreferencesApp(L""); break;
        case kMenuIdToggleFloatingBar:  m_owner->toggleFloatingBarVisibilityFromUi(); break;
        case kMenuIdToggleMiniMode:     m_owner->toggleFloatingBarMiniModeFromUi(); break;
        default: break;
    }
    return S_OK;
}

HICON KeyKeyLangBarButton::CreateModeGlyphIcon(const std::wstring& glyph, bool lightTaskbar) {
    HDC screenDc = GetDC(nullptr);
    using GetDpiForSystemFn = UINT(WINAPI*)();
    using GetSystemMetricsForDpiFn = int(WINAPI*)(int, UINT);
    static HMODULE s_user32 = GetModuleHandleW(L"user32.dll");
    static auto s_getDpiForSystem = s_user32
        ? reinterpret_cast<GetDpiForSystemFn>(GetProcAddress(s_user32, "GetDpiForSystem"))
        : nullptr;
    static auto s_getSystemMetricsForDpi = s_user32
        ? reinterpret_cast<GetSystemMetricsForDpiFn>(GetProcAddress(s_user32, "GetSystemMetricsForDpi"))
        : nullptr;

    UINT sysDpi = s_getDpiForSystem ? s_getDpiForSystem() : 0;
    if (sysDpi < 72 && screenDc) {
        sysDpi = static_cast<UINT>(GetDeviceCaps(screenDc, LOGPIXELSX));
    }
    if (sysDpi < 72) {
        sysDpi = 96;
    }
    int nativeSmIcon = s_getSystemMetricsForDpi
        ? s_getSystemMetricsForDpi(SM_CXSMICON, sysDpi)
        : GetSystemMetrics(SM_CXSMICON);
    if (screenDc) {
        ReleaseDC(nullptr, screenDc);
    }
    return CreateModeGlyphIconForSize(glyph, lightTaskbar, nativeSmIcon > 0 ? nativeSmIcon : 16);
}

HICON KeyKeyLangBarButton::CreateModeGlyphIconForSize(const std::wstring& glyph, bool lightTaskbar, int iconSizePx) {
    HDC screenDc = GetDC(nullptr);
    const int size = (std::clamp)(iconSizePx, 16, 64);
    const int fontHeight = -static_cast<int>(std::lround(static_cast<double>(size) * 0.82));

    BITMAPV5HEADER bi = {};
    bi.bV5Size = sizeof(bi);
    bi.bV5Width = size;
    bi.bV5Height = -size;
    bi.bV5Planes = 1;
    bi.bV5BitCount = 32;
    bi.bV5Compression = BI_BITFIELDS;
    bi.bV5RedMask = 0x00FF0000;
    bi.bV5GreenMask = 0x0000FF00;
    bi.bV5BlueMask = 0x000000FF;
    bi.bV5AlphaMask = 0xFF000000;

    void* bits = nullptr;
    HBITMAP colorBmp = CreateDIBSection(screenDc, reinterpret_cast<BITMAPINFO*>(&bi), DIB_RGB_COLORS, &bits, nullptr, 0);
    HDC memDc = CreateCompatibleDC(screenDc);
    HGDIOBJ oldBmp = SelectObject(memDc, colorBmp);

    // Clear transparent pixels
    if (bits) {
        ZeroMemory(bits, static_cast<size_t>(size) * size * 4);
    }

    // Draw crisp glyph into alpha-aware DIB at exact native SM_CXSMICON pixel resolution
    HFONT font = CreateFontW(
        fontHeight, 0, 0, 0, FW_SEMIBOLD, FALSE, FALSE, FALSE,
        DEFAULT_CHARSET, OUT_TT_PRECIS, CLIP_DEFAULT_PRECIS,
        ANTIALIASED_QUALITY, DEFAULT_PITCH | FF_SWISS, L"Microsoft JhengHei UI");
    HGDIOBJ oldFont = SelectObject(memDc, font);
    SetBkMode(memDc, TRANSPARENT);
    // Draw in pure white on black so luminance maps cleanly to alpha channel
    SetTextColor(memDc, RGB(255, 255, 255));
    RECT rc = {0, 0, size, size};
    DrawTextW(memDc, glyph.c_str(), static_cast<int>(glyph.size()), &rc, DT_CENTER | DT_VCENTER | DT_SINGLELINE);

    GdiFlush();
    if (bits) {
        auto* pixels = static_cast<DWORD*>(bits);
        BYTE r = lightTaskbar ? 24 : 248;
        BYTE g = lightTaskbar ? 24 : 248;
        BYTE b = lightTaskbar ? 28 : 252;
        for (int i = 0; i < size * size; ++i) {
            DWORD px = pixels[i];
            BYTE lum = static_cast<BYTE>((px & 0xFF));
            if (lum == 0) {
                pixels[i] = 0;
            } else {
                BYTE pr = static_cast<BYTE>((r * lum) / 255);
                BYTE pg = static_cast<BYTE>((g * lum) / 255);
                BYTE pb = static_cast<BYTE>((b * lum) / 255);
                pixels[i] = (static_cast<DWORD>(lum) << 24) |
                            (static_cast<DWORD>(pr) << 16) |
                            (static_cast<DWORD>(pg) << 8) |
                            static_cast<DWORD>(pb);
            }
        }
    }

    SelectObject(memDc, oldFont);
    DeleteObject(font);
    SelectObject(memDc, oldBmp);
    DeleteDC(memDc);

    HBITMAP maskBmp = CreateBitmap(size, size, 1, 1, nullptr);
    ICONINFO ii = {};
    ii.fIcon = TRUE;
    ii.hbmMask = maskBmp;
    ii.hbmColor = colorBmp;
    HICON icon = CreateIconIndirect(&ii);

    DeleteObject(maskBmp);
    DeleteObject(colorBmp);
    ReleaseDC(nullptr, screenDc);
    return icon;
}

STDMETHODIMP KeyKeyLangBarButton::GetIcon(HICON* phIcon) {
    if (!phIcon) {
        return E_INVALIDARG;
    }
    std::wstring glyph = m_owner ? m_owner->currentModeBadgeGlyph() : L"\u7CB5";
    *phIcon = CreateModeGlyphIcon(glyph, IsSystemTaskbarLightTheme());
    return (*phIcon != nullptr) ? S_OK : E_FAIL;
}

STDMETHODIMP KeyKeyLangBarButton::GetText(BSTR* pbstrText) {
    if (!pbstrText) {
        return E_INVALIDARG;
    }
    std::wstring glyph = m_owner ? m_owner->currentModeBadgeGlyph() : L"\u7CB5";
    *pbstrText = SysAllocString(glyph.c_str());
    return *pbstrText ? S_OK : E_OUTOFMEMORY;
}

STDMETHODIMP KeyKeyLangBarButton::AdviseSink(REFIID riid, IUnknown* punk, DWORD* pdwCookie) {
    if (!punk || !pdwCookie) {
        return E_INVALIDARG;
    }
    if (!IsEqualIID(riid, IID_ITfLangBarItemSink)) {
        return CONNECT_E_CANNOTCONNECT;
    }
    if (m_sink) {
        return CONNECT_E_ADVISELIMIT;
    }
    HRESULT hr = punk->QueryInterface(IID_ITfLangBarItemSink, reinterpret_cast<void**>(&m_sink));
    if (SUCCEEDED(hr)) {
        *pdwCookie = m_sinkCookie;
    }
    return hr;
}

STDMETHODIMP KeyKeyLangBarButton::UnadviseSink(DWORD dwCookie) {
    if (dwCookie != m_sinkCookie || !m_sink) {
        return CONNECT_E_NOCONNECTION;
    }
    m_sink->Release();
    m_sink = nullptr;
    return S_OK;
}

} // namespace KeyKeyWin
