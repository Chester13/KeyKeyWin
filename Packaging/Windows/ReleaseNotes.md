## KeyKey for Windows 11 v1.0.7

本版本以繁體中文與英文雙語發佈版本說明。
KeyKey for Windows 11 publishes bilingual Traditional Chinese and English release notes.

### 繁體中文

- **大幅加速「偏好設定」開啟速度：** 修復偏好設定視窗啟動時跨 9 個分頁的 WinForms 巢狀版面配置連鎖重排（`TableLayoutPanel` 與 `WidthAwareGroupBox`），改以一對一容器配置暫停與共用 `Graphics` 量測，並延遲載入未顯示分頁的原生詞庫資料（「詞庫」與「符號」內建項目），同時改用單次 SQLite 查詢（`KeyKeyPhrase_GetAll`）與串流式 `.cin` 標頭掃描，讓點擊齒輪選單後即可迅速顯示設定視窗。
- **即時喚醒、游標啟動回饋與連點防抖：** 浮動語言列與工作列啟動偏好設定改用共用原生輔助流程：若設定視窗已開啟，會直接於同工作階段透過 `WM_COPYDATA` 即時喚醒並切換至指定分頁（不再另起新的 `.NET` 處理程序）；首次開啟時則改用 `CreateProcessW`（含 `STARTF_FORCEONFEEDBACK` 立即顯示系統啟動中游標），並加入 3.5 秒同參數 PID 與建立時間防抖機制，避免快速連點造成多個視窗同時啟動。
- **重要提示（必須重新啟動 Windows）：** 安裝或升級至 `v1.0.7` 後，**請務必重新啟動 Windows**，讓所有系統宿主與應用程式載入新版 KeyKeyWin 引擎。
- **CI 測試穩定性改進：** 修復 `KeyKeyTsfTests` 第 18e 節在無頭 Windows 執行器上的 DWM `PrintWindow` 擷取競態，透過訊息佇列處理、`DwmFlush()` 與有限重試穩定驗證視窗合成。
- **升級方式：** 已安裝舊版本的用戶可透過浮動語言列齒輪圖示的 **「檢查更新...」** 或直接執行下方 `KeyKeyWin-Setup-1.0.7.exe` 升級（完整保留個人詞庫、自訂 `.cin` 碼表與偏好設定），**完成後請重新啟動 Windows**。

### English

- **Dramatically Faster Preferences Startup:** Eliminated the multi-second startup delay caused by un-suspended nested WinForms container layout cascades (`TableLayoutPanel` and `WidthAwareGroupBox`) across all 9 tabs by batching container layout suspension 1-for-1 and sharing a single `Graphics` measurement DC. Non-active tab native I/O (Phrases grid and built-in Snippets from `KeyKeyLexicon.klm`) is now deferred until the tab is opened, user phrases load in a single `O(N)` SQLite pass (`KeyKeyPhrase_GetAll`), and installed `.cin` discovery uses streaming line reads without full-file normalization copies.
- **Instant Re-Activation, Cursor Feedback & Multi-Click Protection:** Replaced `ShellExecuteW` launches in `KeyKeyTSF` and `KeyKeyUIHost` with a shared native helper. When Preferences is already open in the current session, it forwards the target tab directly via `WM_COPYDATA` without spawning a new `.NET` process. On cold launch, `CreateProcessW` starts with `STARTF_FORCEONFEEDBACK` for immediate AppStarting cursor feedback and uses a 3.5-second same-argument PID and creation-time debounce to prevent duplicate process storms from rapid clicks.
- **Important Reboot Notice:** After installing or upgrading to `v1.0.7`, **please reboot Windows** so every desktop, browser, and system host loads the updated KeyKeyWin engine cleanly.
- **CI Test Stability Fix:** Resolved a DWM `PrintWindow` composition race in `KeyKeyTsfTests` section 18e on headless runners using message pumping, `DwmFlush()`, and bounded retries.
- **Upgrade Path:** Upgrade via **Floating Bar gear -> Check for Updates...** (or **Preferences -> About -> Check for Updates**) or run `KeyKeyWin-Setup-1.0.7.exe` directly while preserving `%APPDATA%\KeyKey` user data, then **reboot Windows**.

### 下載與校驗 / Downloads & Checksums

- **安裝及一鍵升級程式 / Recommended Installer & Upgrader:** `KeyKeyWin-Setup-1.0.7.exe` (~14 MiB, Windows 11 x64 + WOW64)
- **免安裝便攜版 / Portable Archive:** `KeyKeyWin-Portable-1.0.7-win11.zip` (~13.9 MiB)
- **SHA-256 校驗碼 / Checksums:** `SHA256SUMS.txt`

KeyKeyWin created by Keith Li, follow me on [LinkedIn](https://www.linkedin.com/in/keithlihk/) or [keithli.com](https://keithli.com/). MIT License.

**Full Changelog**: https://github.com/keithligh/KeyKeyWin/compare/v1.0.6...v1.0.7
