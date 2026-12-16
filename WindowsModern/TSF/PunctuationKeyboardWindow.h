//
// PunctuationKeyboardWindow.h
// Non-activating Per-Monitor DPI V2 Direct2D/DirectWrite 46-key QWERTY Punctuation Keyboard
// (`BIKeyboardForm` parity triggered by `Ctrl+Alt+,`).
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

class PunctuationKeyboardWindow {
public:
    static constexpr const wchar_t* kWindowClassName = L"KeyKeyWin.TSF.PunctuationKeyboard";

    using SymbolSelectedCallback = std::function<void(const std::wstring& symbol)>;
    using CloseRequestedCallback = std::function<void()>;

    PunctuationKeyboardWindow();
    ~PunctuationKeyboardWindow();

    PunctuationKeyboardWindow(const PunctuationKeyboardWindow&) = delete;
    PunctuationKeyboardWindow& operator=(const PunctuationKeyboardWindow&) = delete;

    bool ensureCreated(HINSTANCE hInst, HWND ownerHwnd = nullptr);
    void destroy();

    void setOnSymbolSelected(SymbolSelectedCallback cb);
    void setOnCloseRequested(CloseRequestedCallback cb);
    void show(const RECT& anchorRect,
              bool followCursor,
              const std::string& themeMode,
              const std::string& uiLanguage);
    void hide();
    bool isVisible() const;
    HWND hwnd() const { return m_hwnd; }
    void forceRecreateTargetOnceForTest() { m_forceRecreateTargetOnceForTest = true; }
    bool hasRenderTargetForTest() const { return m_presenter.hasTarget(); }
    UINT layoutDpiForTest() const { return m_layoutDpi; }

    // Resolves physical QWERTY virtual key to its classic KeyKey BIKeyboardForm symbol.
    static bool lookupSymbolForVirtualKey(UINT vk, std::wstring& outSymbol);

    const std::vector<RECT>& keyRects() const { return m_keyRects; }
    RECT closeRect() const { return m_closeRect; }

    void configureForRenderAudit(const std::string& themeMode,
                                 const std::string& uiLanguage,
                                 UINT dpi,
                                 int& outWidthPx,
                                 int& outHeightPx,
                                 int hoverKey = -1);
    void renderToTarget(ID2D1RenderTarget* rt,
                        float widthPx,
                        float heightPx,
                        UINT dpi,
                        bool drawFallbackBorder);

private:
    struct KeyDef {
        UINT vk;
        const wchar_t* keyLabel;
        const wchar_t* symbol;
        int row;
        int col;
    };

    static const std::vector<KeyDef>& keyDefinitions();
    static LRESULT CALLBACK WndProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp);
    LRESULT handleMessage(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp);
    void computeLayout(UINT dpi, int& outWidth, int& outHeight);
    void render(HDC paintDc = nullptr);
    void ensureD2DResources();
    void discardD2DResources();

    HWND m_hwnd = nullptr;
    bool m_creatingHwnd = false;
    std::string m_themeMode = "Auto";
    std::string m_uiLanguage = "zh_HK";
    UINT m_layoutDpi = 96;
    bool m_hasNativeDwmBorder = false;

    std::vector<RECT> m_keyRects;
    RECT m_closeRect = {};
    int m_hoverKey = -1;
    bool m_hoverClose = false;
    bool m_trackingMouseLeave = false;
    bool m_mouseDown = false;
    bool m_dragging = false;
    bool m_deviceLostDuringRender = false;
    bool m_forceRecreateTargetOnceForTest = false;
    POINT m_dragStartScreen = {};
    POINT m_dragWinStart = {};

    SymbolSelectedCallback m_onSelected;
    CloseRequestedCallback m_onCloseRequested;

    ID2D1Factory* m_d2dFactory = nullptr;
    IDWriteFactory* m_dwriteFactory = nullptr;
    PopupD2DPresenter m_presenter;
};

} // namespace KeyKeyWin
