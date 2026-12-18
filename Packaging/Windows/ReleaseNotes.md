## KeyKey for Windows 11 v1.0.14

本版本以繁體中文與英文雙語發佈版本說明。
KeyKey for Windows 11 publishes bilingual Traditional Chinese and English release notes.

### 繁體中文

- **完整保留高密度 `.cin` 精確字根候選字清單（突破舊有 128／256 截斷上限）：**
  - **修正獨立版新耶魯（`Generic-NewYale-cin`）與大型 `.cin` 表格翻頁截斷問題：** 先前在即時組字（`ComposeWhileTyping`）下會於第 `128` 字截斷、鎖定翻頁亦限於 `256` 字，導致 `NewYale v1.0.0` 中 `ji`（740 字）、`chi`／`tsi`／`tsz`／`chee`／`tze`／`tsee`（627 字）、`yun`（473 字，包含位於第 259 位的「媛」）與 `chong`／`tsong`（423 字）等高密度同音字的後半部候選字無法透過翻頁輸入。
  - **精準隔離萬用字元與五筆畫前綴上限：** `lookup_generic_candidates` 現將精確鍵位查詢上限獨立提升至 `4096`（同時涵蓋候選面板 `Delete` 重設排序後的刷新），並完整維持 `*`/`?` 萬用字元（即時 `128`／鎖定 `256`）、香港五筆畫（`Generic-stroke5-cin`）前綴聯想上限與標點自動送出 MRU 探測，零額外效能負擔。
- **浮動語言列 `[符]` 按鈕與標點鍵盤一致關閉反查提示視窗：**
  - 將 `dismissToolTipWindow()` 統一下沉至 `toggleSymbolWindow` 與 `togglePunctuationKeyboard` 開啟路徑，無論透過桌面浮動語言列 `[符]`、UWP／AppContainer（`KeyKeyUIHost.exe`）浮動列 `[符]`、工作列語言選單或快速鍵開啟符號表／標點鍵盤，均可即時收起停留中的 10 秒反查（`反查`）提示框，不再同時重疊顯示。
- **偏好設定完整保留自訂 `.plist` `UseOverrideTable` 設定值：**
  - 當進階使用者於 `.plist` 手動指定非內建預設之 `UseOverrideTable` 標點覆寫表格名稱時，開啟「偏好設定」切換分頁或儲存其他選項不再將其覆寫還原為預設空白；下拉選單項目與多 DPI 版面維持完全不變，且手動點選任一內建樣式仍會立即切換並儲存。
- **重要提示（必須重新啟動 Windows）：** 安裝或升級至 `v1.0.14` 後，**請務必重新啟動 Windows**（或關閉並重開已開啟之應用程式），讓所有系統宿主與應用程式載入新版 KeyKeyWin 引擎與詞庫。
- **升級方式：** 已安裝舊版本的用戶可透過浮動語言列齒輪圖示的 **「檢查更新...」**（或 **「偏好設定 -> 關於 -> 檢查更新」**）或直接執行下方 `KeyKeyWin-Setup-1.0.14.exe` 升級（完整保留 `%APPDATA%\KeyKey` 內的個人詞庫、自訂 `.cin` 碼表與偏好設定），**完成後請重新啟動 Windows**。

### English

- **Full Exact-Key `.cin` Candidate Reachability Past #128 / #256:**
  - **Fixed candidate truncation in standalone `Generic-NewYale-cin` and high-density `.cin` tables:** Previously, live-composed `.cin` tables truncated candidate panels at `128` entries (and locked panels at `256`), leaving tail homophones unreachable in `NewYale v1.0.0` buckets such as `ji` (740 entries), `chi`/`tsi`/`tsz`/`chee`/`tze`/`tsee` (627), `yun` (473, including `媛` at #259), and `chong`/`tsong` (423).
  - **Strict isolation for wildcards, 5-Stroke prefix hits, and punctuation probes:** `lookup_generic_candidates` now preserves exact-key `.cin` candidate buckets up to `4096` (including after pressing `Delete` to reset candidate order), while keeping `*`/`?` wildcards (`128` live / `256` locked), `Generic-stroke5-cin` prefix completions, and `limit = 4` punctuation auto-commit MRU probes strictly bounded.
- **Consistent Reverse-Lookup Tooltip Dismissal on Floating Bar `[符]` & Punctuation Keyboard:**
  - Moved `dismissToolTipWindow()` into `toggleSymbolWindow` and `togglePunctuationKeyboard` on open so clicking `[符]` on either the desktop Floating Bar or UWP/AppContainer `KeyKeyUIHost.exe` Floating Bar dismisses any active 10-second reverse-lookup tooltip cleanly, matching taskbar Language Bar and shortcut behavior.
- **Lossless Preservation of Custom `UseOverrideTable` Entries in Preferences:**
  - Opening Preferences, changing unrelated options, or saving no longer overwrites manually configured non-preset `UseOverrideTable` table IDs in `.plist` files, while keeping all dropdown items and multi-DPI layouts unchanged and allowing explicit selection of any built-in punctuation style preset.
- **Important Reboot Notice:** After installing or upgrading to `v1.0.14`, **please reboot Windows** (or close and reopen already-open apps) so every desktop, browser, and system host loads the updated KeyKeyWin engine and lexicon cleanly.
- **Upgrade Path:** Upgrade via **Floating Bar gear -> Check for Updates...** (or **Preferences -> About -> Check for Updates**) or run `KeyKeyWin-Setup-1.0.14.exe` directly while preserving `%APPDATA%\KeyKey` user data, then **reboot Windows**.

### 下載與校驗 / Downloads & Checksums

- **安裝及一鍵升級程式 / Recommended Installer & Upgrader:** `KeyKeyWin-Setup-1.0.14.exe` (~15.4 MiB, Windows 11 x64 + WOW64)
- **免安裝便攜版 / Portable Archive:** `KeyKeyWin-Portable-1.0.14-win11.zip` (~14.9 MiB)
- **SHA-256 校驗碼 / Checksums:** `SHA256SUMS.txt`

KeyKeyWin created by Keith Li, follow me on [LinkedIn](https://www.linkedin.com/in/keithlihk/) or [keithli.com](https://keithli.com/). MIT License.

**Full Changelog**: https://github.com/keithligh/KeyKeyWin/compare/v1.0.13...v1.0.14
