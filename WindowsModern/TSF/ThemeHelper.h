//
// ThemeHelper.h
// Windows 11 theme detection, Per-Monitor DPI helpers, DWM rounded corners, and monitor work-area clamping.
//

#pragma once

#include <windows.h>
#include <dwmapi.h>
#include <d2d1.h>
#include <dwrite.h>
#include <algorithm>
#include <mutex>
#include <string>

#ifndef WM_POINTERACTIVATE
#define WM_POINTERACTIVATE 0x024B
#endif
#ifndef PA_NOACTIVATE
#define PA_NOACTIVATE 3
#endif
#ifndef EVENT_OBJECT_IME_SHOW
#define EVENT_OBJECT_IME_SHOW 0x8027
#endif
#ifndef EVENT_OBJECT_IME_HIDE
#define EVENT_OBJECT_IME_HIDE 0x8028
#endif
#ifndef EVENT_OBJECT_IME_CHANGE
#define EVENT_OBJECT_IME_CHANGE 0x8029
#endif
#ifndef MSGFLT_ALLOW
#define MSGFLT_ALLOW 1
#endif

namespace KeyKeyWin {

struct UiPalette {
    D2D1_COLOR_F background;
    D2D1_COLOR_F border;
    D2D1_COLOR_F accent;
    D2D1_COLOR_F highlightBg;
    D2D1_COLOR_F textPrimary;
    D2D1_COLOR_F textSecondary;
    bool isDark;
};

inline bool IsSystemAppsLightTheme() {
    HKEY hKey = nullptr;
    DWORD value = 1;
    DWORD size = sizeof(value);
    if (RegOpenKeyExW(HKEY_CURRENT_USER,
                      L"Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize",
                      0, KEY_READ, &hKey) == ERROR_SUCCESS) {
        RegQueryValueExW(hKey, L"AppsUseLightTheme", nullptr, nullptr, reinterpret_cast<LPBYTE>(&value), &size);
        RegCloseKey(hKey);
    }
    return value != 0;
}

inline bool IsSystemTaskbarLightTheme() {
    HKEY hKey = nullptr;
    DWORD value = 0;
    DWORD size = sizeof(value);
    if (RegOpenKeyExW(HKEY_CURRENT_USER,
                      L"Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize",
                      0, KEY_READ, &hKey) == ERROR_SUCCESS) {
        RegQueryValueExW(hKey, L"SystemUsesLightTheme", nullptr, nullptr, reinterpret_cast<LPBYTE>(&value), &size);
        RegCloseKey(hKey);
    }
    return value != 0;
}

inline UiPalette ResolveUiPalette(const std::string& themeMode) {
    bool useDark = false;
    bool classicPurple = false;
    if (themeMode == "Classic") {
        useDark = true;
        classicPurple = true;
    } else if (themeMode == "Dark") {
        useDark = true;
    } else if (themeMode == "Light") {
        useDark = false;
    } else {
        useDark = !IsSystemAppsLightTheme();
    }

    UiPalette p = {};
    p.isDark = useDark;
    if (classicPurple) {
        p.background = D2D1::ColorF(0.11f, 0.10f, 0.14f, 0.98f);
        p.border = D2D1::ColorF(0.49f, 0.25f, 0.68f, 1.0f);
        p.accent = D2D1::ColorF(0.57f, 0.28f, 0.80f, 1.0f);
        p.highlightBg = D2D1::ColorF(0.45f, 0.21f, 0.65f, 1.0f);
        p.textPrimary = D2D1::ColorF(0.97f, 0.97f, 0.99f, 1.0f);
        p.textSecondary = D2D1::ColorF(0.76f, 0.72f, 0.84f, 1.0f);
    } else if (useDark) {
        // Windows 11 Dark Fluent palette
        p.background = D2D1::ColorF(0.15f, 0.15f, 0.16f, 0.98f);
        p.border = D2D1::ColorF(0.28f, 0.28f, 0.30f, 1.0f);
        p.accent = D2D1::ColorF(0.38f, 0.68f, 0.98f, 1.0f);
        p.highlightBg = D2D1::ColorF(0.24f, 0.27f, 0.33f, 1.0f);
        p.textPrimary = D2D1::ColorF(0.96f, 0.96f, 0.97f, 1.0f);
        p.textSecondary = D2D1::ColorF(0.68f, 0.68f, 0.72f, 1.0f);
    } else {
        // Windows 11 Light Fluent palette
        p.background = D2D1::ColorF(0.98f, 0.98f, 0.99f, 0.99f);
        p.border = D2D1::ColorF(0.82f, 0.83f, 0.86f, 1.0f);
        p.accent = D2D1::ColorF(0.00f, 0.40f, 0.75f, 1.0f);
        p.highlightBg = D2D1::ColorF(0.90f, 0.94f, 0.99f, 1.0f);
        p.textPrimary = D2D1::ColorF(0.10f, 0.10f, 0.12f, 1.0f);
        p.textSecondary = D2D1::ColorF(0.42f, 0.43f, 0.47f, 1.0f);
    }
    return p;
}

inline bool TryParseCustomColor(const std::string& raw, D2D1_COLOR_F& outColor) {
    if (raw.empty()) {
        return false;
    }
    std::string s;
    s.reserve(raw.size());
    for (char c : raw) {
        if (c != ' ' && c != '\t') {
            s.push_back(static_cast<char>((c >= 'A' && c <= 'Z') ? (c - 'A' + 'a') : c));
        }
    }
    if (s.empty() || s == "default" || s == "auto" || s == "themedefault") {
        return false;
    }
    if (s == "purple") { outColor = D2D1::ColorF(0.45f, 0.21f, 0.65f, 1.0f); return true; }
    if (s == "blue")   { outColor = D2D1::ColorF(0.08f, 0.42f, 0.78f, 1.0f); return true; }
    if (s == "green")  { outColor = D2D1::ColorF(0.12f, 0.52f, 0.28f, 1.0f); return true; }
    if (s == "red")    { outColor = D2D1::ColorF(0.72f, 0.16f, 0.20f, 1.0f); return true; }
    if (s == "orange") { outColor = D2D1::ColorF(0.84f, 0.44f, 0.08f, 1.0f); return true; }
    if (s == "black")  { outColor = D2D1::ColorF(0.06f, 0.06f, 0.08f, 0.98f); return true; }
    if (s == "white")  { outColor = D2D1::ColorF(0.98f, 0.98f, 0.99f, 0.99f); return true; }
    if (s == "darkgray" || s == "darkgrey")   { outColor = D2D1::ColorF(0.20f, 0.20f, 0.23f, 0.99f); return true; }
    if (s == "lightgray" || s == "lightgrey") { outColor = D2D1::ColorF(0.89f, 0.91f, 0.94f, 0.99f); return true; }
    if (s == "gray" || s == "grey") { outColor = D2D1::ColorF(0.32f, 0.33f, 0.36f, 0.98f); return true; }
    if (s == "yellow") { outColor = D2D1::ColorF(0.95f, 0.80f, 0.16f, 1.0f); return true; }
    if (s.size() == 7 && s[0] == '#') {
        auto hexNib = [](char ch) -> int {
            if (ch >= '0' && ch <= '9') return ch - '0';
            if (ch >= 'a' && ch <= 'f') return 10 + (ch - 'a');
            return -1;
        };
        int r1 = hexNib(s[1]), r2 = hexNib(s[2]);
        int g1 = hexNib(s[3]), g2 = hexNib(s[4]);
        int b1 = hexNib(s[5]), b2 = hexNib(s[6]);
        if (r1 >= 0 && r2 >= 0 && g1 >= 0 && g2 >= 0 && b1 >= 0 && b2 >= 0) {
            outColor = D2D1::ColorF(
                static_cast<float>((r1 << 4) | r2) / 255.0f,
                static_cast<float>((g1 << 4) | g2) / 255.0f,
                static_cast<float>((b1 << 4) | b2) / 255.0f,
                1.0f);
            return true;
        }
    }
    return false;
}

inline UiPalette ResolveUiPaletteWithCustomColors(const std::string& themeMode,
                                                  const std::string& highlightColor,
                                                  const std::string& backgroundColor,
                                                  const std::string& textColor) {
    UiPalette p = ResolveUiPalette(themeMode);
    D2D1_COLOR_F custom = {};
    if (TryParseCustomColor(backgroundColor, custom)) {
        float luma = 0.299f * custom.r + 0.587f * custom.g + 0.114f * custom.b;
        bool newDark = (luma < 0.5f);
        if (newDark != p.isDark) {
            p = ResolveUiPalette(newDark ? "Dark" : "Light");
        }
        p.background = custom;
        p.isDark = newDark;
        p.border = p.isDark
            ? D2D1::ColorF(0.32f, 0.32f, 0.36f, 1.0f)
            : D2D1::ColorF(0.76f, 0.77f, 0.82f, 1.0f);
    }
    if (TryParseCustomColor(highlightColor, custom)) {
        p.highlightBg = custom;
        p.accent = custom;
    }
    if (TryParseCustomColor(textColor, custom)) {
        p.textPrimary = custom;
        p.textSecondary = D2D1::ColorF(custom.r, custom.g, custom.b, 0.72f);
    }
    return p;
}

inline UINT GetWindowDpiSafe(HWND hwnd, POINT fallbackPt = {0, 0}, bool hasFallbackPt = false) {
    using GetDpiForMonitorFn = HRESULT(WINAPI*)(HMONITOR, int, UINT*, UINT*);
    auto queryMonitorDpi = [](HMONITOR mon) -> UINT {
        if (!mon) {
            return 0;
        }
        HMODULE hShcore = GetModuleHandleW(L"shcore.dll");
        bool loadedTemp = false;
        if (!hShcore) {
            hShcore = LoadLibraryW(L"shcore.dll");
            loadedTemp = (hShcore != nullptr);
        }
        UINT result = 0;
        if (hShcore) {
            auto fn = reinterpret_cast<GetDpiForMonitorFn>(GetProcAddress(hShcore, "GetDpiForMonitor"));
            if (fn) {
                UINT dx = 96, dy = 96;
                if (SUCCEEDED(fn(mon, 0 /* MDT_EFFECTIVE_DPI */, &dx, &dy)) && dx >= 72) {
                    result = dx;
                }
            }
            if (loadedTemp) {
                FreeLibrary(hShcore);
            }
        }
        return result;
    };

    // When a target anchor point is supplied (e.g., before SetWindowPos across mixed-DPI monitors,
    // including primary-monitor origin `{0, 0}`), query the destination monitor's DPI first.
    if (hasFallbackPt || fallbackPt.x != 0 || fallbackPt.y != 0) {
        HMONITOR targetMon = MonitorFromPoint(fallbackPt, MONITOR_DEFAULTTONEAREST);
        UINT monDpi = queryMonitorDpi(targetMon);
        if (monDpi >= 72) {
            return monDpi;
        }
    }

    using GetDpiForWindowFn = UINT(WINAPI*)(HWND);
    HMODULE hUser32 = GetModuleHandleW(L"user32.dll");
    auto getDpiForWindow = hUser32
        ? reinterpret_cast<GetDpiForWindowFn>(GetProcAddress(hUser32, "GetDpiForWindow"))
        : nullptr;
    if (hwnd && getDpiForWindow) {
        UINT dpi = getDpiForWindow(hwnd);
        if (dpi >= 72) {
            return dpi;
        }
    }
    HMONITOR mon = MonitorFromPoint(fallbackPt, MONITOR_DEFAULTTONEAREST);
    UINT fallbackDpi = queryMonitorDpi(mon);
    if (fallbackDpi >= 72) {
        return fallbackDpi;
    }
    HDC hdc = GetDC(nullptr);
    UINT dpi = hdc ? static_cast<UINT>(GetDeviceCaps(hdc, LOGPIXELSX)) : 96;
    if (hdc) {
        ReleaseDC(nullptr, hdc);
    }
    return (dpi >= 72) ? dpi : 96;
}

inline int ScaleByDpi(int px96, UINT dpi) {
    return MulDiv(px96, static_cast<int>(dpi), 96);
}

inline COLORREF D2DColorToColorRef(const D2D1_COLOR_F& c) {
    auto toByte = [](float v) -> BYTE {
        float clamped = (std::max)(0.0f, (std::min)(1.0f, v));
        return static_cast<BYTE>(clamped * 255.0f + 0.5f);
    };
    return RGB(toByte(c.r), toByte(c.g), toByte(c.b));
}

inline bool ApplyWin11WindowChrome(HWND hwnd, bool isDark, const D2D1_COLOR_F* borderColor = nullptr) {
    if (!hwnd) {
        return false;
    }
    // DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_ROUND = 2
    DWORD cornerPref = 2;
    DwmSetWindowAttribute(hwnd, 33, &cornerPref, sizeof(cornerPref));
    // DWMWA_USE_IMMERSIVE_DARK_MODE = 20
    BOOL darkAttr = isDark ? TRUE : FALSE;
    DwmSetWindowAttribute(hwnd, 20, &darkAttr, sizeof(darkAttr));
    // DWMWA_BORDER_COLOR = 34 (Windows 11 22000+ hardware rounded border matching corner radius)
    if (borderColor) {
        COLORREF borderRef = D2DColorToColorRef(*borderColor);
        return SUCCEEDED(DwmSetWindowAttribute(hwnd, 34, &borderRef, sizeof(borderRef)));
    }
    return false;
}

inline POINT ClampPopupToMonitorWorkArea(const RECT& caretRect, int popupWidth, int popupHeight, int gapPx) {
    POINT anchor = {caretRect.left, caretRect.bottom};
    HMONITOR mon = MonitorFromPoint(anchor, MONITOR_DEFAULTTONEAREST);
    MONITORINFO mi = {};
    mi.cbSize = sizeof(mi);
    RECT work = {0, 0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN)};
    if (mon && GetMonitorInfoW(mon, &mi)) {
        work = mi.rcWork;
    }

    int x = caretRect.left;
    int y = caretRect.bottom + gapPx;

    if (y + popupHeight > work.bottom) {
        int aboveY = caretRect.top - popupHeight - gapPx;
        if (aboveY >= work.top) {
            y = aboveY;
        } else {
            y = (std::max)(static_cast<int>(work.top), static_cast<int>(work.bottom) - popupHeight);
        }
    }
    if (y < work.top) {
        y = work.top;
    }
    if (x + popupWidth > work.right) {
        x = (std::max)(static_cast<int>(work.left), static_cast<int>(work.right) - popupWidth);
    }
    if (x < work.left) {
        x = work.left;
    }
    return POINT{x, y};
}

struct SharedDirect2DFactories {
    std::mutex mutex;
    ID2D1Factory* d2d = nullptr;
    IDWriteFactory* dwrite = nullptr;
};

inline SharedDirect2DFactories& GetSharedDirect2DFactories() {
    static SharedDirect2DFactories factories;
    return factories;
}

inline ID2D1Factory* AcquireSharedD2DFactory() {
    auto& f = GetSharedDirect2DFactories();
    std::lock_guard<std::mutex> lock(f.mutex);
    if (!f.d2d) {
        D2D1CreateFactory(D2D1_FACTORY_TYPE_MULTI_THREADED, &f.d2d);
    }
    if (f.d2d) {
        f.d2d->AddRef();
    }
    return f.d2d;
}

inline IDWriteFactory* AcquireSharedDWriteFactory() {
    auto& f = GetSharedDirect2DFactories();
    std::lock_guard<std::mutex> lock(f.mutex);
    if (!f.dwrite) {
        DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, __uuidof(IDWriteFactory),
                            reinterpret_cast<IUnknown**>(&f.dwrite));
    }
    if (f.dwrite) {
        f.dwrite->AddRef();
    }
    return f.dwrite;
}

inline void EvictSharedDirect2DFactories() {
    auto& f = GetSharedDirect2DFactories();
    std::lock_guard<std::mutex> lock(f.mutex);
    if (f.dwrite) {
        f.dwrite->Release();
        f.dwrite = nullptr;
    }
    if (f.d2d) {
        f.d2d->Release();
        f.d2d = nullptr;
    }
}

inline DWORD GetWindowBandSafe(HWND hwnd) {
    if (!hwnd || !IsWindow(hwnd)) {
        return 0;
    }
    using GetWindowBandFn = BOOL(WINAPI*)(HWND, DWORD*);
    static GetWindowBandFn s_getWindowBand = []() -> GetWindowBandFn {
        HMODULE hUser32 = GetModuleHandleW(L"user32.dll");
        return hUser32
            ? reinterpret_cast<GetWindowBandFn>(GetProcAddress(hUser32, "GetWindowBand"))
            : nullptr;
    }();
    if (!s_getWindowBand) {
        return 0;
    }
    DWORD band = 0;
    return s_getWindowBand(hwnd, &band) ? band : 0;
}

inline HWND NormalizePopupOwnerHwnd(HWND rawOwner) {
    if (!rawOwner || !IsWindow(rawOwner)) {
        return nullptr;
    }
    if ((GetWindowLongPtrW(rawOwner, GWL_STYLE) & WS_CHILD) != 0) {
        HWND root = GetAncestor(rawOwner, GA_ROOT);
        if (root && IsWindow(root)) {
            rawOwner = root;
        }
    }
    DWORD ownerPid = 0;
    GetWindowThreadProcessId(rawOwner, &ownerPid);
    if (ownerPid != GetCurrentProcessId()) {
        return nullptr;
    }
    return rawOwner;
}

inline bool NeedsPopupOwnerOrBandRebind(HWND existingHwnd, HWND rawDesiredOwner) {
    if (!existingHwnd || !IsWindow(existingHwnd)) {
        return true;
    }
    HWND desiredOwner = NormalizePopupOwnerHwnd(rawDesiredOwner);
    if (!desiredOwner || desiredOwner == existingHwnd) {
        return false;
    }
    HWND currentOwner = GetWindow(existingHwnd, GW_OWNER);
    return currentOwner != desiredOwner;
}

inline HWND CreateOwnedTopmostPopupWindow(DWORD exStyle,
                                          const wchar_t* className,
                                          const wchar_t* title,
                                          DWORD style,
                                          int x,
                                          int y,
                                          int width,
                                          int height,
                                          HWND rawOwnerHwnd,
                                          HINSTANCE hInst,
                                          void* createParam) {
    HWND owner = NormalizePopupOwnerHwnd(rawOwnerHwnd);
    HWND hwnd = CreateWindowExW(
        exStyle, className, title, style,
        x, y, width, height,
        owner, nullptr, hInst, createParam);
    if (!hwnd && owner != nullptr) {
        hwnd = CreateWindowExW(
            exStyle, className, title, style,
            x, y, width, height,
            nullptr, nullptr, hInst, createParam);
    }
    return hwnd;
}

inline void NotifyImePopupWindowPosChanged(HWND hwnd, const WINDOWPOS* wp) {
    if (!hwnd || !wp) {
        return;
    }
    if ((wp->flags & SWP_SHOWWINDOW) != 0) {
        NotifyWinEvent(EVENT_OBJECT_IME_SHOW, hwnd, OBJID_WINDOW, CHILDID_SELF);
    } else if ((wp->flags & SWP_HIDEWINDOW) != 0) {
        NotifyWinEvent(EVENT_OBJECT_IME_HIDE, hwnd, OBJID_WINDOW, CHILDID_SELF);
    } else if (IsWindowVisible(hwnd) &&
               ((wp->flags & (SWP_NOMOVE | SWP_NOSIZE)) != (SWP_NOMOVE | SWP_NOSIZE))) {
        NotifyWinEvent(EVENT_OBJECT_IME_CHANGE, hwnd, OBJID_WINDOW, CHILDID_SELF);
    }
}

inline bool IsCurrentProcessInputForeground() {
    const DWORD selfPid = GetCurrentProcessId();
    HWND fg = GetForegroundWindow();
    if (fg) {
        DWORD fgPid = 0;
        GetWindowThreadProcessId(fg, &fgPid);
        if (fgPid == selfPid) {
            return true;
        }
    }
    GUITHREADINFO gti = {};
    gti.cbSize = sizeof(gti);
    if (GetGUIThreadInfo(0, &gti)) {
        const HWND candidates[] = {
            gti.hwndFocus,
            gti.hwndActive,
            gti.hwndCaret,
            gti.hwndCapture,
            gti.hwndMenuOwner
        };
        for (HWND h : candidates) {
            if (h) {
                DWORD pid = 0;
                GetWindowThreadProcessId(h, &pid);
                if (pid == selfPid) {
                    return true;
                }
            }
        }
    }
    return false;
}

} // namespace KeyKeyWin
