## KeyKey for Windows 11 v1.0.9

本版本以繁體中文與英文雙語發佈版本說明。
KeyKey for Windows 11 publishes bilingual Traditional Chinese and English release notes.

### 繁體中文

- **全面還原原版 Yahoo! KeyKey `1.1.2528` 跨輸入法按鍵與標點一致性：**
  - **閒置 `Ctrl + ?`（`Ctrl + Shift + /`）跨輸入法全面生效：** 移除 `KeyKeyEngineSession::shouldPassThroughWhenIdle` 內遺留的硬編碼 `Ctrl` `VK_OEM_*` 過濾清單，改由 Rust 引擎的無副作用預檢（`kk_session_test_key` / `EngineSession::test_ov_key`）作為單一權威。現在於好打注音、傳統注音、智慧粵語及所有通用 `.cin`（含倉頡、速成）閒置時按 `Ctrl + ?` 皆會正確輸出全形 `？`（`_ctrl_?`），而 `Ctrl + /`、`Ctrl + C/V/A/Z/X` 等宿主快捷鍵仍維持直接放行。
  - **傳統注音與智慧粵語標點補齊：** 傳統注音新增原版 `OVIMTraditionalMandarin.cpp` 的 `Ctrl + 0` / `Ctrl + 1` 呼叫完整標點符號清單（`_punctuation_list`，216 個符號；組字中則發出提示音並保留注音），並補齊 `Shift + 英文字母` 大小寫反轉直接輸出（組字中會清除未完成注音並直接輸出，不嗶聲）。智慧粵語補齊 `Ctrl + Alt + 鍵`（`_ctrl_opt_*`，例如 `Ctrl + Alt + F` -> `【`、`Ctrl + Alt + B` -> `《`、`Ctrl + Alt + Q` -> `┌`）快捷符號支援。
  - **閒置半形直接放行全面推廣至好打注音與智慧粵語：** 依原版 `RPCService.cpp` 行為，將 `v1.0.8` 原本僅套用於通用 `.cin` 與傳統注音的閒置半形放行，完整擴展至好打注音與智慧粵語。閒置時按實體數字鍵盤（`MOD_NUMLOCK`）以及未綁定為音韻或標點的未移位半形 ASCII（例如漢語拼音、許氏鍵盤與智慧粵語中的數字或 `/`）會直接以 `OnTestKeyDown = FALSE` 放行至應用程式；組字中仍維持句內插入；中文全形模式（`Shift + Space`）下亦會自動轉為全形字元（`０..９`、`－`、`／` 等）。
- **改善跨磁碟解除安裝隔離與自動清理（感謝 `@eric2100` 於 PR #9 回報方向）：**
  - 當 KeyKeyWin 安裝於非系統磁碟的固定式 NTFS 磁碟區（例如 `D:\Apps\KeyKeyWin`）時，解除安裝程式現在與安裝程式熱更新輔助工具（`TsfHotSwapInterop.cs`）統一使用同磁碟根目錄的 `<磁碟根目錄>\KeyKeyWin-PendingDelete` 隔離鎖定中的執行檔與 DLL，使安裝資料夾可立即移除而不必等到重新開機。
  - 為專用的 `KeyKeyWin-PendingDelete` 容器補上原子化 `CreateDirectoryW` 建立、擁有者 SID（限 `Administrators` 或 `SYSTEM`）驗證、重解析點（`ReparsePoint`）拒絕檢查與 `Administrators + SYSTEM` 存取權限保護，並將舊暫存清理改為非遞迴且略過聯結點（junction）；若隔離資料夾建立或驗證失敗，會發出警告並安全退回 `Pass 3` 原地排程開機刪除，不會中斷解除安裝；同時於開機刪除排程（FIFO）、解除安裝後背景清理（`KeyKeyUninstall.exe`）與後續安裝／移除腳本中，在清空後自動移除外層空的 `KeyKeyWin-PendingDelete` 資料夾。
- **重要提示（必須重新啟動 Windows）：** 安裝或升級至 `v1.0.9` 後，**請務必重新啟動 Windows**，讓所有系統宿主與應用程式載入新版 KeyKeyWin 引擎。
- **升級方式：** 已安裝舊版本的用戶可透過浮動語言列齒輪圖示的 **「檢查更新...」** 或直接執行下方 `KeyKeyWin-Setup-1.0.9.exe` 升級（完整保留個人詞庫、自訂 `.cin` 碼表與偏好設定），**完成後請重新啟動 Windows**。

### English

- **Universal Original Yahoo! KeyKey `1.1.2528` Key & Punctuation Parity Across All Input Methods:**
  - **Idle `Ctrl + ?` (`Ctrl + Shift + /`) across all IMs:** Removed the legacy hardcoded `Ctrl` `VK_OEM_*` allowlist in `KeyKeyEngineSession::shouldPassThroughWhenIdle` so `kk_session_test_key` (`EngineSession::test_ov_key`) is the single authority for `Ctrl + printable` keys. Pressing `Ctrl + ?` while idle now produces `？` (`_ctrl_?`) consistently across Smart Mandarin, Traditional Mandarin, Smart Cantonese, and all Generic `.cin` tables (including Cangjie and Quick), while `Ctrl + /` and host shortcuts (`Ctrl + C/V/A/Z/X`, etc.) continue passing through.
  - **Traditional Mandarin & Smart Cantonese punctuation and `Shift + Alpha`:** Restored `Ctrl + 0` and `Ctrl + 1` opening `_punctuation_list` (216 symbols) when idle in Traditional Mandarin (beeping and keeping the reading when composing, matching `OVIMTraditionalMandarin.cpp`), plus `Shift + Letter` case-inverted ASCII commit (clearing any buffered Bopomofo without beeping when composing). Enabled `Ctrl + Alt + <key>` (`_ctrl_opt_*`, such as `Ctrl + Alt + F` -> `【`, `Ctrl + Alt + B` -> `《`, `Ctrl + Alt + Q` -> `┌`) in Smart Cantonese.
  - **Universal idle half-width passthrough in Smart Mandarin & Smart Cantonese:** Extended the `v1.0.8` idle half-width passthrough (matching `RPCService.cpp`) from Generic `.cin` and Traditional Mandarin to Smart Mandarin and Smart Cantonese as well. Physical Numpad keys (`MOD_NUMLOCK`) and unshifted, unmapped ASCII keys (such as digits and `/` in Hanyu Pinyin, Hsu, and Smart Cantonese) now return `OnTestKeyDown = FALSE` when idle, remain inserted inline while composing, and automatically convert to full-width Unicode (`０..９`, `－`, `／`, etc.) in Chinese Full-Width mode (`Shift + Space`).
- **Unified Cross-Drive Uninstaller Quarantine & Cleanup (thanks to `@eric2100` for surfacing this in PR #9):**
  - When KeyKeyWin is installed on a non-system ready fixed NTFS volume (for example `D:\Apps\KeyKeyWin`), the uninstaller now matches `TsfHotSwapInterop.cs` by quarantining locked binaries immediately under `<DriveRoot>\KeyKeyWin-PendingDelete`, allowing the install directory to be deleted right away without waiting for a reboot.
  - Added atomic `CreateDirectoryW` creation, `Administrators` / `SYSTEM` owner SID verification, `ReparsePoint` rejection, `Administrators + SYSTEM` ACL protection for the dedicated `KeyKeyWin-PendingDelete` container, and non-recursive junction-safe stale sweeps; wrapped quarantine creation in a `try/catch` fallback to Pass 3 in-place reboot deletion if creation or validation fails, and ensured the empty outer `KeyKeyWin-PendingDelete` container is removed automatically via FIFO reboot scheduling, post-exit cleanup in `KeyKeyUninstall.exe`, and stale-folder sweeps in install/uninstall scripts.
- **Important Reboot Notice:** After installing or upgrading to `v1.0.9`, **please reboot Windows** so every desktop, browser, and system host loads the updated KeyKeyWin engine cleanly.
- **Upgrade Path:** Upgrade via **Floating Bar gear -> Check for Updates...** (or **Preferences -> About -> Check for Updates**) or run `KeyKeyWin-Setup-1.0.9.exe` directly while preserving `%APPDATA%\KeyKey` user data, then **reboot Windows**.

### 下載與校驗 / Downloads & Checksums

- **安裝及一鍵升級程式 / Recommended Installer & Upgrader:** `KeyKeyWin-Setup-1.0.9.exe` (~14 MiB, Windows 11 x64 + WOW64)
- **免安裝便攜版 / Portable Archive:** `KeyKeyWin-Portable-1.0.9-win11.zip` (~13.9 MiB)
- **SHA-256 校驗碼 / Checksums:** `SHA256SUMS.txt`

KeyKeyWin created by Keith Li, follow me on [LinkedIn](https://www.linkedin.com/in/keithlihk/) or [keithli.com](https://keithli.com/). MIT License.

**Full Changelog**: https://github.com/keithligh/KeyKeyWin/compare/v1.0.8...v1.0.9