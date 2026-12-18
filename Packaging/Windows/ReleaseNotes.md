## KeyKey for Windows 11 v1.0.15

本版本以繁體中文與英文雙語發佈版本說明。
KeyKey for Windows 11 publishes bilingual Traditional Chinese and English release notes.

### 繁體中文

- **全新安裝採用不干擾日常工作與 IDE 的安全全域快捷鍵預設：**
  - **預設停用「使用 Shift 鍵切換中／英文」（`IgnoreShiftAsAlphanumericModeToggleKey = true`）：** 單擊 `Shift` 與 PyCharm / IntelliJ **連按兩下 Shift（Search Everywhere）**等開發工具快捷鍵現於所有輸入法模組與模式下均直接放行（`*pfEaten = FALSE`），不再誤切換中英文模式。
  - **預設停用全域 `Ctrl + Alt + S` 繁／簡切換（`ChineseConverterToggleKey = ""`）與 `Ctrl + Alt + G` 重複輸出（`RepeatLastCommitTextKey = ""`）：** 全新安裝不再註冊全域 `Ctrl + Alt + S` TSF Preserved Key，避免新手誤觸切換為簡體中文，並確保英文模式與所有 `.cin` 碼表（包括內建「新耶魯 `NewYale`」、倉頡、速成、鬆馳粵拼等）均不攔截 `Ctrl + Alt + S` 與 `Ctrl + Alt + G`；同時於好打注音、傳統注音與智慧粵語中文模式下完整保留原版 Yahoo KeyKey `1.1.2528` 的 `_ctrl_opt_*` 製表／括號符號快捷鍵。
  - **完整保留既有使用者設定與一鍵重新啟用：** 已升級用戶原有的 `%APPDATA%\KeyKey\com.keykeywin.KeyKey.plist` 設定不受影響，上述三項快捷鍵亦可隨時於 **「偏好設定 -> 一般」** 一鍵啟用（繁／簡與重複輸出衝突檢查亦統一清空為停用）。
- **彈出選單與安裝精靈同步更新：**
  - **動態隱藏未啟用的 `(Shift)` 選單標籤：** 停用單擊 `Shift` 切換時，桌面浮動語言列、工作列語言選單及 UWP／AppContainer `KeyKeyUIHost.exe` 選單會自動省略 `(Shift)` 提示文字（沿用 `UiHostProtocol` v2 並以向後相容的尾端選用位元組傳遞，完全相容尚未重新開機的既有 UWP 宿主）。
  - **安裝精靈「快速上手」指引同步：** 安裝完成畫面已改為指引首次使用者點按浮動列 `[中/英]` 切換中英文，不再誤導按單擊 `Shift`，並於新安裝設定檔明確寫入安全預設值。
- **重要提示（必須重新啟動 Windows）：** 安裝或升級至 `v1.0.15` 後，**請務必重新啟動 Windows**（或關閉並重開已開啟之應用程式），讓所有系統宿主與應用程式載入新版 KeyKeyWin 引擎與詞庫。
- **升級方式：** 已安裝舊版本的用戶可透過浮動語言列齒輪圖示的 **「檢查更新...」**（或 **「偏好設定 -> 關於 -> 檢查更新」**）或直接執行下方 `KeyKeyWin-Setup-1.0.15.exe` 升級（完整保留 `%APPDATA%\KeyKey` 內的個人詞庫、自訂 `.cin` 碼表與偏好設定），**完成後請重新啟動 Windows**。

### English

- **Non-Intrusive First-Time-User Global Shortcut Defaults:**
  - **Single-`Shift` Chinese/English toggle disabled by default (`IgnoreShiftAsAlphanumericModeToggleKey = true`):** Bare `Shift` taps and IDE shortcuts such as PyCharm / IntelliJ **Double Shift** (*Search Everywhere*) now pass straight through (`*pfEaten = FALSE`) across every input method and mode without stealing focus or flipping input mode.
  - **Global `Ctrl + Alt + S` Simplified Chinese toggle (`ChineseConverterToggleKey = ""`) and `Ctrl + Alt + G` repeat-last-commit (`RepeatLastCommitTextKey = ""`) disabled by default:** Fresh installs no longer claim a global `Ctrl + Alt + S` TSF Preserved Key, preventing accidental switches into Simplified Chinese and keeping `Ctrl + Alt + S` / `Ctrl + Alt + G` free across English and all `.cin` modes (including bundled `NewYale`, Cangjie, Quick, and RelaxHK), while preserving original Yahoo KeyKey `1.1.2528` `_ctrl_opt_*` box-drawing and bracket symbols in Chinese mode of Smart Phonetic, Traditional Phonetic, and Smart Cantonese.
  - **100% preservation for existing users & 1-click opt-in:** Existing `%APPDATA%\KeyKey\com.keykeywin.KeyKey.plist` files are preserved untouched on upgrade, and all three shortcuts remain 1-click opt-ins anytime in **Preferences -> General** (with symmetric collision clearing between the two `Ctrl + Alt + <key>` dropdowns).
- **Popup Menu & Setup Wizard Parity:**
  - **Dynamic `(Shift)` menu label:** Tray, Language Bar, desktop Floating Bar, and UWP/AppContainer `KeyKeyUIHost.exe` menus dynamically omit ` (Shift)` when bare-Shift toggling is disabled (carried as an optional trailing byte on `UiHostProtocol` v2 so pre-reboot UWP hosts stay wire-compatible).
  - **Updated Setup Wizard Quick Start & fresh personalization seeding:** The Step 4 Finish screen now points first-time users to `[中/英]` instead of tapping `Shift` across `zh-HK`, `zh-CN`, and `en`, and fresh setup personalization seeds all three disabled defaults explicitly when absent.
- **Important Reboot Notice:** After installing or upgrading to `v1.0.15`, **please reboot Windows** (or close and reopen already-open apps) so every desktop, browser, and system host loads the updated KeyKeyWin engine and lexicon cleanly.
- **Upgrade Path:** Upgrade via **Floating Bar gear -> Check for Updates...** (or **Preferences -> About -> Check for Updates**) or run `KeyKeyWin-Setup-1.0.15.exe` directly while preserving `%APPDATA%\KeyKey` user data, then **reboot Windows**.

### 下載與校驗 / Downloads & Checksums

- **安裝及一鍵升級程式 / Recommended Installer & Upgrader:** `KeyKeyWin-Setup-1.0.15.exe` (~15.3 MiB, Windows 11 x64 + WOW64)
- **免安裝便攜版 / Portable Archive:** `KeyKeyWin-Portable-1.0.15-win11.zip` (~14.9 MiB)
- **SHA-256 校驗碼 / Checksums:** `SHA256SUMS.txt`

KeyKeyWin created by Keith Li, follow me on [LinkedIn](https://www.linkedin.com/in/keithlihk/) or [keithli.com](https://keithli.com/). MIT License.

**Full Changelog**: https://github.com/keithligh/KeyKeyWin/compare/v1.0.14...v1.0.15
