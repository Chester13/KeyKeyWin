//
// InputBufferWindow.cpp
// Per-Monitor DPI V2 Direct2D/DirectWrite floating reading & composition buffer (`BIInputBufferForm` parity).
//

#include "InputBufferWindow.h"
#include "ThemeHelper.h"

#include <algorithm>
#include <cmath>

namespace KeyKeyWin {

namespace {

float HitTestLayoutOffset(IDWriteTextLayout* layout,
                          const DWRITE_TEXT_METRICS& tm,
                          size_t textLen,
                          size_t index) {
    if (!layout || textLen == 0 || index == 0) {
        return 0.0f;
    }
    if (index >= textLen) {
        return tm.widthIncludingTrailingWhitespace;
    }
    float x = 0.0f;
    float y = 0.0f;
    DWRITE_HIT_TEST_METRICS htm = {};
    if (SUCCEEDED(layout->HitTestTextPosition(
            static_cast<UINT32>(index), FALSE, &x, &y, &htm))) {
        return x;
    }
    return 0.0f;
}

} // namespace

InputBufferWindow::InputBufferWindow() = default;

InputBufferWindow::~InputBufferWindow() {
    destroy();
}

bool InputBufferWindow::ensureCreated(HINSTANCE hInst, HWND ownerHwnd) {
    if (m_hwnd && IsWindow(m_hwnd)) {
        if (!NeedsPopupOwnerOrBandRebind(m_hwnd, ownerHwnd)) {
            return true;
        }
        discardD2DResources();
        HWND oldHwnd = m_hwnd;
        m_hwnd = nullptr;
        SetWindowLongPtrW(oldHwnd, GWLP_USERDATA, 0);
        DestroyWindow(oldHwnd);
    }
    if (!hInst) {
        hInst = GetModuleHandleW(nullptr);
    }

    WNDCLASSEXW wc = {};
    wc.cbSize = sizeof(wc);
    if (!GetClassInfoExW(hInst, kWindowClassName, &wc)) {
        wc.cbSize = sizeof(wc);
        wc.style = CS_HREDRAW | CS_VREDRAW | CS_DROPSHADOW;
        wc.lpfnWndProc = &InputBufferWindow::WndProc;
        wc.hInstance = hInst;
        wc.hCursor = LoadCursorW(nullptr, IDC_ARROW);
        wc.lpszClassName = kWindowClassName;
        if (!RegisterClassExW(&wc) && GetLastError() != ERROR_CLASS_ALREADY_EXISTS) {
            return false;
        }
    }

    m_hwnd = CreateOwnedTopmostPopupWindow(
        WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE,
        kWindowClassName,
        L"",
        WS_POPUP,
        0, 0, 1, 1,
        ownerHwnd, hInst, this);
    return m_hwnd != nullptr;
}

void InputBufferWindow::destroy() {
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
        DestroyWindow(hwnd);
    }
}

void InputBufferWindow::ensureD2DResources() {
    if (!m_d2dFactory) {
        m_d2dFactory = AcquireSharedD2DFactory();
    }
    if (!m_dwriteFactory) {
        m_dwriteFactory = AcquireSharedDWriteFactory();
    }
    if (!m_renderTarget && m_d2dFactory && m_hwnd) {
        RECT rc = {};
        GetClientRect(m_hwnd, &rc);
        D2D1_SIZE_U sz = D2D1::SizeU(
            static_cast<UINT32>((std::max)(1L, rc.right - rc.left)),
            static_cast<UINT32>((std::max)(1L, rc.bottom - rc.top)));
        D2D1_RENDER_TARGET_PROPERTIES props = D2D1::RenderTargetProperties();
        props.dpiX = 96.0f;
        props.dpiY = 96.0f;
        m_d2dFactory->CreateHwndRenderTarget(
            props,
            D2D1::HwndRenderTargetProperties(m_hwnd, sz),
            &m_renderTarget);
    }
}

void InputBufferWindow::discardD2DResources() {
    if (m_renderTarget) {
        m_renderTarget->Release();
        m_renderTarget = nullptr;
    }
}

void InputBufferWindow::computeLayout(UINT dpi, int& outWidth, int& outHeight) {
    m_layoutDpi = (dpi >= 72) ? dpi : 96;
    ensureD2DResources();

    const int padX = ScaleByDpi(8, m_layoutDpi);
    const int padY = ScaleByDpi(5, m_layoutDpi);
    m_cursorWidthPx = (std::max)(2, ScaleByDpi(3, m_layoutDpi));
    const int fontPt = (std::clamp)(m_data.fontSizePt, 12, 28);
    const float fontPx = static_cast<float>(fontPt) * (static_cast<float>(m_layoutDpi) / 72.0f);

    float textWidth = 0.0f;
    float textHeight = fontPx * 1.25f;
    float cursorOffset = 0.0f;

    if (m_dwriteFactory && !m_data.composingText.empty()) {
        IDWriteTextFormat* textFmt = nullptr;
        if (SUCCEEDED(m_dwriteFactory->CreateTextFormat(
                L"Microsoft JhengHei UI",
                nullptr,
                DWRITE_FONT_WEIGHT_NORMAL,
                DWRITE_FONT_STYLE_NORMAL,
                DWRITE_FONT_STRETCH_NORMAL,
                fontPx,
                L"zh-HK",
                &textFmt)) && textFmt) {
            textFmt->SetWordWrapping(DWRITE_WORD_WRAPPING_NO_WRAP);
            IDWriteTextLayout* layout = nullptr;
            if (SUCCEEDED(m_dwriteFactory->CreateTextLayout(
                    m_data.composingText.c_str(),
                    static_cast<UINT32>(m_data.composingText.size()),
                    textFmt,
                    4096.0f,
                    256.0f,
                    &layout)) && layout) {
                DWRITE_TEXT_METRICS tm = {};
                if (SUCCEEDED(layout->GetMetrics(&tm))) {
                    textWidth = tm.widthIncludingTrailingWhitespace;
                    textHeight = (std::max)(textHeight, tm.height);
                    cursorOffset = HitTestLayoutOffset(
                        layout, tm, m_data.composingText.size(), m_data.cursorIndex);
                }
                layout->Release();
            }
            textFmt->Release();
        }
    }

    m_cursorXClientPx = padX + static_cast<int>(std::ceil(cursorOffset));
    outWidth = (std::max)(ScaleByDpi(44, m_layoutDpi),
                          padX * 2 + static_cast<int>(std::ceil(textWidth)) + m_cursorWidthPx + ScaleByDpi(4, m_layoutDpi));
    outHeight = (std::max)(ScaleByDpi(28, m_layoutDpi),
                           padY * 2 + static_cast<int>(std::ceil(textHeight)) + ScaleByDpi(3, m_layoutDpi));
    m_windowWidthPx = outWidth;
    m_windowHeightPx = outHeight;
}

void InputBufferWindow::updateAndShow(const InputBufferWindowData& data, const RECT& anchorCaretRect) {
    if (data.composingText.empty()) {
        hide();
        return;
    }
    if (!m_hwnd) {
        ensureCreated(GetModuleHandleW(nullptr));
    }
    if (!m_hwnd) {
        return;
    }

    m_data = data;
    UINT dpi = GetWindowDpiSafe(m_hwnd, POINT{anchorCaretRect.left, anchorCaretRect.bottom}, true);

    int width = 0;
    int height = 0;
    computeLayout(dpi, width, height);

    // Position the reading card right at the caret so CandidateWindow sits flush beneath its purple cursor.
    POINT anchorPt = {anchorCaretRect.left, anchorCaretRect.top};
    HMONITOR mon = MonitorFromPoint(anchorPt, MONITOR_DEFAULTTONEAREST);
    MONITORINFO mi = {};
    mi.cbSize = sizeof(mi);
    RECT work = {0, 0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN)};
    if (mon && GetMonitorInfoW(mon, &mi)) {
        work = mi.rcWork;
    }

    // Wave 3 B-21: Cap long preedit cards to the active monitor work area width so the floating buffer
    // never overflows off-screen, and keep the purple cursor anchor within the card bounds.
    const int maxWorkWidth = (std::max)(
        ScaleByDpi(120, dpi),
        static_cast<int>(work.right - work.left) - ScaleByDpi(16, dpi));
    if (width > maxWorkWidth) {
        width = maxWorkWidth;
        m_windowWidthPx = width;
        const int padX = ScaleByDpi(8, dpi);
        const int maxCursorX = (std::max)(padX, width - padX - m_cursorWidthPx);
        m_cursorXClientPx = (std::clamp)(m_cursorXClientPx, padX, maxCursorX);
    }

    int x = anchorCaretRect.left;
    int y = anchorCaretRect.top;
    if (x + width > work.right) {
        x = (std::max)(static_cast<int>(work.left), static_cast<int>(work.right) - width);
    }
    if (x < work.left) {
        x = work.left;
    }
    if (y + height > work.bottom) {
        y = (std::max)(static_cast<int>(work.top), static_cast<int>(work.bottom) - height);
    }
    if (y < work.top) {
        y = work.top;
    }

    m_windowX = x;
    m_windowY = y;

    UiPalette pal = ResolveUiPalette(m_data.themeMode);
    const bool lightCard = (!pal.isDark || m_data.themeMode == "Classic");
    const D2D1_COLOR_F cardBorder = lightCard
        ? D2D1::ColorF(0.62f, 0.62f, 0.68f, 1.0f)
        : pal.border;
    m_hasNativeDwmBorder = ApplyWin11WindowChrome(m_hwnd, !lightCard, &cardBorder);

    SetWindowPos(m_hwnd, HWND_TOPMOST, x, y, width, height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
    if (m_renderTarget) {
        HRESULT hrResize = m_renderTarget->Resize(D2D1::SizeU(
            static_cast<UINT32>((std::max)(1, width)),
            static_cast<UINT32>((std::max)(1, height))));
        if (hrResize == D2DERR_RECREATE_TARGET) {
            discardD2DResources();
        }
    }
    render();
}

void InputBufferWindow::hide() {
    if (m_hwnd && IsWindowVisible(m_hwnd)) {
        ShowWindow(m_hwnd, SW_HIDE);
    }
}

bool InputBufferWindow::isVisible() const {
    return m_hwnd && IsWindowVisible(m_hwnd);
}

RECT InputBufferWindow::cursorAnchorRect() const {
    RECT rc = {};
    if (m_hwnd && IsWindowVisible(m_hwnd)) {
        RECT winRc = {};
        if (GetWindowRect(m_hwnd, &winRc)) {
            rc.left = winRc.left + m_cursorXClientPx;
            rc.top = winRc.top;
            rc.right = rc.left + m_cursorWidthPx;
            rc.bottom = winRc.bottom;
            return rc;
        }
    }
    rc.left = m_windowX + m_cursorXClientPx;
    rc.top = m_windowY;
    rc.right = rc.left + m_cursorWidthPx;
    rc.bottom = m_windowY + m_windowHeightPx;
    return rc;
}

void InputBufferWindow::configureForRenderAudit(const InputBufferWindowData& data,
                                                UINT dpi,
                                                int& outWidthPx,
                                                int& outHeightPx) {
    m_data = data;
    computeLayout((dpi >= 72) ? dpi : 96, outWidthPx, outHeightPx);
}

void InputBufferWindow::renderToTarget(ID2D1RenderTarget* rt,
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
    const UiPalette pal = ResolveUiPalette(m_data.themeMode);
    const int padX = ScaleByDpi(8, effDpi);
    const int padY = ScaleByDpi(5, effDpi);
    const int cursorW = (std::max)(2, ScaleByDpi(3, effDpi));
    const int fontPt = (std::clamp)(m_data.fontSizePt, 12, 28);
    const float fontPx = static_cast<float>(fontPt) * (static_cast<float>(effDpi) / 72.0f);

    // Classic KeyKey BIInputBufferForm uses crisp light surface in Light/Classic modes for instant legibility
    // of DarkRed radicals and purple vertical block cursor; Dark mode uses harmonious Fluent dark card.
    const bool lightCard = (!pal.isDark || m_data.themeMode == "Classic");
    const D2D1_COLOR_F bgCol = lightCard
        ? D2D1::ColorF(0.985f, 0.985f, 0.992f, 1.0f)
        : pal.background;
    const D2D1_COLOR_F borderCol = lightCard
        ? D2D1::ColorF(0.62f, 0.62f, 0.68f, 1.0f)
        : pal.border;
    const D2D1_COLOR_F primaryCol = lightCard
        ? D2D1::ColorF(0.10f, 0.10f, 0.13f, 1.0f)
        : pal.textPrimary;
    const D2D1_COLOR_F readingCol = lightCard
        ? D2D1::ColorF(0.545f, 0.00f, 0.00f, 1.0f) // Classic DarkRed #8B0000
        : D2D1::ColorF(1.00f, 0.48f, 0.48f, 1.0f);
    const D2D1_COLOR_F cursorCol = D2D1::ColorF(0.45f, 0.20f, 0.72f, 1.0f); // Classic KeyKey purple cursor

    rt->BeginDraw();
    rt->SetDpi(96.0f, 96.0f);
    rt->Clear(bgCol);

    ID2D1SolidColorBrush* brBorder = nullptr;
    ID2D1SolidColorBrush* brPrimary = nullptr;
    ID2D1SolidColorBrush* brReading = nullptr;
    ID2D1SolidColorBrush* brCursor = nullptr;
    rt->CreateSolidColorBrush(borderCol, &brBorder);
    rt->CreateSolidColorBrush(primaryCol, &brPrimary);
    rt->CreateSolidColorBrush(readingCol, &brReading);
    rt->CreateSolidColorBrush(cursorCol, &brCursor);

    IDWriteTextFormat* textFmt = nullptr;
    m_dwriteFactory->CreateTextFormat(
        L"Microsoft JhengHei UI",
        nullptr,
        DWRITE_FONT_WEIGHT_NORMAL,
        DWRITE_FONT_STYLE_NORMAL,
        DWRITE_FONT_STRETCH_NORMAL,
        fontPx,
        L"zh-HK",
        &textFmt);

    if (textFmt && brPrimary && brReading && !m_data.composingText.empty()) {
        textFmt->SetWordWrapping(DWRITE_WORD_WRAPPING_NO_WRAP);
        IDWriteTextLayout* layout = nullptr;
        if (SUCCEEDED(m_dwriteFactory->CreateTextLayout(
                m_data.composingText.c_str(),
                static_cast<UINT32>(m_data.composingText.size()),
                textFmt,
                (std::max)(1.0f, widthPx - static_cast<float>(padX * 2)),
                (std::max)(1.0f, heightPx - static_cast<float>(padY * 2)),
                &layout)) && layout) {
            // Color the uncommitted reading radical span in DarkRed.
            size_t rStart = (std::min)(m_data.readingRangeUtf16.first, m_data.composingText.size());
            size_t rLen = (std::min)(m_data.readingRangeUtf16.second, m_data.composingText.size() - rStart);
            if (rLen > 0) {
                DWRITE_TEXT_RANGE rng = {
                    static_cast<UINT32>(rStart),
                    static_cast<UINT32>(rLen)
                };
                layout->SetDrawingEffect(brReading, rng);
            }

            DWRITE_TEXT_METRICS tm = {};
            layout->GetMetrics(&tm);
            float textY = (std::max)(static_cast<float>(padY - 1), (heightPx - tm.height) * 0.5f - 1.0f);
            rt->DrawTextLayout(D2D1::Point2F(static_cast<float>(padX), textY), layout, brPrimary);

            // Draw crisp solid underlines for active clause / reading highlight ranges.
            float underlineY = (std::min)(heightPx - 3.0f, textY + tm.height + 1.0f);
            for (const auto& span : m_data.solidHighlightRanges) {
                if (span.second == 0 || span.first >= m_data.composingText.size()) {
                    continue;
                }
                size_t s0 = span.first;
                size_t s1 = (std::min)(m_data.composingText.size(), span.first + span.second);
                float x0 = static_cast<float>(padX) + HitTestLayoutOffset(layout, tm, m_data.composingText.size(), s0);
                float x1 = static_cast<float>(padX) + HitTestLayoutOffset(layout, tm, m_data.composingText.size(), s1);
                if (x1 > x0 + 1.0f) {
                    bool isReadingSpan = (rLen > 0 && s0 >= rStart && s1 <= rStart + rLen);
                    rt->DrawLine(
                        D2D1::Point2F(x0, underlineY),
                        D2D1::Point2F(x1, underlineY),
                        isReadingSpan ? brReading : brPrimary,
                        static_cast<float>((std::max)(1, ScaleByDpi(1, effDpi))));
                }
            }

            // Draw vertical KeyKey purple block cursor at `cursorIndex`.
            float rawCx = static_cast<float>(padX) + HitTestLayoutOffset(
                layout, tm, m_data.composingText.size(), m_data.cursorIndex) + 1.0f;
            float maxCx = (std::max)(static_cast<float>(padX), widthPx - static_cast<float>(padX + cursorW));
            float cx = (std::min)(rawCx, maxCx);
            if (brCursor) {
                float curTop = static_cast<float>((std::max)(3, padY - 1));
                float curBot = heightPx - static_cast<float>((std::max)(3, padY - 1));
                rt->FillRoundedRectangle(
                    D2D1::RoundedRect(
                        D2D1::RectF(cx, curTop, cx + static_cast<float>(cursorW), curBot),
                        1.0f, 1.0f),
                    brCursor);
            }
            layout->Release();
        }
    }

    if (drawFallbackBorder && brBorder) {
        rt->DrawRoundedRectangle(
            D2D1::RoundedRect(D2D1::RectF(0.5f, 0.5f, widthPx - 0.5f, heightPx - 0.5f), 4.0f, 4.0f),
            brBorder,
            1.0f);
    }

    if (textFmt) textFmt->Release();
    if (brCursor) brCursor->Release();
    if (brReading) brReading->Release();
    if (brPrimary) brPrimary->Release();
    if (brBorder) brBorder->Release();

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

void InputBufferWindow::render() {
    if (!m_hwnd) {
        return;
    }
    ensureD2DResources();
    if (!m_renderTarget) {
        return;
    }
    RECT rc = {};
    GetClientRect(m_hwnd, &rc);
    float w = static_cast<float>((std::max)(1L, rc.right - rc.left));
    float h = static_cast<float>((std::max)(1L, rc.bottom - rc.top));
    m_deviceLostDuringRender = false;
    renderToTarget(m_renderTarget, w, h, m_layoutDpi, !m_hasNativeDwmBorder);
    if (m_deviceLostDuringRender) {
        m_deviceLostDuringRender = false;
        ensureD2DResources();
        if (m_renderTarget) {
            renderToTarget(m_renderTarget, w, h, m_layoutDpi, !m_hasNativeDwmBorder);
        }
    }
}

LRESULT CALLBACK InputBufferWindow::WndProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    InputBufferWindow* self = nullptr;
    if (msg == WM_NCCREATE) {
        auto* cs = reinterpret_cast<CREATESTRUCTW*>(lp);
        self = reinterpret_cast<InputBufferWindow*>(cs->lpCreateParams);
        SetWindowLongPtrW(hwnd, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(self));
        self->m_hwnd = hwnd;
    } else {
        self = reinterpret_cast<InputBufferWindow*>(GetWindowLongPtrW(hwnd, GWLP_USERDATA));
    }
    if (self) {
        return self->handleMessage(msg, wp, lp);
    }
    return DefWindowProcW(hwnd, msg, wp, lp);
}

LRESULT InputBufferWindow::handleMessage(UINT msg, WPARAM wp, LPARAM lp) {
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
            int width = 0;
            int height = 0;
            computeLayout(newDpi, width, height);
            const auto* suggested = reinterpret_cast<const RECT*>(lp);
            int x = suggested ? suggested->left : m_windowX;
            int y = suggested ? suggested->top : m_windowY;
            m_windowX = x;
            m_windowY = y;
            SetWindowPos(m_hwnd, HWND_TOPMOST, x, y, width, height, SWP_NOACTIVATE | SWP_NOZORDER);
            if (m_renderTarget) {
                HRESULT hrResize = m_renderTarget->Resize(D2D1::SizeU(
                    static_cast<UINT32>((std::max)(1, width)),
                    static_cast<UINT32>((std::max)(1, height))));
                if (hrResize == D2DERR_RECREATE_TARGET) {
                    discardD2DResources();
                }
            }
            render();
        }
        return 0;
    }
    case WM_NCDESTROY:
        discardD2DResources();
        SetWindowLongPtrW(m_hwnd, GWLP_USERDATA, 0);
        m_hwnd = nullptr;
        return 0;
    default:
        return DefWindowProcW(m_hwnd, msg, wp, lp);
    }
}

} // namespace KeyKeyWin
