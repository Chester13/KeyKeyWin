//
// InputBufferWindow.h
// Non-activating Per-Monitor DPI V2 Direct2D/DirectWrite floating reading & composition buffer
// (`BIInputBufferForm` parity: DarkRed reading radicals + solid clause underlines + purple block cursor).
// Used both as automatic fallback when a host rejects inline TSF `StartComposition` and when
// `ShouldUseFloatingInputBuffer` is enabled.
//

#pragma once

#include "ThemeHelper.h"

#include <windows.h>
#include <d2d1.h>
#include <dwrite.h>
#include <string>
#include <utility>
#include <vector>

namespace KeyKeyWin {

struct InputBufferWindowData {
    std::wstring composingText;
    size_t cursorIndex = 0; // UTF-16 offset
    std::pair<size_t, size_t> readingRangeUtf16 = {0, 0}; // (start, len) rendered in DarkRed
    std::vector<std::pair<size_t, size_t>> solidHighlightRanges;
    int fontSizePt = 15;
    std::string themeMode = "Auto";
};

class InputBufferWindow {
public:
    static constexpr const wchar_t* kWindowClassName = L"KeyKeyWin.TSF.InputBuffer";

    InputBufferWindow();
    ~InputBufferWindow();

    InputBufferWindow(const InputBufferWindow&) = delete;
    InputBufferWindow& operator=(const InputBufferWindow&) = delete;

    bool ensureCreated(HINSTANCE hInst, HWND ownerHwnd = nullptr);
    void destroy();

    void updateAndShow(const InputBufferWindowData& data, const RECT& anchorCaretRect);
    void hide();
    bool isVisible() const;
    HWND hwnd() const { return m_hwnd; }
    void forceRecreateTargetOnceForTest() { m_forceRecreateTargetOnceForTest = true; }
    bool hasRenderTargetForTest() const { return m_presenter.hasTarget(); }
    UINT layoutDpiForTest() const { return m_layoutDpi; }

    // Screen RECT directly aligned to the purple block cursor so CandidateWindow anchors flush underneath it.
    RECT cursorAnchorRect() const;

    void configureForRenderAudit(const InputBufferWindowData& data,
                                 UINT dpi,
                                 int& outWidthPx,
                                 int& outHeightPx);
    void renderToTarget(ID2D1RenderTarget* rt,
                        float widthPx,
                        float heightPx,
                        UINT dpi,
                        bool drawFallbackBorder);

private:
    static LRESULT CALLBACK WndProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp);
    LRESULT handleMessage(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp);
    void computeLayout(UINT dpi, int& outWidth, int& outHeight);
    void render(HDC paintDc = nullptr);
    void ensureD2DResources();
    void discardD2DResources();

    HWND m_hwnd = nullptr;
    bool m_creatingHwnd = false;
    InputBufferWindowData m_data;
    UINT m_layoutDpi = 96;
    bool m_hasNativeDwmBorder = false;
    bool m_deviceLostDuringRender = false;
    bool m_forceRecreateTargetOnceForTest = false;
    int m_cursorXClientPx = 8;
    int m_cursorWidthPx = 3;
    int m_windowWidthPx = 48;
    int m_windowHeightPx = 30;
    int m_windowX = 0;
    int m_windowY = 0;

    ID2D1Factory* m_d2dFactory = nullptr;
    IDWriteFactory* m_dwriteFactory = nullptr;
    PopupD2DPresenter m_presenter;
};

} // namespace KeyKeyWin
