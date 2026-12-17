//
// FloatingBarWindow.h
// Non-activating Per-Monitor DPI V2 Direct2D/DirectWrite Floating Language Bar for KeyKey on Windows 11.
// Restores classic KeyKey's BIStatusBarForm floating desktop bar with zero focus theft (MA_NOACTIVATE),
// cross-process single-bar coordination, Mini Mode, and persistent drag position.
//

#pragma once

#include "ThemeHelper.h"

#include <windows.h>
#include <d2d1.h>
#include <dwrite.h>

#include <functional>
#include <string>
#include <vector>

namespace KeyKeyWin {

enum class FloatingBarPart {
    None = 0,
    Grip,
    InputMethod,
    ChiEng,
    Width,
    TradSimp,
    Symbols,
    Settings,
};

struct FloatingBarState {
    std::wstring imDisplayName;
    std::wstring badgeGlyph;
    bool isAlphanumeric = false;
    bool isFullWidth = false;
    bool isSimplified = false;
    bool symbolAvailable = true;
    bool symbolWindowOpen = false;
    bool hideChiEngButton = false;
    bool transparentStatusBar = false;
    bool miniMode = false;
    std::string themeMode = "Auto"; // "Auto", "Dark", "Light", "Classic"
    std::string uiLanguage = "zh_HK";
};

struct FloatingBarCallbacks {
    std::function<void(POINT screenAnchor, bool openAbove)> onInputMethodClick;
    std::function<void()> onChiEngClick;
    std::function<void()> onWidthClick;
    std::function<void()> onTradSimpClick;
    std::function<void(RECT barRect)> onSymbolsClick;
    std::function<void(POINT screenAnchor, bool openAbove)> onSettingsClick;
    std::function<void(POINT screenAnchor, bool openAbove)> onRightClick;
    std::function<void()> onToggleMiniMode;
    std::function<void(int dx, int dy)> onDraggingDelta;
    std::function<void(int x, int y)> onPositionChanged;
};

class FloatingBarWindow {
public:
    static constexpr const wchar_t* kWindowClassName = L"KeyKeyWin.TSF.FloatingBar";
    static constexpr UINT kMsgHideSiblingBar = WM_APP + 0x4B;

    FloatingBarWindow();
    ~FloatingBarWindow();

    FloatingBarWindow(const FloatingBarWindow&) = delete;
    FloatingBarWindow& operator=(const FloatingBarWindow&) = delete;

    bool ensureCreated(HINSTANCE hInst, HWND ownerHwnd = nullptr);
    void destroy();

    void setCallbacks(FloatingBarCallbacks callbacks);
    void setInPopupMenu(bool inMenu);
    bool isInPopupMenu() const { return m_inPopupMenu; }
    void setManagedByUiHost(bool managed) { m_managedByUiHost = managed; }

    static constexpr UINT kDeferredFastIntervalMs = 100;

    void show(const FloatingBarState& state, int savedPosX, int savedPosY);
    void scheduleShowWhenForeground(const FloatingBarState& state, int savedPosX, int savedPosY);
    void scheduleDeferredShow(const FloatingBarState& state,
                              int savedPosX,
                              int savedPosY,
                              UINT initialDelayMs = kDeferredFastIntervalMs);
    void updateState(const FloatingBarState& state, int savedPosX, int savedPosY);
    void hide();
    bool isVisible() const;

    HWND hwnd() const { return m_hwnd; }
    bool getRenderTargetDpi(float& dpiX, float& dpiY) const;
    const FloatingBarState& state() const { return m_state; }

    // Deterministic layout, hit-test, click, deferred-show, and offscreen WIC render-audit helpers (used by KeyKeyTsfTests).
    void computeLayoutForDpi(UINT dpi, int& outWidth, int& outHeight);
    FloatingBarPart hitTest(int clientX, int clientY) const;
    RECT partRect(FloatingBarPart part) const;
    void simulateClickPart(FloatingBarPart part);
    void forcePaintForTest();
    void forceRecreateTargetOnceForTest() { m_forceRecreateTargetOnceForTest = true; }
    bool hasRenderTargetForTest() const { return m_presenter.hasTarget(); }
    bool isTrackingMouseLeaveForTest() const { return m_trackingMouseLeave; }
    UINT layoutDpiForTest() const { return m_layoutDpi; }
    void setForegroundOverrideForTest(int mode) { m_foregroundOverrideForTest = mode; }
    bool isDeferredShowPendingForTest() const { return m_deferredShowPending; }
    static constexpr UINT_PTR deferredShowTimerIdForTest() { return kTimerDeferredShow; }
    void configureForRenderAudit(const FloatingBarState& state,
                                 UINT dpi,
                                 int& outWidthPx,
                                 int& outHeightPx,
                                 FloatingBarPart hoverPart = FloatingBarPart::None);
    void renderToTarget(ID2D1RenderTarget* rt,
                        float widthPx,
                        float heightPx,
                        UINT dpi,
                        bool drawFallbackBorder);

private:
    struct SegmentLayout {
        FloatingBarPart part = FloatingBarPart::None;
        RECT rect = {};
        std::wstring label;
        bool activeHighlight = false;
        bool disabled = false;
        bool hasDropdownChevron = false;
    };

    static constexpr UINT_PTR kTimerForegroundWatch = 1;
    static constexpr UINT_PTR kTimerDeferredShow = 2;
    // Two-phase foreground-return watch for Win+Space / taskbar IME flyout:
    //   Phase 1: 100ms x 50 ticks (5.0s) for snappy <100ms reveal after releasing Win+Space.
    //   Phase 2: 500ms x 110 ticks (55.0s, 60.0s total ceiling) for extended flyout dwell without indefinite polling.
    static constexpr int kDeferredFastTicks = 50;
    static constexpr UINT kDeferredSlowIntervalMs = 500;
    static constexpr int kDeferredSlowTicks = 110;

    static LRESULT CALLBACK WndProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp);
    LRESULT handleMessage(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp);
    bool isCurrentProcessForegroundEffective() const;

    void ensureD2DResources();
    void discardD2DResources();
    void render(HDC paintDc = nullptr);
    void dismissSiblingFloatingBars() const;
    POINT resolveClampedPosition(int widthPx, int heightPx, UINT dpi, int savedPosX, int savedPosY) const;
    bool computeMenuAnchor(FloatingBarPart part, POINT& outPt, bool& outOpenAbove) const;
    void activatePart(FloatingBarPart part);
    void applyOpacity();
    void stopTimers();

    HWND m_hwnd = nullptr;
    bool m_creatingHwnd = false;
    FloatingBarState m_state;
    FloatingBarCallbacks m_callbacks;
    int m_savedPosX = -1;
    int m_savedPosY = -1;
    bool m_hasUserMovedPos = false;
    int m_currentX = 0;
    int m_currentY = 0;

    std::vector<SegmentLayout> m_segments;
    int m_dividerX = -1;
    UINT m_layoutDpi = 96;
    bool m_hasNativeDwmBorder = false;

    FloatingBarPart m_hoverPart = FloatingBarPart::None;
    FloatingBarPart m_pressedPart = FloatingBarPart::None;
    bool m_trackingMouseLeave = false;
    bool m_mouseDown = false;
    bool m_dragging = false;
    bool m_inPopupMenu = false;
    bool m_managedByUiHost = false;
    bool m_deviceLostDuringRender = false;
    bool m_forceRecreateTargetOnceForTest = false;
    POINT m_dragStartScreen = {};
    POINT m_dragWinStart = {};

    int m_deferredShowElapsedTicks = 0;
    bool m_deferredShowPending = false;
    bool m_deferredShowUsesShortFirstTick = false;
    int m_foregroundOverrideForTest = -1; // -1: real Win32 GetForegroundWindow, 0: non-foreground, 1: foreground

    ID2D1Factory* m_d2dFactory = nullptr;
    IDWriteFactory* m_dwriteFactory = nullptr;
    PopupD2DPresenter m_presenter;
};

} // namespace KeyKeyWin
