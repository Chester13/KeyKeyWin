## KeyKey for Windows 11 v1.0.4

本版本起，KeyKey for Windows 11 正式提供繁體中文與英文雙語版本說明。
Starting from v1.0.4, KeyKey for Windows 11 publishes bilingual Traditional Chinese and English release notes.

### 繁體中文

- **完整共存 Windows 11 內置速成與魔改 XP 舊速成：** 統一採用 Windows 11 通用繁體中文 `0x0404` 輸入法架構（`bEnabledByDefault = FALSE`），並移除會重置系統鍵盤清單的 `Set-WinUserLanguageList -Force`，改以純附加方式啟用 KeyKey。安裝與更新時會完整保留用戶原有的 Windows 內置速成、倉頡、注音及魔改 XP 舊速成（`Exxx0404`）與輸入法排序，並自動清除舊版 `0x0C04` 殘留設定。（在多用戶電腦上，其他尚未登入的 Windows 帳戶於升級後可於「設定 > 時間與語言 > 語言與地區」重新加入 KeyKey。）
- **全面支援 Windows 11 搜尋列／開始功能表（winbar）及原生 UWP 應用程式：** 選字窗、浮動語言列、組字欄、符號表、標點小鍵盤與模式提示窗現已採用宿主根視窗（`GA_ROOT`）擁有權架構以繼承 Windows 11 Z-band 層級，並結合 `ITfThreadMgrEx::GetActiveFlags`（`TF_TMF_IMMERSIVEMODE`）與 `GetGUIThreadInfo(0)` 跨程序焦點偵測，在 Windows 搜尋列、開始功能表、Microsoft Store、系統設定及 WebView2 介面穩定顯示，同時維持全螢幕 DirectX 遊戲 UILess 相容性。
- **視窗生命週期、觸控與無障礙強化：** 宿主視窗關閉時於 `WM_NCDESTROY` 安全釋放 Direct2D 渲染目標與計時器；支援 `WM_POINTERACTIVATE`（`PA_NOACTIVATE`）觸控點擊選字不搶焦點、`ITfThreadFocusSink` 焦點切換自動收合並於返回時恢復組字／選字狀態，以及 `EVENT_OBJECT_IME_SHOW` / `HIDE` / `CHANGE` 無障礙事件通知。
- **升級方式：** 已安裝 `v1.0.3` 的用戶可點擊浮動語言列齒輪圖示（或工作列右鍵選單）的 **「檢查更新...」** 一鍵驗證並升級，或直接下載下方 `KeyKeyWin-Setup-1.0.4.exe` 執行熱更新（無需重新開機，完整保留 `%APPDATA%\KeyKey` 個人詞庫與設定）。

### English

- **Full Coexistence with Built-In Quick & Modded Windows XP Quick IMEs:** Unifies TSF registration under Windows 11's universal `0x0404` Traditional Chinese bucket (`bEnabledByDefault = FALSE`), retires legacy `0x0C04` profiles, and replaces destructive `Set-WinUserLanguageList -Force` resets with additive `InstallLayoutOrTip` activation so existing Microsoft Quick, Cangjie, Bopomofo, and modded XP Quick (`Exxx0404`) IMEs and their sort order stay untouched. (On multi-user PCs upgrading from v1.0.0 to v1.0.3, secondary signed-out Windows accounts can re-enable KeyKey in Settings > Time & language > Language & region.)
- **Windows 11 Search / Start Menu (winbar) & Native UWP Popup Support:** All six Direct2D TSF popups (Candidate Window, Floating Bar, Input Buffer, Symbol Table, Punctuation Keyboard, and Mode Notify) now bind to the active host root window (`GA_ROOT`) for proper Windows 11 Z-band inheritance, combine `ITfThreadMgrEx::GetActiveFlags` (`TF_TMF_IMMERSIVEMODE`) with `BeginUIElement` `pbShow`, and detect cross-process `CoreWindow` / WebView2 focus via `GetGUIThreadInfo(0)`. Candidate selection and the floating bar now render reliably in Windows Search, Start Menu, Microsoft Store, and Windows Settings while preserving fullscreen DirectX game UILess suppression.
- **Popup Lifecycle, Touch & Accessibility Hardening:** Cleanly releases Direct2D render targets and timers on host-driven `WM_NCDESTROY`, prevents touch focus theft via `WM_POINTERACTIVATE` (`PA_NOACTIVATE`), dismisses and restores active composition/candidate popups cleanly via `ITfThreadFocusSink`, and emits `EVENT_OBJECT_IME_SHOW` / `HIDE` / `CHANGE` accessibility WinEvents.
- **1-Click Upgrade:** Existing `v1.0.3` users can upgrade directly via **Floating Bar gear -> Check for Updates...** (or **Preferences -> About -> Check for Updates**), or run `KeyKeyWin-Setup-1.0.4.exe` for an in-place hot-swap with no reboot and 100% `%APPDATA%\KeyKey` user data preservation.

### 下載與校驗 / Downloads & Checksums

- **安裝及一鍵升級程式 / Recommended Installer & Upgrader:** `KeyKeyWin-Setup-1.0.4.exe` (~14 MiB, Windows 11 x64 + WOW64)
- **免安裝便攜版 / Portable Archive:** `KeyKeyWin-Portable-1.0.4-win11.zip` (~13.5 MiB)
- **SHA-256 校驗碼 / Checksums:** `SHA256SUMS.txt`

KeyKeyWin created by Keith Li, follow me on [LinkedIn](https://www.linkedin.com/in/keithlihk/) or [keithli.com](https://keithli.com/). MIT License.

**Full Changelog**: https://github.com/keithligh/KeyKeyWin/compare/v1.0.3...v1.0.4
