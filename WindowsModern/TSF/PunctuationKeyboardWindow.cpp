//
// PunctuationKeyboardWindow.cpp
// Per-Monitor DPI V2 Direct2D/DirectWrite 46-key QWERTY Punctuation Keyboard (`BIKeyboardForm` parity).
//

#include "PunctuationKeyboardWindow.h"
#include "ThemeHelper.h"

#include <windowsx.h>
#include <algorithm>
#include <cstdlib>

namespace KeyKeyWin {

namespace {

std::wstring LocalizedKeyboardTitle(const std::string& uiLang) {
    if (IsEnglishUiLocaleTagInline(uiLang)) {
        return L"Punctuation Keyboard";
    }
    if (IsSimplifiedChineseUiLocaleTagInline(uiLang)) {
        return L"\u6807\u70B9\u7B26\u53F7\u952E\u76D8";
    }
    return L"\u6A19\u9EDE\u7B26\u865F\u9375\u76E4";
}

} // namespace

const std::vector<PunctuationKeyboardWindow::KeyDef>& PunctuationKeyboardWindow::keyDefinitions() {
    static const std::vector<KeyDef> kKeys = {
        // Row 0 (13 keys: 1..9, 0, -, =, \)
        {'1', L"1", L"\u250C", 0, 0},
        {'2', L"2", L"\u252C", 0, 1},
        {'3', L"3", L"\u2510", 0, 2},
        {'4', L"4", L"\u301D", 0, 3},
        {'5', L"5", L"\u301E", 0, 4},
        {'6', L"6", L"\u2018", 0, 5},
        {'7', L"7", L"\u2019", 0, 6},
        {'8', L"8", L"\u201C", 0, 7},
        {'9', L"9", L"\u201D", 0, 8},
        {'0', L"0", L"\u300E", 0, 9},
        {VK_OEM_MINUS, L"-", L"\u300F", 0, 10},
        {VK_OEM_PLUS,  L"=", L"\u300C", 0, 11},
        {VK_OEM_5,     L"\\", L"\u300D", 0, 12},
        // Row 1 (12 keys: Q..P, [, ])
        {'Q', L"Q", L"\u251C", 1, 0},
        {'W', L"W", L"\u253C", 1, 1},
        {'E', L"E", L"\u2524", 1, 2},
        {'R', L"R", L"\u203B", 1, 3},
        {'T', L"T", L"\u3008", 1, 4},
        {'Y', L"Y", L"\u3009", 1, 5},
        {'U', L"U", L"\u300A", 1, 6},
        {'I', L"I", L"\u300B", 1, 7},
        {'O', L"O", L"\u3010", 1, 8},
        {'P', L"P", L"\u3011", 1, 9},
        {VK_OEM_4, L"[", L"\uFE5D", 1, 10},
        {VK_OEM_6, L"]", L"\uFE5E", 1, 11},
        // Row 2 (11 keys: A..L, ;, ')
        {'A', L"A", L"\u2514", 2, 0},
        {'S', L"S", L"\u2534", 2, 1},
        {'D', L"D", L"\u2518", 2, 2},
        {'F', L"F", L"\u25CB", 2, 3},
        {'G', L"G", L"\u25CF", 2, 4},
        {'H', L"H", L"\u2191", 2, 5},
        {'J', L"J", L"\u2193", 2, 6},
        {'K', L"K", L"\uFF01", 2, 7},
        {'L', L"L", L"\uFF1A", 2, 8},
        {VK_OEM_1, L";", L"\uFF1B", 2, 9},
        {VK_OEM_7, L"'", L"\u3001", 2, 10},
        // Row 3 (10 keys: Z..M, ,, ., /)
        {'Z', L"Z", L"\u2500", 3, 0},
        {'X', L"X", L"\u2502", 3, 1},
        {'C', L"C", L"\u25CE", 3, 2},
        {'V', L"V", L"\u00A7", 3, 3},
        {'B', L"B", L"\u2190", 3, 4},
        {'N', L"N", L"\u2192", 3, 5},
        {'M', L"M", L"\u3002", 3, 6},
        {VK_OEM_COMMA,  L",", L"\uFF0C", 3, 7},
        {VK_OEM_PERIOD, L".", L"\u2027", 3, 8},
        {VK_OEM_2,      L"/", L"\uFF1F", 3, 9},
    };
    return kKeys;
}

bool PunctuationKeyboardWindow::lookupSymbolForVirtualKey(UINT vk, std::wstring& outSymbol) {
    for (const auto& k : keyDefinitions()) {
        if (k.vk == vk) {
            outSymbol = k.symbol;
            return true;
        }
    }
    return false;
}

PunctuationKeyboardWindow::PunctuationKeyboardWindow() = default;

PunctuationKeyboardWindow::~PunctuationKeyboardWindow() {
    destroy();
}

bool PunctuationKeyboardWindow::ensureCreated(HINSTANCE hInst, HWND ownerHwnd) {
    if (m_creatingHwnd) {
        return false;
    }
    if (m_hwnd && IsWindow(m_hwnd)) {
        if (!NeedsPopupOwnerOrBandRebind(m_hwnd, ownerHwnd)) {
            return true;
        }
    }
    struct CreatingGuard {
        bool& flag;
        explicit CreatingGuard(bool& f) : flag(f) { flag = true; }
        ~CreatingGuard() { flag = false; }
    } creatingGuard(m_creatingHwnd);

    if (m_hwnd && IsWindow(m_hwnd)) {
        discardD2DResources();
        HWND oldHwnd = m_hwnd;
        m_hwnd = nullptr;
        SetWindowLongPtrW(oldHwnd, GWLP_USERDATA, 0);
        if (GetCapture() == oldHwnd) {
            ReleaseCapture();
        }
        DestroyWindow(oldHwnd);
        m_mouseDown = false;
        m_dragging = false;
        m_trackingMouseLeave = false;
        m_hoverKey = -1;
        m_hoverClose = false;
    }
    if (!hInst) {
        hInst = GetModuleHandleW(nullptr);
    }

    WNDCLASSEXW wc = {};
    wc.cbSize = sizeof(wc);
    if (!GetClassInfoExW(hInst, kWindowClassName, &wc)) {
        wc.cbSize = sizeof(wc);
        wc.style = CS_HREDRAW | CS_VREDRAW | CS_DROPSHADOW;
        wc.lpfnWndProc = &PunctuationKeyboardWindow::WndProc;
        wc.hInstance = hInst;
        wc.hCursor = LoadCursorW(nullptr, IDC_ARROW);
        wc.lpszClassName = kWindowClassName;
        if (!RegisterClassExW(&wc) && GetLastError() != ERROR_CLASS_ALREADY_EXISTS) {
            return false;
        }
    }

    HWND createdHwnd = CreateOwnedTopmostPopupWindow(
        WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE,
        kWindowClassName,
        L"",
        WS_POPUP,
        0, 0, 1, 1,
        ownerHwnd, hInst, this);
    if (!createdHwnd) {
        return false;
    }
    if (m_hwnd && m_hwnd != createdHwnd && IsWindow(m_hwnd)) {
        HWND stray = m_hwnd;
        m_hwnd = nullptr;
        SetWindowLongPtrW(stray, GWLP_USERDATA, 0);
        DestroyWindow(stray);
    }
    m_hwnd = createdHwnd;
    return true;
}

void PunctuationKeyboardWindow::destroy() {
    discardD2DResources();
    if (m_dwriteFactory) {
        m_dwriteFactory->Release();
        m_dwriteFactory = nullptr;
    }
    if (m_d2dFactory) {
        m_d2dFactory->Release();
        m_d2dFactory = nullptr;
    }
    if (m_hwnd) {
        HWND hwnd = m_hwnd;
        m_hwnd = nullptr;
        SetWindowLongPtrW(hwnd, GWLP_USERDATA, 0);
        if (GetCapture() == hwnd) {
            ReleaseCapture();
        }
        DestroyWindow(hwnd);
    }
    m_mouseDown = false;
    m_dragging = false;
    m_trackingMouseLeave = false;
}

void PunctuationKeyboardWindow::setOnSymbolSelected(SymbolSelectedCallback cb) {
    m_onSelected = std::move(cb);
}

void PunctuationKeyboardWindow::setOnCloseRequested(CloseRequestedCallback cb) {
    m_onCloseRequested = std::move(cb);
}

void PunctuationKeyboardWindow::ensureD2DResources() {
    if (!m_d2dFactory) {
        m_d2dFactory = AcquireSharedD2DFactory();
    }
    if (!m_dwriteFactory) {
        m_dwriteFactory = AcquireSharedDWriteFactory();
    }
    if (m_d2dFactory && m_hwnd && !m_presenter.hasTarget()) {
        m_presenter.ensureTarget(m_d2dFactory);
    }
}

void PunctuationKeyboardWindow::discardD2DResources() {
    m_presenter.discard();
}

void PunctuationKeyboardWindow::computeLayout(UINT dpi, int& outWidth, int& outHeight) {
    m_layoutDpi = (dpi >= 72) ? dpi : 96;
    const int pad = ScaleByDpi(8, m_layoutDpi);
    const int headerH = ScaleByDpi(24, m_layoutDpi);
    const int keyW = ScaleByDpi(32, m_layoutDpi);
    const int keyH = ScaleByDpi(34, m_layoutDpi);
    const int gap = ScaleByDpi(3, m_layoutDpi);
    const int rowOffsets[4] = {
        0,
        ScaleByDpi(12, m_layoutDpi),
        ScaleByDpi(22, m_layoutDpi),
        ScaleByDpi(36, m_layoutDpi),
    };

    const int gridW = 13 * keyW + 12 * gap;
    outWidth = pad * 2 + gridW;
    outHeight = pad + headerH + ScaleByDpi(4, m_layoutDpi) + 4 * keyH + 3 * gap + pad;

    const int closeSz = ScaleByDpi(20, m_layoutDpi);
    m_closeRect = RECT{
        outWidth - pad - closeSz,
        pad + (headerH - closeSz) / 2,
        outWidth - pad,
        pad + (headerH - closeSz) / 2 + closeSz
    };

    const auto& defs = keyDefinitions();
    m_keyRects.clear();
    m_keyRects.reserve(defs.size());
    const int gridTop = pad + headerH + ScaleByDpi(4, m_layoutDpi);
    for (const auto& k : defs) {
        int x = pad + rowOffsets[k.row] + k.col * (keyW + gap);
        int y = gridTop + k.row * (keyH + gap);
        m_keyRects.push_back(RECT{x, y, x + keyW, y + keyH});
    }
}

void PunctuationKeyboardWindow::show(const RECT& anchorRect,
                                     bool followCursor,
                                     const std::string& themeMode,
                                     const std::string& uiLanguage) {
    if (!m_hwnd) {
        ensureCreated(GetModuleHandleW(nullptr));
    }
    if (!m_hwnd) {
        return;
    }

    m_themeMode = themeMode;
    m_uiLanguage = uiLanguage;
    m_hoverKey = -1;
    m_hoverClose = false;

    POINT probe = followCursor
        ? POINT{anchorRect.left, anchorRect.bottom}
        : POINT{anchorRect.right, anchorRect.top};
    UINT dpi = GetWindowDpiSafe(m_hwnd, probe, true);

    int width = 0;
    int height = 0;
    computeLayout(dpi, width, height);

    POINT pos = {};
    if (followCursor) {
        pos = ClampPopupToMonitorWorkArea(anchorRect, width, height, ScaleByDpi(6, dpi));
    } else {
        HMONITOR mon = MonitorFromPoint(probe, MONITOR_DEFAULTTONEAREST);
        MONITORINFO mi = {};
        mi.cbSize = sizeof(mi);
        RECT work = {0, 0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN)};
        if (mon && GetMonitorInfoW(mon, &mi)) {
            work = mi.rcWork;
        }
        int margin = ScaleByDpi(12, dpi);
        pos.x = (std::max)(static_cast<int>(work.left), static_cast<int>(work.right) - width - margin);
        pos.y = (std::max)(static_cast<int>(work.top), static_cast<int>(work.bottom) - height - ScaleByDpi(54, dpi));
    }

    UiPalette pal = ResolveUiPalette(m_themeMode);
    m_hasNativeDwmBorder = ApplyWin11WindowChrome(m_hwnd, pal.isDark, &pal.border);

    SetWindowPos(m_hwnd, HWND_TOPMOST, pos.x, pos.y, width, height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
    render();
}

void PunctuationKeyboardWindow::hide() {
    if (m_hwnd) {
        if (GetCapture() == m_hwnd) {
            ReleaseCapture();
        }
        if (IsWindowVisible(m_hwnd)) {
            ShowWindow(m_hwnd, SW_HIDE);
        }
    }
    m_mouseDown = false;
    m_dragging = false;
    m_trackingMouseLeave = false;
    m_hoverKey = -1;
    m_hoverClose = false;
}

bool PunctuationKeyboardWindow::isVisible() const {
    return m_hwnd && IsWindowVisible(m_hwnd);
}

void PunctuationKeyboardWindow::configureForRenderAudit(const std::string& themeMode,
                                                        const std::string& uiLanguage,
                                                        UINT dpi,
                                                        int& outWidthPx,
                                                        int& outHeightPx,
                                                        int hoverKey) {
    m_themeMode = themeMode;
    m_uiLanguage = uiLanguage;
    m_hoverKey = hoverKey;
    m_hoverClose = false;
    computeLayout((dpi >= 72) ? dpi : 96, outWidthPx, outHeightPx);
}

void PunctuationKeyboardWindow::renderToTarget(ID2D1RenderTarget* rt,
                                               float widthPx,
                                               float heightPx,
                                               UINT dpi,
                                               bool drawFallbackBorder) {
    if (!rt) {
        return;
    }
    ensureD2DResources();
    if (!m_dwriteFactory) {
        return;
    }

    const UINT effDpi = (dpi >= 72) ? dpi : 96;
    const UiPalette pal = ResolveUiPalette(m_themeMode);
    const int pad = ScaleByDpi(8, effDpi);
    const int headerH = ScaleByDpi(24, effDpi);

    rt->BeginDraw();
    rt->SetDpi(96.0f, 96.0f);
    rt->Clear(pal.background);

    ID2D1SolidColorBrush* brBorder = nullptr;
    ID2D1SolidColorBrush* brKeyBg = nullptr;
    ID2D1SolidColorBrush* brKeyHover = nullptr;
    ID2D1SolidColorBrush* brKeyBorder = nullptr;
    ID2D1SolidColorBrush* brText = nullptr;
    ID2D1SolidColorBrush* brKeyLegend = nullptr;
    ID2D1SolidColorBrush* brSym = nullptr;
    rt->CreateSolidColorBrush(pal.border, &brBorder);
    rt->CreateSolidColorBrush(
        pal.isDark ? D2D1::ColorF(0.22f, 0.22f, 0.25f, 1.0f) : D2D1::ColorF(1.0f, 1.0f, 1.0f, 1.0f),
        &brKeyBg);
    rt->CreateSolidColorBrush(pal.highlightBg, &brKeyHover);
    rt->CreateSolidColorBrush(
        pal.isDark ? D2D1::ColorF(0.36f, 0.36f, 0.42f, 1.0f) : D2D1::ColorF(0.80f, 0.81f, 0.85f, 1.0f),
        &brKeyBorder);
    rt->CreateSolidColorBrush(pal.textPrimary, &brText);
    rt->CreateSolidColorBrush(
        pal.isDark ? D2D1::ColorF(0.45f, 0.85f, 0.56f, 1.0f) : D2D1::ColorF(0.10f, 0.52f, 0.24f, 1.0f),
        &brKeyLegend);
    rt->CreateSolidColorBrush(pal.textPrimary, &brSym);

    IDWriteTextFormat* titleFmt = nullptr;
    IDWriteTextFormat* legendFmt = nullptr;
    IDWriteTextFormat* symFmt = nullptr;
    m_dwriteFactory->CreateTextFormat(
        L"Microsoft JhengHei UI", nullptr, DWRITE_FONT_WEIGHT_SEMI_BOLD, DWRITE_FONT_STYLE_NORMAL,
        DWRITE_FONT_STRETCH_NORMAL, static_cast<float>(ScaleByDpi(12, effDpi)), L"zh-HK", &titleFmt);
    m_dwriteFactory->CreateTextFormat(
        L"Segoe UI", nullptr, DWRITE_FONT_WEIGHT_SEMI_BOLD, DWRITE_FONT_STYLE_NORMAL,
        DWRITE_FONT_STRETCH_NORMAL, static_cast<float>(ScaleByDpi(9, effDpi)), L"en-US", &legendFmt);
    m_dwriteFactory->CreateTextFormat(
        L"Microsoft JhengHei UI", nullptr, DWRITE_FONT_WEIGHT_NORMAL, DWRITE_FONT_STYLE_NORMAL,
        DWRITE_FONT_STRETCH_NORMAL, static_cast<float>(ScaleByDpi(14, effDpi)), L"zh-HK", &symFmt);

    if (titleFmt && brText) {
        titleFmt->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_CENTER);
        titleFmt->SetWordWrapping(DWRITE_WORD_WRAPPING_NO_WRAP);
        std::wstring title = LocalizedKeyboardTitle(m_uiLanguage);
        rt->DrawTextW(
            title.c_str(),
            static_cast<UINT32>(title.size()),
            titleFmt,
            D2D1::RectF(
                static_cast<float>(pad),
                static_cast<float>(pad),
                static_cast<float>(m_closeRect.left - ScaleByDpi(6, effDpi)),
                static_cast<float>(pad + headerH)),
            brText);
    }

    // Close button [x]
    if (m_hoverClose && brKeyHover) {
        rt->FillRoundedRectangle(
            D2D1::RoundedRect(
                D2D1::RectF(
                    static_cast<float>(m_closeRect.left),
                    static_cast<float>(m_closeRect.top),
                    static_cast<float>(m_closeRect.right),
                    static_cast<float>(m_closeRect.bottom)),
                3.0f, 3.0f),
            brKeyHover);
    }
    if (titleFmt && brText) {
        titleFmt->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_CENTER);
        rt->DrawTextW(
            L"\u00D7",
            1,
            titleFmt,
            D2D1::RectF(
                static_cast<float>(m_closeRect.left),
                static_cast<float>(m_closeRect.top),
                static_cast<float>(m_closeRect.right),
                static_cast<float>(m_closeRect.bottom)),
            brText);
    }

    const auto& defs = keyDefinitions();
    const float rad = static_cast<float>(ScaleByDpi(4, effDpi));
    if (symFmt) {
        symFmt->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_CENTER);
        symFmt->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_FAR);
    }

    for (size_t i = 0; i < defs.size() && i < m_keyRects.size(); ++i) {
        const RECT& r = m_keyRects[i];
        D2D1_RECT_F rf = D2D1::RectF(
            static_cast<float>(r.left), static_cast<float>(r.top),
            static_cast<float>(r.right), static_cast<float>(r.bottom));
        bool hovered = (static_cast<int>(i) == m_hoverKey);
        if (hovered && brKeyHover) {
            rt->FillRoundedRectangle(D2D1::RoundedRect(rf, rad, rad), brKeyHover);
        } else if (brKeyBg) {
            rt->FillRoundedRectangle(D2D1::RoundedRect(rf, rad, rad), brKeyBg);
        }
        if (brKeyBorder) {
            rt->DrawRoundedRectangle(
                D2D1::RoundedRect(
                    D2D1::RectF(rf.left + 0.5f, rf.top + 0.5f, rf.right - 0.5f, rf.bottom - 0.5f),
                    rad, rad),
                brKeyBorder,
                1.0f);
        }
        if (legendFmt && brKeyLegend) {
            D2D1_RECT_F legRc = D2D1::RectF(
                rf.left + static_cast<float>(ScaleByDpi(3, effDpi)),
                rf.top + static_cast<float>(ScaleByDpi(1, effDpi)),
                rf.right - static_cast<float>(ScaleByDpi(2, effDpi)),
                rf.top + static_cast<float>(ScaleByDpi(13, effDpi)));
            rt->DrawTextW(
                defs[i].keyLabel,
                static_cast<UINT32>(wcslen(defs[i].keyLabel)),
                legendFmt,
                legRc,
                brKeyLegend);
        }
        if (symFmt && brSym) {
            D2D1_RECT_F symRc = D2D1::RectF(
                rf.left + 1.0f,
                rf.top + static_cast<float>(ScaleByDpi(9, effDpi)),
                rf.right - 1.0f,
                rf.bottom - static_cast<float>(ScaleByDpi(2, effDpi)));
            rt->DrawTextW(
                defs[i].symbol,
                static_cast<UINT32>(wcslen(defs[i].symbol)),
                symFmt,
                symRc,
                brSym);
        }
    }

    if (drawFallbackBorder && brBorder) {
        rt->DrawRoundedRectangle(
            D2D1::RoundedRect(D2D1::RectF(0.5f, 0.5f, widthPx - 0.5f, heightPx - 0.5f), 6.0f, 6.0f),
            brBorder,
            1.0f);
    }

    if (symFmt) symFmt->Release();
    if (legendFmt) legendFmt->Release();
    if (titleFmt) titleFmt->Release();
    if (brSym) brSym->Release();
    if (brKeyLegend) brKeyLegend->Release();
    if (brText) brText->Release();
    if (brKeyBorder) brKeyBorder->Release();
    if (brKeyHover) brKeyHover->Release();
    if (brKeyBg) brKeyBg->Release();
    if (brBorder) brBorder->Release();

    HRESULT hr = rt->EndDraw();
    ID2D1RenderTarget* presenterTarget = m_presenter.target();
    if (rt == presenterTarget && m_forceRecreateTargetOnceForTest) {
        m_forceRecreateTargetOnceForTest = false;
        hr = D2DERR_RECREATE_TARGET;
    }
    if (hr == D2DERR_RECREATE_TARGET && rt == presenterTarget) {
        discardD2DResources();
        m_deviceLostDuringRender = true;
    }
}

void PunctuationKeyboardWindow::render(HDC paintDc) {
    if (!m_hwnd) return;
    ensureD2DResources();
    if (!m_d2dFactory || !m_dwriteFactory) return;
    m_presenter.present(
        m_hwnd,
        paintDc,
        m_d2dFactory,
        m_deviceLostDuringRender,
        [&](ID2D1RenderTarget* rt, float w, float h) {
            renderToTarget(rt, w, h, m_layoutDpi, !m_hasNativeDwmBorder);
        });
}

LRESULT CALLBACK PunctuationKeyboardWindow::WndProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    PunctuationKeyboardWindow* self = nullptr;
    if (msg == WM_NCCREATE) {
        auto* cs = reinterpret_cast<CREATESTRUCTW*>(lp);
        self = reinterpret_cast<PunctuationKeyboardWindow*>(cs->lpCreateParams);
        if (self) {
            if (self->m_hwnd && self->m_hwnd != hwnd && IsWindow(self->m_hwnd)) {
                HWND oldHwnd = self->m_hwnd;
                self->m_hwnd = nullptr;
                SetWindowLongPtrW(oldHwnd, GWLP_USERDATA, 0);
                DestroyWindow(oldHwnd);
            }
            SetWindowLongPtrW(hwnd, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(self));
            self->m_hwnd = hwnd;
        }
    } else {
        self = reinterpret_cast<PunctuationKeyboardWindow*>(GetWindowLongPtrW(hwnd, GWLP_USERDATA));
    }
    if (!self) {
        return DefWindowProcW(hwnd, msg, wp, lp);
    }
    if (self->m_hwnd != hwnd) {
        SetWindowLongPtrW(hwnd, GWLP_USERDATA, 0);
        if (msg != WM_DESTROY && msg != WM_NCDESTROY && IsWindow(hwnd)) {
            ShowWindow(hwnd, SW_HIDE);
            DestroyWindow(hwnd);
        }
        return DefWindowProcW(hwnd, msg, wp, lp);
    }
    return self->handleMessage(hwnd, msg, wp, lp);
}

LRESULT PunctuationKeyboardWindow::handleMessage(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    switch (msg) {
    case WM_MOUSEACTIVATE:
        return MA_NOACTIVATE;
    case WM_POINTERACTIVATE:
        return PA_NOACTIVATE;
    case WM_WINDOWPOSCHANGED:
        NotifyImePopupWindowPosChanged(hwnd, reinterpret_cast<const WINDOWPOS*>(lp));
        return DefWindowProcW(hwnd, msg, wp, lp);
    case WM_ERASEBKGND:
        return 1;
    case WM_PAINT: {
        PAINTSTRUCT ps = {};
        BeginPaint(hwnd, &ps);
        render(ps.hdc);
        EndPaint(hwnd, &ps);
        return 0;
    }
    case WM_PRINTCLIENT: {
        render(reinterpret_cast<HDC>(wp));
        return 0;
    }
    case WM_MOUSEMOVE: {
        POINT pt = {GET_X_LPARAM(lp), GET_Y_LPARAM(lp)};
        if (m_mouseDown) {
            POINT scr = pt;
            ClientToScreen(hwnd, &scr);
            int dx = scr.x - m_dragStartScreen.x;
            int dy = scr.y - m_dragStartScreen.y;
            if (!m_dragging && (std::abs(dx) >= 4 || std::abs(dy) >= 4)) {
                m_dragging = true;
            }
            if (m_dragging) {
                RECT wr = {};
                GetWindowRect(hwnd, &wr);
                int winW = (std::max)(1, static_cast<int>(wr.right - wr.left));
                int winH = (std::max)(1, static_cast<int>(wr.bottom - wr.top));
                HMONITOR mon = MonitorFromPoint(scr, MONITOR_DEFAULTTONEAREST);
                MONITORINFO mi = {};
                mi.cbSize = sizeof(mi);
                RECT work = {0, 0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN)};
                if (mon && GetMonitorInfoW(mon, &mi) &&
                    mi.rcWork.right > mi.rcWork.left && mi.rcWork.bottom > mi.rcWork.top) {
                    work = mi.rcWork;
                }
                int maxX = (std::max)(static_cast<int>(work.left), static_cast<int>(work.right) - winW);
                int maxY = (std::max)(static_cast<int>(work.top), static_cast<int>(work.bottom) - winH);
                int nx = (std::clamp)(static_cast<int>(m_dragWinStart.x) + dx, static_cast<int>(work.left), maxX);
                int ny = (std::clamp)(static_cast<int>(m_dragWinStart.y) + dy, static_cast<int>(work.top), maxY);
                SetWindowPos(
                    hwnd, HWND_TOPMOST,
                    nx, ny,
                    0, 0, SWP_NOACTIVATE | SWP_NOSIZE);
                return 0;
            }
        }
        if (!m_trackingMouseLeave) {
            TRACKMOUSEEVENT tme = {};
            tme.cbSize = sizeof(tme);
            tme.dwFlags = TME_LEAVE;
            tme.hwndTrack = hwnd;
            if (TrackMouseEvent(&tme)) {
                m_trackingMouseLeave = true;
            }
        }
        int nextHover = -1;
        for (size_t i = 0; i < m_keyRects.size(); ++i) {
            if (PtInRect(&m_keyRects[i], pt)) {
                nextHover = static_cast<int>(i);
                break;
            }
        }
        bool nextClose = PtInRect(&m_closeRect, pt) != FALSE;
        if (nextHover != m_hoverKey || nextClose != m_hoverClose) {
            m_hoverKey = nextHover;
            m_hoverClose = nextClose;
            render();
        }
        return 0;
    }
    case WM_MOUSELEAVE:
        m_trackingMouseLeave = false;
        if (m_hoverKey != -1 || m_hoverClose) {
            m_hoverKey = -1;
            m_hoverClose = false;
            render();
        }
        return 0;
    case WM_LBUTTONDOWN: {
        POINT pt = {GET_X_LPARAM(lp), GET_Y_LPARAM(lp)};
        m_mouseDown = true;
        m_dragging = false;
        m_dragStartScreen = pt;
        ClientToScreen(hwnd, &m_dragStartScreen);
        RECT wr = {};
        GetWindowRect(hwnd, &wr);
        m_dragWinStart = POINT{wr.left, wr.top};
        SetCapture(hwnd);
        return 0;
    }
    case WM_LBUTTONUP: {
        const bool hadMouseDown = m_mouseDown;
        bool wasDragging = m_dragging;
        m_mouseDown = false;
        m_dragging = false;
        if (GetCapture() == hwnd) {
            ReleaseCapture();
        }
        if (!hadMouseDown || wasDragging) {
            return 0;
        }
        POINT pt = {GET_X_LPARAM(lp), GET_Y_LPARAM(lp)};
        if (PtInRect(&m_closeRect, pt)) {
            hide();
            if (m_onCloseRequested) {
                m_onCloseRequested();
            }
            return 0;
        }
        const auto& defs = keyDefinitions();
        for (size_t i = 0; i < m_keyRects.size() && i < defs.size(); ++i) {
            if (PtInRect(&m_keyRects[i], pt)) {
                std::wstring sym = defs[i].symbol;
                hide();
                if (m_onSelected) {
                    m_onSelected(sym);
                }
                return 0;
            }
        }
        return 0;
    }
    case WM_CAPTURECHANGED:
        m_mouseDown = false;
        m_dragging = false;
        return 0;
    case WM_DPICHANGED: {
        UINT newDpi = HIWORD(wp);
        if (newDpi >= 72 && newDpi != m_layoutDpi) {
            int width = 0;
            int height = 0;
            computeLayout(newDpi, width, height);
            const auto* suggested = reinterpret_cast<const RECT*>(lp);
            int x = suggested ? suggested->left : 0;
            int y = suggested ? suggested->top : 0;
            SetWindowPos(hwnd, HWND_TOPMOST, x, y, width, height, SWP_NOACTIVATE | SWP_NOZORDER);
            render();
        }
        return 0;
    }
    case WM_NCDESTROY:
        discardD2DResources();
        m_mouseDown = false;
        m_dragging = false;
        m_trackingMouseLeave = false;
        m_hoverKey = -1;
        m_hoverClose = false;
        SetWindowLongPtrW(hwnd, GWLP_USERDATA, 0);
        if (m_hwnd == hwnd) {
            m_hwnd = nullptr;
        }
        return 0;
    default:
        return DefWindowProcW(hwnd, msg, wp, lp);
    }
}

} // namespace KeyKeyWin
