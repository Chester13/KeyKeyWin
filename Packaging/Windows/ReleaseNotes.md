## KeyKey for Windows 11 v1.0.11

本版本以繁體中文與英文雙語發佈版本說明。
KeyKey for Windows 11 publishes bilingual Traditional Chinese and English release notes.

### 繁體中文

- **四項貼合原版 Yahoo! KeyKey `1.1.2528` 體驗的行為修正（Issues `#3`、`#5`、`#8`）：**
  - **自訂 `.cin` 與倉頡系空白鍵送字修正（Issue `#3`）：** 依原版 `OVIMGeneric` 預設值，新匯入之自訂 `.cin` 碼表預設 `ComposeWhileTyping` 改為 `false`（若碼表本身標註 `%auto_compose` 則以標頭為準，既有個人設定檔維持不變）。同時在 Rust 引擎與偏好設定匯入端統一辨識倉頡系自訂碼表（`*cj*cin`、檔名或標頭含倉頡字樣，或至少 20/24 個標準倉頡 `%keyname` 字根且最長碼長 >= 3，並排除速成／簡易／RelaxHK／筆劃5），套用原版倉頡預設並啟用單頁候選空白鍵送出首字（`SendFirstCandidateWithSpaceWithOnePageList`），修正單頁重碼候選時按空白鍵無法送出首選項的問題（即使啟用即時組字預覽亦適用）。
  - **智慧粵拼（與智慧注音）刪除鍵邊界與選字後游標移動修正（Issue `#3`）：** 當智慧粵拼僅顯示即時候選列（未展開聚焦候選窗）時，`Delete` 鍵不再被當作候選窗排除鍵，改依原版 `OVIMSmartMandarin` 行為處理；組字期間於緩衝區起點按 `Backspace` 或於終點按 `Delete` 時改為取消標記（如有）、發出提示音並攔截該鍵，不再誤刪應用程式內已有文字（`test_ov_key` 維持 1:1 一致）。另將 `MoveCursorAfterSelection` 預設值改為 `!CandidateCursorAtEndOfTargetBlock`（即預設為 `true`），在選字後組字緩衝仍非空時持續更新即時粵拼候選列，並修正已固定單字（如 `kei` 選「奇」）在 `decode_phonetic_run` 誤配至雙音節拆音（`ke-i`）導致後續音節候選錯位的問題，修正輸入如 `keimo` 先選「奇」後無法直接接著選「摩」的流程（既有個人設定檔維持不變）。
  - **智慧粵語 `mo`／`moh` 常用字詞排序修正（Issue `#8`）：** 在 `KeyKeyDbCooker` 建庫流程中對非 HKSCS 之 CJK 擴展 A 區與第二平面以上罕用字加入降權，調高 Rime 省略 `%` 之常用 BMP 主讀音權重，並為高頻構成詞語（>= 25 個獨立詞條）之常見 BMP 單字加入保底分數；於智慧粵語之粵拼／教院式解析器在精確拆音無結果時新增 `-oh -> -o` 口語拼法備援（帶 `-0.30` 懲罰，不影響精確多音節拆音）。`Relaxhk.cin` 維持原貌未作任何更動（`moh` 原已收錄「麼、魔、摩、摸、磨」）。
  - **修正 Windows 11 記事本（Notepad）啟動卡死問題（Issue `#5`）：** 針對同時開啟「顯示浮動語言列」且「啟動時初始模式」設為「中文」時，在多 UI 執行緒 WinUI 3 宿主中發生的跨執行緒視窗鎖死：`NormalizePopupOwnerHwnd` 現要求彈出視窗擁有者必須同時屬於目前處理程序與目前執行緒；`IsCurrentProcessInputForeground` 在同處理程序但焦點／游標位於其他執行緒時回傳 `false`；`ActivateEx` 改透過 `FloatingBarWindow::scheduleDeferredShow` 以非同步計時器（首拍 16 ms）延後顯示浮動語言列，並略過啟動期間同步遠端 `KeyKeyUIHost` 顯示呼叫。
- **重要提示（必須重新啟動 Windows）：** 安裝或升級至 `v1.0.11` 後，**請務必重新啟動 Windows**，讓所有系統宿主與應用程式載入新版 KeyKeyWin 引擎與詞庫。
- **升級方式：** 已安裝舊版本的用戶可透過浮動語言列齒輪圖示的 **「檢查更新...」**（或 **「偏好設定 -> 關於 -> 檢查更新」**）或直接執行下方 `KeyKeyWin-Setup-1.0.11.exe` 升級（完整保留 `%APPDATA%\KeyKey` 內的個人詞庫、自訂 `.cin` 碼表與偏好設定），**完成後請重新啟動 Windows**。

### English

- **Four Original Yahoo! KeyKey `1.1.2528` Parity Fixes (Issues `#3`, `#5`, `#8`):**
  - **Custom `.cin` and Cangjie-like `Space` commit parity (Issue `#3`):** Matched upstream `OVIMGeneric` defaults so newly imported custom `.cin` tables default `ComposeWhileTyping` to `false` (still honoring explicit `%auto_compose` headers and preserving existing per-module plists). Both the Rust engine and Preferences now recognize custom Cangjie-like `.cin` tables (`*cj*cin`, Cangjie/Chajei/Changjie names or headers, or at least 20/24 canonical Cangjie `%keyname` radicals with max key length >= 3, excluding Simplex/Quick/RelaxHK/Stroke5), applying the Cangjie preset and seeding `SendFirstCandidateWithSpaceWithOnePageList = true`, and allowing single-page `Space` commit even when the live preview is shown.
  - **`SmartCantonese` (and `SmartMandarin`) `Delete`/`Backspace` boundary and post-selection cursor flow (Issue `#3`):** Restricted the `SmartCantonese` candidate-panel `Delete` exclusion strictly to when the candidate panel is focused. While composing at the start (`Backspace`) or end (`Delete`) of the buffer, both `SmartCantonese` and `SmartMandarin` now cancel any active mark, beep, and consume the key instead of leaking into the host document (keeping `test_ov_key` strictly 1:1). Restored upstream `OVIMSmartMandarin` default `MoveCursorAfterSelection = !CandidateCursorAtEndOfTargetBlock` (`true`), ensured live Cantonese candidates always refresh after selection while the composing buffer remains non-empty, and fixed `decode_phonetic_run` pin matching so a pinned character (such as 奇 on `kei`) cannot attach to a mismatched multi-syllable split (`ke-i`) and misalign subsequent `slot_raw_spans` (fixing sequential partial selection such as `keimo` -> 奇 -> 摩). Existing user plists remain honored.
  - **`SmartCantonese` `mo` / `moh` ranking (Issue `#8`):** Updated `KeyKeyDbCooker` to penalize rare non-HKSCS CJK Extension-A and Plane-2+ single characters across YuetYam and Rime imports, raise omitted-`%` primary-reading weights for common BMP characters, and apply a constituent-morpheme floor for common BMP characters appearing in at least 25 distinct phrases. Added a `-0.30`-penalized colloquial Hong Kong `-oh -> -o` syllable fallback for `SmartCantonese` `Jyutping` and `EduHK` only when exact parsing returns empty, preserving exact multi-syllable parses and 4-scheme bijection. `Relaxhk.cin` is untouched (`moh` already contains 麼, 魔, 摩, 摸, and 磨).
  - **Fix Windows 11 Notepad startup hang (Issue `#5`):** Resolved a cross-thread window-manager deadlock when Floating Language Bar is enabled with initial input mode set to Chinese in multi-UI-thread WinUI 3 hosts. `NormalizePopupOwnerHwnd` now enforces that popup owners belong to both the current process and the current thread; `IsCurrentProcessInputForeground` returns `false` when another thread in the same process holds `hwndFocus` or `hwndCaret`; and `ActivateEx` now defers floating-bar reveal via `FloatingBarWindow::scheduleDeferredShow` (16 ms initial tick) without synchronous `show()` or remote `KeyKeyUIHost` reveal IPC during activation.
- **Important Reboot Notice:** After installing or upgrading to `v1.0.11`, **please reboot Windows** so every desktop, browser, and system host loads the updated KeyKeyWin engine and lexicon cleanly.
- **Upgrade Path:** Upgrade via **Floating Bar gear -> Check for Updates...** (or **Preferences -> About -> Check for Updates**) or run `KeyKeyWin-Setup-1.0.11.exe` directly while preserving `%APPDATA%\KeyKey` user data, then **reboot Windows**.

### 下載與校驗 / Downloads & Checksums

- **安裝及一鍵升級程式 / Recommended Installer & Upgrader:** `KeyKeyWin-Setup-1.0.11.exe` (~14 MiB, Windows 11 x64 + WOW64)
- **免安裝便攜版 / Portable Archive:** `KeyKeyWin-Portable-1.0.11-win11.zip` (~13.9 MiB)
- **SHA-256 校驗碼 / Checksums:** `SHA256SUMS.txt`

KeyKeyWin created by Keith Li, follow me on [LinkedIn](https://www.linkedin.com/in/keithlihk/) or [keithli.com](https://keithli.com/). MIT License.

**Full Changelog**: https://github.com/keithligh/KeyKeyWin/compare/v1.0.10...v1.0.11