## KeyKey for Windows 11 v1.0.5

本版本以繁體中文與英文雙語發佈版本說明。
KeyKey for Windows 11 publishes bilingual Traditional Chinese and English release notes.

### 繁體中文

- **修復 Windows 11 工作列搜尋欄（SearchHost）選字窗空白與齒輪選單問題：** 將全部六個 Direct2D 彈出視窗（選字窗、浮動語言列、組字欄、符號表、標點小鍵盤、模式提示窗）由受限於 LPAC DXGI 交換鏈的 `ID2D1HwndRenderTarget`，升級為 `ID2D1DCRenderTarget` + 32-bpp DIB 畫布 + `BitBlt` 繪製管線（附自動軟體渲染後備），並解除浮動語言列齒輪按鈕與右鍵選單對 `ITfLangBarItemMgr` 的硬性依賴。升級時若背景 `SearchHost.exe` 仍載入舊版引擎，會自動輕量重啟搜尋宿主以即時生效。
- **修復 Microsoft Store 及原生桌面 UWP 應用程式無法顯示選字窗問題：** 新增輕量原生 C++ 中權限介面助手 `KeyKeyUIHost.exe`（僅負責介面繪製，零詞庫與網路存取）。當 UWP 視窗受限於 `ZBID_IMMERSIVE_RESTRICTED`（`Band = 15`）或被 DWM 遮蔽（`DWMWA_CLOAKED`）時，自動切換至 `KeyKeyUIHost.exe` 繪製選字窗與浮動語言列，並完整支援滑鼠點選與齒輪設定選單（直接開啟偏好設定且不因焦點切換遺失選單）。
- **修復 Windows 檔案總管搜尋欄切換與浮動語言列穩定度：** 沿用 `v1.0.4` 穩定單一固定 CLSID 與非破壞性升級機制（升級時絕不強制移除使用中的舊執行期資料夾，完整保留 `%APPDATA%\KeyKey` 與同系統其他速成輸入法），同時建立頂層硬連結詞庫並自動清理 `input.dll` 額外產生的重複 `zh-Hant-TW` 語言項目，消除檔案總管 WinUI 3 搜尋欄切換衝突。並為全部六個彈出視窗加入 RAII 建立重入鎖與孤立視窗自毀防護，杜絕重複殘影浮動列；偏好設定標題列亦會顯示 `(v1.0.5)` 以便核對版本。
- **升級方式：** 已安裝 `v1.0.4` 的用戶可點擊浮動語言列齒輪圖示的 **「檢查更新...」** 一鍵驗證並升級，或直接下載下方 `KeyKeyWin-Setup-1.0.5.exe` 覆蓋升級（完整保留 `%APPDATA%\KeyKey` 個人詞庫與設定）。

### English

- **Fixed Blank Candidate Box and Gear Menu in Windows 11 Taskbar Search (`SearchHost.exe`):** Migrated all six Direct2D TSF popups (Candidate Window, Floating Bar, Input Buffer, Symbol Table, Punctuation Keyboard, and Mode Notify) from `ID2D1HwndRenderTarget` (blocked by DXGI swapchain restrictions in LPAC processes) to a shared `ID2D1DCRenderTarget` + cached 32-bpp top-down DIB + `BitBlt` presenter with automatic software fallback, and decoupled Floating Bar gear, input-method, and right-click menus from `ITfLangBarItemMgr` via `RunKeyKeyModalPopupMenu`. Upgrading automatically refreshes stale background `SearchHost.exe` instances so Taskbar Search works immediately.
- **Fixed Missing Candidate Window in Microsoft Store and Native Desktop UWP Apps:** Added a lightweight native C++ Medium-IL UI broker (`KeyKeyUIHost.exe`, UI-only with zero lexicon or network access). Whenever an AppContainer popup lands on restricted `Band = 15` (`ZBID_IMMERSIVE_RESTRICTED`) or is shell-cloaked (`DWMWA_CLOAKED != 0`, as inside `WinStore.App.exe`), `TextService` dynamically delegates popup rendering, candidate clicks, and Gear menu actions (with mid-menu hide deferral and direct `KeyKeyPreferences.exe` launch) over `HWND_MESSAGE` IPC to `KeyKeyUIHost.exe` with zero hardcoded process names.
- **Fixed Windows Explorer Search Bar Switching and Floating Bar Stability:** Preserved `v1.0.4`'s clean single fixed TIP CLSID and non-destructive upgrade path (never deleting or quarantining in-use runtime folders during upgrade, keeping 100% of `%APPDATA%\KeyKey` user data and sibling Quick IMEs intact), staged a top-level hard-linked `KeyKeyLexicon.klm` with `ActiveRuntimeDir` fallback, pruned synthesized duplicate `zh-Hant-TW` entries alongside `zh-Hant-HK` so WinUI 3 Explorer Search switches cleanly, and added RAII re-entrancy guards plus orphaned-HWND self-destruction across all six popup classes to eliminate duplicate zombie Floating Bars. Preferences also displays `(v1.0.5)` in its window title bar.
- **1-Click Upgrade:** Existing `v1.0.4` users can upgrade directly via **Floating Bar gear -> Check for Updates...** (or **Preferences -> About -> Check for Updates**), or run `KeyKeyWin-Setup-1.0.5.exe` to upgrade cleanly while preserving 100% of `%APPDATA%\KeyKey` user data.

### 下載與校驗 / Downloads & Checksums

- **安裝及一鍵升級程式 / Recommended Installer & Upgrader:** `KeyKeyWin-Setup-1.0.5.exe` (~14 MiB, Windows 11 x64 + WOW64)
- **免安裝便攜版 / Portable Archive:** `KeyKeyWin-Portable-1.0.5-win11.zip` (~13.5 MiB)
- **SHA-256 校驗碼 / Checksums:** `SHA256SUMS.txt`

KeyKeyWin created by Keith Li, follow me on [LinkedIn](https://www.linkedin.com/in/keithlihk/) or [keithli.com](https://keithli.com/). MIT License.

**Full Changelog**: https://github.com/keithligh/KeyKeyWin/compare/v1.0.4...v1.0.5
