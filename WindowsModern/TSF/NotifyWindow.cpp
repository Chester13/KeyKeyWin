//
// NotifyWindow.cpp
// Non-activating Windows 11 fluent mode-switch toast and reverse-lookup tooltip.
//

#include "NotifyWindow.h"
#include "ThemeHelper.h"

#include <algorithm>
#include <cmath>

namespace KeyKeyWin {

namespace {

constexpr const wchar_t* kNotifyWindowClass = L"KeyKeyWin.TSF.NotifyWindow";
constexpr UINT_PTR kTimerHold = 1;
constexpr UINT_PTR kTimerFade = 2;

bool RegisterNotifyClass(HINSTANCE hInst) {
    WNDCLASSEXW wc = {};
    wc.cbSize = sizeof(wc);
    if (GetClassInfoExW(hInst, kNotifyWindowClass, &wc)) {
        return true;
    }
    wc.cbSize = sizeof(wc);
    wc.style = CS_HREDRAW | CS_VREDRAW;
    wc.lpfnWndProc = DefWindowProcW;
    wc.hInstance = hInst;
    wc.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    wc.lpszClassName = kNotifyWindowClass;
    return RegisterClassExW(&wc) != 0;
}

} // namespace

NotifyWindow::NotifyWindow() = default;

NotifyWindow::~NotifyWindow() {
    destroy();
}

bool NotifyWindow::ensureCreated(HINSTANCE hInst, HWND ownerHwnd) {
    if (m_hwnd && IsWindow(m_hwnd)) {
        if (!NeedsPopupOwnerOrBandRebind(m_hwnd, ownerHwnd)) {
            return true;
        }
        discardD2DResources();
        HWND oldHwnd = m_hwnd;
        m_hwnd = nullptr;
        KillTimer(oldHwnd, kTimerHold);
        KillTimer(oldHwnd, kTimerFade);
        SetWindowLongPtrW(oldHwnd, GWLP_USERDATA, 0);
        DestroyWindow(oldHwnd);
    }
    HINSTANCE effectiveInst = hInst ? hInst : GetModuleHandleW(nullptr);
    if (!RegisterNotifyClass(effectiveInst)) {
        return false;
    }
    m_hwnd = CreateOwnedTopmostPopupWindow(
        WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST | WS_EX_LAYERED,
        kNotifyWindowClass,
        L"",
        WS_POPUP,
        0, 0, 180, 56,
        ownerHwnd, effectiveInst, nullptr);
    if (!m_hwnd) {
        return false;
    }
    SetWindowLongPtrW(m_hwnd, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(this));
    SetWindowLongPtrW(m_hwnd, GWLP_WNDPROC, reinterpret_cast<LONG_PTR>(&NotifyWindow::WndProc));
    SetLayeredWindowAttributes(m_hwnd, 0, 240, LWA_ALPHA);
    return true;
}

void NotifyWindow::destroy() {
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
        KillTimer(hwnd, kTimerHold);
        KillTimer(hwnd, kTimerFade);
        SetWindowLongPtrW(hwnd, GWLP_USERDATA, 0);
        DestroyWindow(hwnd);
    }
}

void NotifyWindow::ensureD2DResources() {
    if (!m_d2dFactory) {
        m_d2dFactory = AcquireSharedD2DFactory();
    }
    if (!m_dwriteFactory) {
        m_dwriteFactory = AcquireSharedDWriteFactory();
    }
    if (m_d2dFactory && m_hwnd && !m_renderTarget) {
        RECT rc = {};
        GetClientRect(m_hwnd, &rc);
        D2D1_SIZE_U sz = D2D1::SizeU(static_cast<UINT32>((std::max)(1L, rc.right - rc.left)),
                                     static_cast<UINT32>((std::max)(1L, rc.bottom - rc.top)));
        if (SUCCEEDED(m_d2dFactory->CreateHwndRenderTarget(
                D2D1::RenderTargetProperties(
                    D2D1_RENDER_TARGET_TYPE_DEFAULT,
                    D2D1::PixelFormat(),
                    96.0f,
                    96.0f),
                D2D1::HwndRenderTargetProperties(m_hwnd, sz),
                &m_renderTarget)) && m_renderTarget) {
            m_renderTarget->SetDpi(96.0f, 96.0f);
        }
    }
}

bool NotifyWindow::getRenderTargetDpi(float& dpiX, float& dpiY) const {
    if (!m_renderTarget) {
        return false;
    }
    m_renderTarget->GetDpi(&dpiX, &dpiY);
    return true;
}

void NotifyWindow::discardD2DResources() {
    if (m_renderTarget) {
        m_renderTarget->Release();
        m_renderTarget = nullptr;
    }
}

void NotifyWindow::computeToastSize(UINT dpi, int& outWidthPx, int& outHeightPx) {
    m_layoutDpi = dpi;
    float scale = static_cast<float>(dpi) / 96.0f;
    ensureD2DResources();

    const float titleFontDip = 12.0f * scale;
    const float bodyFontDip = 14.5f * scale;
    float maxTextW = 400.0f * scale;
    float measuredTitleW = 0.0f;
    float measuredTitleH = m_title.empty() ? 0.0f : (18.0f * scale);
    float measuredBodyW = 0.0f;
    float measuredBodyH = m_message.empty() ? 0.0f : (22.0f * scale);

    if (m_dwriteFactory) {
        if (!m_title.empty()) {
            IDWriteTextFormat* titleFmt = nullptr;
            if (SUCCEEDED(m_dwriteFactory->CreateTextFormat(
                    L"Microsoft JhengHei UI", nullptr, DWRITE_FONT_WEIGHT_SEMI_BOLD,
                    DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL,
                    titleFontDip, L"zh-HK", &titleFmt)) && titleFmt) {
                titleFmt->SetWordWrapping(DWRITE_WORD_WRAPPING_NO_WRAP);
                IDWriteTextLayout* layout = nullptr;
                if (SUCCEEDED(m_dwriteFactory->CreateTextLayout(
                        m_title.c_str(), static_cast<UINT32>(m_title.size()), titleFmt,
                        maxTextW, 120.0f * scale, &layout)) && layout) {
                    DWRITE_TEXT_METRICS tm = {};
                    if (SUCCEEDED(layout->GetMetrics(&tm))) {
                        measuredTitleW = tm.widthIncludingTrailingWhitespace;
                        measuredTitleH = (std::max)(16.0f * scale, tm.height + 2.0f * scale);
                    }
                    layout->Release();
                }
                titleFmt->Release();
            }
        }
        if (!m_message.empty()) {
            IDWriteTextFormat* bodyFmt = nullptr;
            if (SUCCEEDED(m_dwriteFactory->CreateTextFormat(
                    L"Microsoft JhengHei UI", nullptr, DWRITE_FONT_WEIGHT_NORMAL,
                    DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL,
                    bodyFontDip, L"zh-HK", &bodyFmt)) && bodyFmt) {
                bodyFmt->SetWordWrapping(DWRITE_WORD_WRAPPING_WRAP);
                IDWriteTextLayout* layout = nullptr;
                if (SUCCEEDED(m_dwriteFactory->CreateTextLayout(
                        m_message.c_str(), static_cast<UINT32>(m_message.size()), bodyFmt,
                        maxTextW, 320.0f * scale, &layout)) && layout) {
                    DWRITE_TEXT_METRICS bm = {};
                    if (SUCCEEDED(layout->GetMetrics(&bm))) {
                        measuredBodyW = bm.widthIncludingTrailingWhitespace;
                        measuredBodyH = (std::max)(22.0f * scale, bm.height + 2.0f * scale);
                    }
                    layout->Release();
                }
                bodyFmt->Release();
            }
        }
    } else {
        int maxChars = static_cast<int>((std::max)(m_title.size(), m_message.size()));
        measuredBodyW = static_cast<float>(ScaleByDpi((std::min)(400, 64 + maxChars * 15), dpi));
    }

    outWidthPx = (std::clamp)(
        static_cast<int>(std::ceil((std::max)(measuredTitleW, measuredBodyW) + 28.0f * scale)),
        ScaleByDpi(m_title.empty() ? 84 : 140, dpi),
        ScaleByDpi(428, dpi));
    float verticalGap = (!m_title.empty() && !m_message.empty()) ? (4.0f * scale) : 0.0f;
    int minHeight = ScaleByDpi(m_title.empty() ? 34 : 56, dpi);
    outHeightPx = (std::max)(minHeight, static_cast<int>(std::ceil(measuredTitleH + verticalGap + measuredBodyH + 14.0f * scale)));
}

void NotifyWindow::configureForRenderAudit(const std::wstring& title,
                                           const std::wstring& message,
                                           const std::string& themeMode,
                                           UINT dpi,
                                           int& outWidthPx,
                                           int& outHeightPx) {
    m_title = title;
    m_message = message;
    m_themeMode = themeMode;
    m_alpha = 242;
    m_phase = 0;
    computeToastSize(dpi, outWidthPx, outHeightPx);
}

void NotifyWindow::showToast(const std::wstring& title,
                             const std::wstring& message,
                             const RECT& anchorRect,
                             bool nearCaret,
                             const std::string& themeMode) {
    if (!m_hwnd || (title.empty() && message.empty())) {
        return;
    }
    m_title = title;
    m_message = message;
    m_themeMode = themeMode;
    m_alpha = 242;
    m_phase = 0;

    UINT dpi = GetWindowDpiSafe(m_hwnd, POINT{anchorRect.left, anchorRect.bottom}, true);
    int width = 0, height = 0;
    computeToastSize(dpi, width, height);

    POINT pos = {};
    if (nearCaret) {
        pos = ClampPopupToMonitorWorkArea(anchorRect, width, height, ScaleByDpi(8, dpi));
    } else {
        HMONITOR mon = MonitorFromPoint(POINT{anchorRect.left, anchorRect.bottom}, MONITOR_DEFAULTTONEAREST);
        MONITORINFO mi = {};
        mi.cbSize = sizeof(mi);
        RECT work = {0, 0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN)};
        if (mon && GetMonitorInfoW(mon, &mi)) {
            work = mi.rcWork;
        }
        int margin = ScaleByDpi(16, dpi);
        pos.x = work.right - width - margin;
        pos.y = work.top + margin;
    }

    UiPalette pal = ResolveUiPalette(m_themeMode);
    m_hasNativeDwmBorder = ApplyWin11WindowChrome(m_hwnd, pal.isDark, &pal.border);
    SetLayeredWindowAttributes(m_hwnd, 0, m_alpha, LWA_ALPHA);
    SetWindowPos(m_hwnd, HWND_TOPMOST, pos.x, pos.y, width, height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
    if (m_renderTarget) {
        HRESULT hrResize = m_renderTarget->Resize(D2D1::SizeU(
            static_cast<UINT32>((std::max)(1, width)),
            static_cast<UINT32>((std::max)(1, height))));
        if (hrResize == D2DERR_RECREATE_TARGET) {
            discardD2DResources();
        }
    }
    InvalidateRect(m_hwnd, nullptr, FALSE);
    UpdateWindow(m_hwnd);

    KillTimer(m_hwnd, kTimerHold);
    KillTimer(m_hwnd, kTimerFade);
    SetTimer(m_hwnd, kTimerHold, 750, nullptr);
}

void NotifyWindow::hide() {
    if (!m_hwnd) {
        return;
    }
    KillTimer(m_hwnd, kTimerHold);
    KillTimer(m_hwnd, kTimerFade);
    ShowWindow(m_hwnd, SW_HIDE);
}

bool NotifyWindow::isVisible() const {
    return m_hwnd && IsWindowVisible(m_hwnd) != FALSE;
}

LRESULT CALLBACK NotifyWindow::WndProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    auto* self = reinterpret_cast<NotifyWindow*>(GetWindowLongPtrW(hwnd, GWLP_USERDATA));
    if (self) {
        return self->handleMessage(msg, wp, lp);
    }
    return DefWindowProcW(hwnd, msg, wp, lp);
}

LRESULT NotifyWindow::handleMessage(UINT msg, WPARAM wp, LPARAM lp) {
    switch (msg) {
        case WM_MOUSEACTIVATE:
            return MA_NOACTIVATE;
        case WM_POINTERACTIVATE:
            return PA_NOACTIVATE;
        case WM_WINDOWPOSCHANGED:
            NotifyImePopupWindowPosChanged(m_hwnd, reinterpret_cast<const WINDOWPOS*>(lp));
            return DefWindowProcW(m_hwnd, msg, wp, lp);
        case WM_ERASEBKGND:
            return 1;
        case WM_PAINT: {
            PAINTSTRUCT ps = {};
            BeginPaint(m_hwnd, &ps);
            render();
            EndPaint(m_hwnd, &ps);
            return 0;
        }
        case WM_DPICHANGED: {
            UINT newDpi = HIWORD(wp);
            if (newDpi >= 72 && newDpi != m_layoutDpi) {
                int w = 0, h = 0;
                computeToastSize(newDpi, w, h);
                RECT curRc = {};
                GetWindowRect(m_hwnd, &curRc);
                const RECT* suggested = reinterpret_cast<const RECT*>(lp);
                int x = suggested ? suggested->left : curRc.left;
                int y = suggested ? suggested->top : curRc.top;
                SetWindowPos(m_hwnd, HWND_TOPMOST, x, y, w, h, SWP_NOACTIVATE | SWP_NOZORDER);
                if (m_renderTarget) {
                    HRESULT hrResize = m_renderTarget->Resize(D2D1::SizeU(
                        static_cast<UINT32>((std::max)(1, w)),
                        static_cast<UINT32>((std::max)(1, h))));
                    if (hrResize == D2DERR_RECREATE_TARGET) {
                        discardD2DResources();
                    }
                }
                InvalidateRect(m_hwnd, nullptr, FALSE);
            }
            return 0;
        }
        case WM_NCDESTROY:
            KillTimer(m_hwnd, kTimerHold);
            KillTimer(m_hwnd, kTimerFade);
            discardD2DResources();
            SetWindowLongPtrW(m_hwnd, GWLP_USERDATA, 0);
            m_hwnd = nullptr;
            return 0;
        case WM_TIMER:
            if (wp == kTimerHold) {
                KillTimer(m_hwnd, kTimerHold);
                m_phase = 1;
                SetTimer(m_hwnd, kTimerFade, 40, nullptr);
            } else if (wp == kTimerFade) {
                if (m_alpha <= 36) {
                    hide();
                } else {
                    m_alpha = static_cast<BYTE>(m_alpha - 36);
                    SetLayeredWindowAttributes(m_hwnd, 0, m_alpha, LWA_ALPHA);
                }
            }
            return 0;
        default:
            return DefWindowProcW(m_hwnd, msg, wp, lp);
    }
}

void NotifyWindow::render() {
    ensureD2DResources();
    if (!m_renderTarget || !m_dwriteFactory) {
        return;
    }
    RECT rc = {};
    GetClientRect(m_hwnd, &rc);
    float w = static_cast<float>(rc.right - rc.left);
    float h = static_cast<float>(rc.bottom - rc.top);
    UINT dpi = (m_layoutDpi >= 72) ? m_layoutDpi : GetWindowDpiSafe(m_hwnd);
    m_deviceLostDuringRender = false;
    renderToTarget(m_renderTarget, w, h, dpi, !m_hasNativeDwmBorder);
    if (m_deviceLostDuringRender) {
        m_deviceLostDuringRender = false;
        ensureD2DResources();
        if (m_renderTarget) {
            renderToTarget(m_renderTarget, w, h, dpi, !m_hasNativeDwmBorder);
        }
    }
}

void NotifyWindow::renderToTarget(ID2D1RenderTarget* rt,
                                  float w,
                                  float h,
                                  UINT dpi,
                                  bool drawFallbackBorder) {
    ensureD2DResources();
    if (!rt || !m_dwriteFactory) {
        return;
    }
    float scale = static_cast<float>(dpi) / 96.0f;

    UiPalette pal = ResolveUiPalette(m_themeMode);
    rt->BeginDraw();
    rt->Clear(pal.background);

    ID2D1SolidColorBrush* borderBrush = nullptr;
    ID2D1SolidColorBrush* primaryBrush = nullptr;
    ID2D1SolidColorBrush* secondaryBrush = nullptr;
    rt->CreateSolidColorBrush(pal.border, &borderBrush);
    rt->CreateSolidColorBrush(pal.textPrimary, &primaryBrush);
    rt->CreateSolidColorBrush(pal.textSecondary, &secondaryBrush);

    if (borderBrush && drawFallbackBorder) {
        rt->DrawRoundedRectangle(
            D2D1::RoundedRect(D2D1::RectF(0.5f, 0.5f, w - 0.5f, h - 0.5f), 6.0f * scale, 6.0f * scale),
            borderBrush, 1.0f);
    }

    float padX = 14.0f * scale;
    if (!m_title.empty() && secondaryBrush) {
        IDWriteTextFormat* titleFmt = nullptr;
        if (SUCCEEDED(m_dwriteFactory->CreateTextFormat(
                L"Microsoft JhengHei UI", nullptr, DWRITE_FONT_WEIGHT_SEMI_BOLD,
                DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL,
                12.0f * scale, L"zh-HK", &titleFmt)) && titleFmt) {
            titleFmt->SetWordWrapping(DWRITE_WORD_WRAPPING_NO_WRAP);
            titleFmt->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_CENTER);
            IDWriteInlineObject* ellipsis = nullptr;
            DWRITE_TRIMMING trimming = {DWRITE_TRIMMING_GRANULARITY_CHARACTER, 0, 0};
            if (SUCCEEDED(m_dwriteFactory->CreateEllipsisTrimmingSign(titleFmt, &ellipsis)) && ellipsis) {
                titleFmt->SetTrimming(&trimming, ellipsis);
                ellipsis->Release();
            } else {
                titleFmt->SetTrimming(&trimming, nullptr);
            }
            D2D1_RECT_F tr = D2D1::RectF(padX, 6.0f * scale, w - padX, 24.0f * scale);
            rt->DrawTextW(m_title.c_str(), static_cast<UINT32>(m_title.size()), titleFmt, tr, secondaryBrush);
            titleFmt->Release();
        }
    }

    if (!m_message.empty() && primaryBrush) {
        IDWriteTextFormat* bodyFmt = nullptr;
        if (SUCCEEDED(m_dwriteFactory->CreateTextFormat(
                L"Microsoft JhengHei UI", nullptr, DWRITE_FONT_WEIGHT_NORMAL,
                DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL,
                14.5f * scale, L"zh-HK", &bodyFmt)) && bodyFmt) {
            bodyFmt->SetWordWrapping(DWRITE_WORD_WRAPPING_WRAP);
            if (m_title.empty()) {
                bodyFmt->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_CENTER);
                bodyFmt->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_CENTER);
            }
            float topY = m_title.empty() ? (4.0f * scale) : (26.0f * scale);
            D2D1_RECT_F br = D2D1::RectF(padX, topY, w - padX, h - 4.0f * scale);
            rt->DrawTextW(m_message.c_str(), static_cast<UINT32>(m_message.size()), bodyFmt, br, primaryBrush);
            bodyFmt->Release();
        }
    }

    if (borderBrush) borderBrush->Release();
    if (primaryBrush) primaryBrush->Release();
    if (secondaryBrush) secondaryBrush->Release();

    HRESULT hr = rt->EndDraw();
    if (rt == m_renderTarget && m_forceRecreateTargetOnceForTest) {
        m_forceRecreateTargetOnceForTest = false;
        hr = D2DERR_RECREATE_TARGET;
    }
    if (hr == D2DERR_RECREATE_TARGET && rt == m_renderTarget) {
        discardD2DResources();
        m_deviceLostDuringRender = true;
    }
}

} // namespace KeyKeyWin
