//
// NotifyWindow.h
// Non-activating Windows 11 mode-switch toast and reverse-lookup tooltip window.
//

#pragma once

#include "ThemeHelper.h"

#include <windows.h>
#include <d2d1.h>
#include <dwrite.h>
#include <string>

namespace KeyKeyWin {

class NotifyWindow {
public:
    NotifyWindow();
    ~NotifyWindow();

    static constexpr UINT kDefaultToastHoldMs = 750;
    static constexpr UINT kToolTipHoldMs = 10000;

    bool ensureCreated(HINSTANCE hInst, HWND ownerHwnd = nullptr);
    void destroy();

    void showToast(const std::wstring& title,
                   const std::wstring& message,
                   const RECT& anchorRect,
                   ToastPlacement placement,
                   const std::string& themeMode,
                   UINT holdDurationMs = kDefaultToastHoldMs);
    // Legacy form: nearCaret=false keeps the classic top-right placement.
    void showToast(const std::wstring& title,
                   const std::wstring& message,
                   const RECT& anchorRect,
                   bool nearCaret,
                   const std::string& themeMode,
                   UINT holdDurationMs = kDefaultToastHoldMs) {
        showToast(title, message, anchorRect,
                  nearCaret ? ToastPlacement::NearCaret : ToastPlacement::TopRight,
                  themeMode, holdDurationMs);
    }
    void showToolTip(const std::wstring& message,
                     const RECT& anchorRect,
                     const std::string& themeMode);
    void hide();
    bool isVisible() const;
    HWND hwnd() const { return m_hwnd; }
    bool getRenderTargetDpi(float& dpiX, float& dpiY) const;
    void forceRecreateTargetOnceForTest() { m_forceRecreateTargetOnceForTest = true; }
    bool hasRenderTargetForTest() const { return m_presenter.hasTarget(); }
    UINT layoutDpiForTest() const { return m_layoutDpi; }
    UINT lastHoldDurationMsForTest() const { return m_lastHoldDurationMs; }
    int phaseForTest() const { return m_phase; }
    BYTE alphaForTest() const { return m_alpha; }
    void configureForRenderAudit(const std::wstring& title,
                                 const std::wstring& message,
                                 const std::string& themeMode,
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
    void computeToastSize(UINT dpi, int& outWidthPx, int& outHeightPx);
    void render(HDC paintDc = nullptr);
    void ensureD2DResources();
    void discardD2DResources();

    HWND m_hwnd = nullptr;
    bool m_creatingHwnd = false;
    std::wstring m_title;
    std::wstring m_message;
    std::string m_themeMode = "Auto";
    BYTE m_alpha = 240;
    int m_phase = 0; // 0 = hold, 1 = fade
    UINT m_lastHoldDurationMs = kDefaultToastHoldMs;
    UINT m_layoutDpi = 96;
    bool m_hasNativeDwmBorder = false;
    bool m_deviceLostDuringRender = false;
    bool m_forceRecreateTargetOnceForTest = false;

    ID2D1Factory* m_d2dFactory = nullptr;
    IDWriteFactory* m_dwriteFactory = nullptr;
    PopupD2DPresenter m_presenter;
};

} // namespace KeyKeyWin
