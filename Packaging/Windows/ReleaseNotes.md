## KeyKey for Windows 11 v1.0.12

本版本以繁體中文與英文雙語發佈版本說明。
KeyKey for Windows 11 publishes bilingual Traditional Chinese and English release notes.

### 繁體中文

- **智慧粵語（SmartCantonese）新增預設「新耶魯（NewYale）」跨習慣方案、內建 `NewYale.cin` 單字碼表與香港粵拼最低優先排序：**
  - **內建跨習慣單字碼表 `NewYale.cin`：** 隨附源自獨立開源專案 `keithligh/NewYale` 的 `DataTables/NewYale.cin` 單字碼表（`新耶魯 (NewYale)`），同時涵蓋傳統耶魯、劉錫祥、香港人名／地名習慣拼法、教院、廣東拼音，並將香港粵拼排於最後。
  - **新耶魯成為智慧粵語預設方案並降序排列粵拼：** 智慧粵語預設拼音方案改為**新耶魯（NewYale）**，開箱即內建單步口語懶音容錯（`n/l`、`ng/∅`、`m/ng`、`gw/g`、`kw/k`、`-n/-ng`、`-t/-k`）；偏好設定與安裝精靈全面將 **LSHK 香港粵拼（Jyutping）** 移至最後位置，並透過雙槽位詞典序 Viterbi 動態規劃與重碼粵拼分桶，確保重碼粵拼讀音在新耶魯模式下絕不會蓋過香港原生耶魯／劉錫祥／習慣拼法候選。全新安裝預設將「懶音容錯」（`FuzzyLazySounds`）與「首字母簡拼」（`EnableInitialAbbreviations`）設為停用（既有個人設定檔完整保留）。
- **智慧粵語全面貼近 Google 粵語輸入法（Gboard）與 Rime（rime-cantonese）體驗：**
  - **音節完整性（`-14.0` 拆音門檻）與四層 DAG 候選排序：** 在 Viterbi 拆音中加入 `UNSEPARATED_SYLLABLE_SPLIT_PENALTY`（`-14.0`）並於 DAG 每個 `(start, is_non_fuzzy_single)` 槽位獨立保留最佳未拆分單音節，徹底修正有效單音節（如 `mo`、`moh`、`caang`、`haang`、`cong`）即使在大量個人常用詞庫下亦不會被強行拆成雙字猜測，同時保留明確 `'` 分隔符（如 `haa'ng` -> 下午、`co'ng` -> 錯誤）與非合法單音節口語連寫（如 `maam` -> 唔啱、`msap` -> 五十）。改採四層 DAG 候選排序（完整句 -> 乾淨多音節詞首 -> 所有合法單字與高信心 `>= -5.00` 延後聯想詞組 -> `@CA:` 首字母簡拼與尾音節聯想），並支援對稱劉錫祥／粵拼跨習慣備援、`m <-> ng` 鼻音容錯與尾端選字游標保持。
  - **空白鍵送字預設、分音節預編輯標頭與 `UiHostProtocol` v1/v2 相容性：** 智慧粵語預設空白鍵送出首選／目前候選字（`UseSpaceAsFirstCandidateSelectionKey = true`），候選視窗新增分音節拼音預編輯標頭，同時讓 `KeyKeyUIHost` 線路協議向下相容 v1/v2 訊框（避免升級後尚未重開機之 UWP 程式遺失畫面），安裝完成畫面亦會自動偵測並列出仍載入舊版 `KeyKeyTSF*.dll` 的已開啟程式。
- **原生編譯 C# GUI 安裝流程（消除 Sophos `"Lockdown"` 行為誤報）與 PowerShell `%LIB%`（`CS1668`）防護：**
  - **零腳本／零 LotL 編譯安裝程式：** `KeyKeyWin-Setup-1.0.12.exe` 提權安裝程序改由純 BCL 編譯 C#（`TsfHotSwapInterop.InstallMachinePackage`）直接執行，徹底移除背景隱藏 `powershell.exe`、執行期 `csc.exe` 動態編譯至 `%TEMP%`、`WScript.Shell`（改用原生 Win32 COM `IShellLinkW` 建立捷徑）、WMI `Win32_Process` 查詢（改用內建 `WTSQuerySessionInformationW` 與最低權限 `PROCESS_QUERY_LIMITED_INFORMATION` 備援）以及強制結束 `SearchHost.exe`，消除觸發 Sophos Intercept X *Application Lockdown* 行為攔截的連串動作。
  - **修正 PowerShell 安裝與移除時的 `Invalid search path '%LIB%'`（`CS1668`）報錯：** 於 `Install-KeyKeyWin.ps1`、`Install-KeyKeyWin.cmd`、`Uninstall-KeyKeyWin.ps1`、`KeyKeyUninstall.exe` 與 `Stage-Distribution.ps1` 全面在呼叫 `Add-Type`／`csc.exe` 前暫存並清除 `Env:\LIB`，完成後於 `finally` 完整還原使用者原本的 `$env:LIB`，不再因系統遺留未展開的 `%LIB%` 路徑而中斷安裝。
- **重要提示（必須重新啟動 Windows）：** 安裝或升級至 `v1.0.12` 後，**請務必重新啟動 Windows**，讓所有系統宿主與應用程式載入新版 KeyKeyWin 引擎與詞庫。
- **升級方式：** 已安裝舊版本的用戶可透過浮動語言列齒輪圖示的 **「檢查更新...」**（或 **「偏好設定 -> 關於 -> 檢查更新」**）或直接執行下方 `KeyKeyWin-Setup-1.0.12.exe` 升級（完整保留 `%APPDATA%\KeyKey` 內的個人詞庫、自訂 `.cin` 碼表與偏好設定），**完成後請重新啟動 Windows**。

### English

- **New Multi-Habit `NewYale` Default in `SmartCantonese`, Bundled `NewYale.cin`, and `Jyutping` Lowest-Priority Ordering:**
  - **Bundled `DataTables/NewYale.cin` single-character `.cin` table:** Ships `新耶魯 (NewYale)` from standalone `keithligh/NewYale`, uniting classic Yale, Sidney Lau, traditional Hong Kong personal/place-name spellings, EduHK, and Guangdong romanization with Jyutping ordered last.
  - **`NewYale` default & universal Jyutping demotion:** Made **NewYale** the default romanization scheme in `SmartCantonese` with built-in 1-hop spoken lazy-sound tolerance (`n/l`, `ng/∅`, `m/ng`, `gw/g`, `kw/k`, `-n/-ng`, `-t/-k`), and defaulted `FuzzyLazySounds` and `EnableInitialAbbreviations` to `false` on fresh installs while preserving existing user preferences. Demoted **LSHK Jyutping** to last priority across Preferences dropdowns, Setup wizard presets, and `SmartCantonese` candidate ordering using a 2-slot lexicographic Viterbi DP and colliding-Jyutping candidate bucketing so colliding Jyutping readings never outrank native Hong Kong Yale/Sidney Lau/cross-habit readings under `NewYale`.
- **`SmartCantonese` Gboard & Rime Alignment, `-14.0` Syllable Integrity, 4-Tier DAG Candidates, and `UiHostProtocol` v1/v2 Compatibility:**
  - **Syllable integrity (`-14.0`) & 4-tier DAG candidate ranking:** Added `UNSEPARATED_SYLLABLE_SPLIT_PENALTY` (`-14.0`) and dedicated per-`(start, is_non_fuzzy_single)` DAG retention so attested single syllables (`mo`, `moh`, `caang`, `haang`, `cong`) are never forcibly split into multi-character guesses even under heavy learned user bigrams, while preserving explicit `'` separators (`haa'ng` -> 下午, `co'ng` -> 錯誤) and unattested lazy contractions (`maam` -> 唔啱, `msap` -> 五十). Replaced single-path candidates with a 4-tier DAG order (full-buffer phrases -> clean multi-syllable prefixes -> all valid single-character candidates + high-confidence `>= -5.00` deferred phrases -> `@CA:` initial abbreviations & trailing prefix completions), symmetric Sidney Lau / Jyutping cross-habit fallbacks, `m <-> ng` nasal tolerance, and `was_at_end` cursor stability.
  - **`Space` commit default, preedit syllable header, `UiHostProtocol` v1/v2 & stale-DLL setup notice:** Defaulted `UseSpaceAsFirstCandidateSelectionKey` to `true`, added a formatted syllable preedit header in `CandidateWindow` with backward-compatible `UiHostProtocol` v1/v2 wire decoding for pre-reboot UWP hosts, and updated the Setup Finish screen to detect and list already-open applications holding an older `KeyKeyTSF*.dll`.
- **Native Compiled C# GUI Installer (Eliminating Sophos `"Lockdown"` Behavioral False Positives) & PowerShell `%LIB%` (`CS1668`) Guard:**
  - **Zero-LotL compiled Setup worker:** `KeyKeyWin-Setup-1.0.12.exe` now executes elevated machine installation directly in compiled pure-BCL C# (`TsfHotSwapInterop.InstallMachinePackage`), eliminating hidden `powershell.exe`, runtime `csc.exe` `%TEMP%` compilation, `WScript.Shell` (replaced by native Win32 COM `IShellLinkW`), WMI `Win32_Process` queries (replaced by inbox `WTSQuerySessionInformationW` + least-privilege `PROCESS_QUERY_LIMITED_INFORMATION` fallback), and `SearchHost.exe` process termination that triggered Sophos Intercept X *Application Lockdown* behavioral blocks.
  - **Fixed `Invalid search path '%LIB%'` (`CS1668`) in PowerShell install/uninstall:** Guarded `Add-Type` and `csc.exe` across `Install-KeyKeyWin.ps1`, `Install-KeyKeyWin.cmd`, `Uninstall-KeyKeyWin.ps1`, `KeyKeyUninstall.exe`, and `Stage-Distribution.ps1` by saving, clearing, and restoring `$env:LIB` verbatim in `finally` without suppressing real compiler warnings.
- **Important Reboot Notice:** After installing or upgrading to `v1.0.12`, **please reboot Windows** so every desktop, browser, and system host loads the updated KeyKeyWin engine and lexicon cleanly.
- **Upgrade Path:** Upgrade via **Floating Bar gear -> Check for Updates...** (or **Preferences -> About -> Check for Updates**) or run `KeyKeyWin-Setup-1.0.12.exe` directly while preserving `%APPDATA%\KeyKey` user data, then **reboot Windows**.

### 下載與校驗 / Downloads & Checksums

- **安裝及一鍵升級程式 / Recommended Installer & Upgrader:** `KeyKeyWin-Setup-1.0.12.exe` (~15.3 MiB, Windows 11 x64 + WOW64)
- **免安裝便攜版 / Portable Archive:** `KeyKeyWin-Portable-1.0.12-win11.zip` (~14.8 MiB)
- **SHA-256 校驗碼 / Checksums:** `SHA256SUMS.txt`

KeyKeyWin created by Keith Li, follow me on [LinkedIn](https://www.linkedin.com/in/keithlihk/) or [keithli.com](https://keithli.com/). MIT License.

**Full Changelog**: https://github.com/keithligh/KeyKeyWin/compare/v1.0.11...v1.0.12
