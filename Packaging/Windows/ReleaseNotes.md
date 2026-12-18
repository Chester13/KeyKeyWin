## KeyKey for Windows 11 v1.0.13

本版本以繁體中文與英文雙語發佈版本說明。
KeyKey for Windows 11 publishes bilingual Traditional Chinese and English release notes.

### 繁體中文

- **同步內建 `NewYale v1.0.0` 正式公開版碼表與智慧粵語規則：**
  - **更新 `DataTables/NewYale.cin` 至 `keithligh/NewYale` `v1.0.0`（`1ac9401`）：** 完整收錄 `2,488` 個拼法鍵、`27,050` 個不重複漢字與 `179,651` 筆 `%chardef` 對照（較先前預覽版新增約 19.6K 筆），並於 `THIRD_PARTY_NOTICES.md` 與 `BuildDatabase.py` 鎖定 `v1.0.0` SHA-256 校驗值與學術來源標註。
  - **同步智慧粵語（`SmartCantonese`）預設「新耶魯」連續組字引擎：** 補齊雙分支 1888／1947 歷史香港粵語規則與日常香港習慣拼法，包含 `-o`（對應 `/ou/`，如 `ho` 好、`do` 都）、單 `a` 與長 `aa` 雙分支、`-euh`、`-ueng`／`-uek`（如 `shueng` 想）、`[ong]`／`[ok]`（如 `dong` 東、`lok` 六）、`-ock`／`-ick`／`-uck`／`-eng`／`-un`／`-ut` 與軟顎／喉音 `-om`／`-op`（如 `hom` 磡、`hop` 合），同時維持香港粵拼最低優先排序。
- **反查（Reverse Lookup）提示視窗延長至 10 秒並支援點擊／按鍵即時關閉：**
  - **獨立 10 秒全不透明停留時間：** 將反查與加詞提示視窗（`m_toolTipWindow`）由原本與模式切換共用的 `750 ms` 獨立為 `10,000 ms`（10 秒全不透明後柔和淡出），同時涵蓋桌面原生 TSF 與 UWP／AppContainer（`KeyKeyUIHost.exe`）宿主，讓使用者有充裕時間閱讀並記住反查字根與讀音。
  - **即時互動關閉而不誤殺：** 送字按鍵放開與單純修飾鍵不會提早關掉反查提示；按下下一個輸入／導航鍵、點擊提示框、切換視窗焦點或點擊語言列選項時會立即關閉。
- **中文標點符號全／半形一致性修正：**
  - **修正通用／五代 `.cin` 全形模式 `~` 誤出半形：** 補齊 `generic_chinese_punctuation` 中 `~` -> `～` 與其餘 11 個中文全形符號對照（同時保留半形模式下閒置 `-`、`=`、`/`、`@` 透傳以利輸入日期、網址、電郵與算式），全面涵蓋倉頡五代（香港）、速成五代（香港）、新耶魯、鬆馳粵拼、五筆畫與自訂 `.cin`。
  - **統一四大輸入法分頁的「標點符號樣式」設定與三代組字自動送出：** 偏好設定的 **粵語**、**倉頡**、**速成** 與 **通用** 分頁現均提供「標點符號樣式」（使用全形標點符號／半形標點（逗號與句號除外）／使用半形標點符號），`SmartCantonese` 完整支援行內與閒置半形標點（如 `neihhou,` -> `你好,`），並修正倉頡三代／速成三代在字根緩衝後直接按 `,`／`.` 時自動送出字根與半形標點（如 `a,` -> `日,`）。註：浮動列 `[半]`／`[全]`（`Shift + Space`）控制英數半全形（`123` vs `１２３`），中文標點寬度則由「偏好設定 -> 標點符號樣式」控制。
- **重要提示（必須重新啟動 Windows）：** 安裝或升級至 `v1.0.13` 後，**請務必重新啟動 Windows**（或關閉並重開已開啟之應用程式），讓所有系統宿主與應用程式載入新版 KeyKeyWin 引擎與詞庫。
- **升級方式：** 已安裝舊版本的用戶可透過浮動語言列齒輪圖示的 **「檢查更新...」**（或 **「偏好設定 -> 關於 -> 檢查更新」**）或直接執行下方 `KeyKeyWin-Setup-1.0.13.exe` 升級（完整保留 `%APPDATA%\KeyKey` 內的個人詞庫、自訂 `.cin` 碼表與偏好設定），**完成後請重新啟動 Windows**。

### English

- **Bundled Official `NewYale v1.0.0` Public Release & Synchronized `SmartCantonese` Rules:**
  - **Updated `DataTables/NewYale.cin` to `keithligh/NewYale` `v1.0.0` (`1ac9401`):** Ships all `2,488` spelling keys, `27,050` unique characters, and `179,651` `%chardef` definitions (~19.6K more entries than the pre-release snapshot), with pinned `v1.0.0` SHA-256 verification in `Tools/BuildDatabase.py` and updated citations in `THIRD_PARTY_NOTICES.md`.
  - **Synchronized `SmartCantonese` default `NewYale` phrase decoder:** Added the `v1.0.0` two-branch 1888/1947 historical Cantonese rules and everyday Hong Kong spellings (`-o` for `/ou/` such as `ho` 好 and `do` 都, single-`a` + long-`aa` branches, `-euh`, `-ueng`/`-uek` such as `shueng` 想, `[ong]`/`[ok]` such as `dong` 東 and `lok` 六, `-ock`/`-ick`/`-uck`/`-eng`/`-un`/`-ut`, and velar/glottal `-om`/`-op` such as `hom` 磡 and `hop` 合) while preserving Jyutping lowest-priority ordering.
- **10-Second Reverse-Lookup (`反查`) Tooltip Hold & Smart Dismissal:**
  - **Dedicated 10-second readable hold:** Decoupled reverse-lookup and phrase-marking tooltips (`m_toolTipWindow`) from the `750 ms` mode-switch toast onto a `10,000 ms` (10-second) full-opacity hold before fade-out across both desktop TSF hosts and UWP/AppContainer (`KeyKeyUIHost.exe`).
  - **Immediate dismissal on next action without premature vanish:** Commit key-ups and bare modifier presses never dismiss the tooltip early; pressing the next key, clicking the tooltip, switching focus/context, or using language-bar controls dismisses it immediately.
- **Chinese Punctuation Width Parity (`~ -> ～` & Unified Punctuation Style Controls):**
  - **Fixed full-width `~` outputting half-width `~` in Generic `.cin` tables:** Completed `generic_chinese_punctuation` with `~ -> ～` plus 11 additional full-width symbols (keeping idle Half-Width `-`, `=`, `/`, and `@` passthrough intact for dates, URLs, emails, and equations) across HK Cangjie 5, HK Quick 5, NewYale, RelaxHK, 5-Stroke, and custom `.cin` tables.
  - **Unified Punctuation Style across Cantonese, Cangjie, Quick, and Generic:** Added `UseOverrideTable` support to `SmartCantonese` (idle and inline `neihhou,` -> `你好,`), fixed Gen 3 Cangjie/Quick buffered radical auto-commit (`a,` -> `日,`), and exposed the shared Punctuation Style selector (`Use full-width punctuations` / `Half-width except comma & period` / `Use half-width punctuations`) across **Cantonese**, **Cangjie**, **Quick**, and **Generic** tabs in Preferences. Note: Floating Bar `[半]`/`[全]` (`Shift + Space`) toggles alphanumeric width (`123` vs `１２３`), whereas **Preferences -> Punctuation Style** controls Chinese punctuation width.
- **Important Reboot Notice:** After installing or upgrading to `v1.0.13`, **please reboot Windows** (or close and reopen already-open apps) so every desktop, browser, and system host loads the updated KeyKeyWin engine and lexicon cleanly.
- **Upgrade Path:** Upgrade via **Floating Bar gear -> Check for Updates...** (or **Preferences -> About -> Check for Updates**) or run `KeyKeyWin-Setup-1.0.13.exe` directly while preserving `%APPDATA%\KeyKey` user data, then **reboot Windows**.

### 下載與校驗 / Downloads & Checksums

- **安裝及一鍵升級程式 / Recommended Installer & Upgrader:** `KeyKeyWin-Setup-1.0.13.exe` (~15.5 MiB, Windows 11 x64 + WOW64)
- **免安裝便攜版 / Portable Archive:** `KeyKeyWin-Portable-1.0.13-win11.zip` (~15.1 MiB)
- **SHA-256 校驗碼 / Checksums:** `SHA256SUMS.txt`

KeyKeyWin created by Keith Li, follow me on [LinkedIn](https://www.linkedin.com/in/keithlihk/) or [keithli.com](https://keithli.com/). MIT License.

**Full Changelog**: https://github.com/keithligh/KeyKeyWin/compare/v1.0.12...v1.0.13
