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

KeyKeyPopupMenuSnapshot KeyKeyLangBarButton::captureMenuSnapshot() const {
    if (!m_owner) {
        return {};
    }
    return m_owner->capturePopupMenuSnapshot();
}

std::vector<KeyKeyPopupMenuEntrySpec> KeyKeyLangBarButton::buildMenuSpecs(bool includeMiniMode, bool includeInputMethods) const {
    if (!m_owner) {
        return {};
    }
    return BuildKeyKeyMenuSpecs(captureMenuSnapshot(), includeMiniMode, includeInputMethods);
}

HMENU KeyKeyLangBarButton::buildWin32PopupMenu(bool includeMiniMode, bool includeInputMethods) const {
    if (!m_owner) {
        return nullptr;
    }
    return BuildKeyKeyWin32PopupMenu(captureMenuSnapshot(), includeMiniMode, includeInputMethods);
}

HMENU KeyKeyLangBarButton::buildInputMethodPopupMenu() const {
    if (!m_owner) {
        return nullptr;
    }
    return BuildKeyKeyInputMethodPopupMenu(captureMenuSnapshot());
}

bool KeyKeyLangBarButton::IsPreferencesLaunchMenuId(UINT wID) {
    return IsKeyKeyPreferencesLaunchMenuId(wID);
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
        UINT cmd = RunKeyKeyModalPopupMenu(
            hInst,
            hMenu,
            TPM_RIGHTBUTTON | TPM_RETURNCMD | TPM_NONOTIFY,
            pt,
            false,
            &IsKeyKeyPreferencesLaunchMenuId);
        if (cmd != 0) {
            OnMenuSelect(cmd);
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
    return m_owner->executePopupMenuCommand(wID);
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
