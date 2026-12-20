## KeyKey for Windows 11 v1.0.17

本版本以繁體中文與英文雙語發佈版本說明。
KeyKey for Windows 11 publishes bilingual Traditional Chinese and English release notes.

### 繁體中文

- **全面粵語優先體驗（聯想詞、反查提示、一鍵查詢與詞庫管理）：**
  - **聯想詞（`Shift + 1..9`）：** 內建精選香港粵語常用接續詞（如 `唔` -> `該、該晒、係、好`、`傾` -> `偈、計`、`搭` -> `𨋢`、`睇` -> `吓、戲`、`香` -> `港、港人`），於智慧粵語、新耶魯、鬆馳粵拼、倉頡、速成及五筆畫等所有輸入法全面優先顯示。
  - **反查選單與一鍵查詢（`` `c ``）：** 於 **「偏好設定 -> 一般 -> 字根 / 讀音反查」** 優先排列新耶魯、耶魯、劉錫祥、教院及鬆馳粵拼等粵語目標（預設停用，啟用後顯示所選目標之反查提示，並於智慧粵語內自動隱藏重複的自我反查提示）；`` `c `` 倉頡拆碼反查同步優先呈現香港粵語讀音資訊。
  - **個人詞庫、外觀預覽與舊版簡拼退役：** 更新 **「偏好設定 -> 詞庫」** 預設粵語讀音模式及單字碼表動態字序說明，**「偏好設定 -> 外觀」** 候選字預覽改用香港粵語詞例（`唔該晒`、`唔該`、`唔好意思`），並退役舊版高雜訊單字元 `@CA:`／`粵簡:` 簡拼（唯讀啟動載入時自動過濾，並於首次開啟可寫入個人詞庫時透過 schema v3 遷移自動清除）。
- **智慧粵語新增實驗性首字母簡拼（`EnablePhonologicalAbbreviations`，預設停用）：**
  - 為確保一般全拼打字零干擾，此功能預設為**停用**；有需要可於 **「偏好設定 -> 粵語 -> 首字母簡拼（實驗性，如 mgs → 唔該晒、jhy → 張學友）」** 勾選啟用。
  - 採用 25 符號聲母簡拼索引（`@CI:`，收錄 28,242 組聲母鍵／53,948 條香港粵語 2 至 6 字常用詞），原生支援全部五套粵語拼音方案（預設**新耶魯**、耶魯、劉錫祥、教院、**粵拼嚴格排最後**）及 7 組雙字母聲母（`gw`、`kw`、`ng`、`ch`、`sh`、`ts`、`dz`，例如 `mgs` -> `唔該晒`、`jhy`/`dzhj`/`zhj` -> `張學友`、`gdw`/`gwdw` -> `廣東話`、`chsb`/`tssb`/`csb` -> `叉燒包`）。
  - 內建嚴格單音節防誤觸機制（合法單音節如 `moh`、`fuk`、`haang`、`cong` 絕不劫持成簡拼詞，需加撇號 `f'u'k` 才解鎖 `返屋企`）、六層詞典序 Viterbi 解碼確保全拼及尾音節聯想（如 `sikf` -> `食飯`）永遠優先、即時支援個人自訂詞庫（`@C:`）簡拼查詢、常用度與 `Delete` 刪除候選綁定至標準 `@C:` 詞條、鎖定雙字母聲母詞組後支援精確逐字刪除與雙詞學習，並支援 `Tab` 斷詞分段選字。
- **重要提示（必須重新啟動 Windows）：** 安裝或升級至 `v1.0.17` 後，**請務必重新啟動 Windows**（或關閉並重開已開啟之應用程式），讓所有系統宿主與應用程式載入新版 KeyKeyWin 引擎與詞庫。
- **升級方式：** 已安裝舊版本的用戶可透過浮動語言列齒輪圖示的 **「檢查更新...」**（或 **「偏好設定 -> 關於 -> 檢查更新」**）或直接執行下方 `KeyKeyWin-Setup-1.0.17.exe` 升級（完整保留 `%APPDATA%\KeyKey` 內的個人詞庫、自訂 `.cin` 碼表與偏好設定），**完成後請重新啟動 Windows**。

### English

- **Cantonese-First Experience (Associated Phrases, Reverse Lookup, OneKey & Phrases Tab):**
  - **Associated Phrases (`Shift + 1..9`):** Curated Hong Kong Cantonese colloquial continuations (e.g. `唔` -> `該, 該晒, 係, 好`, `傾` -> `偈, 計`, `搭` -> `𨋢`, `睇` -> `吓, 戲`, `香` -> `港, 港人`) now rank first across every input method including Smart Cantonese, NewYale, RelaxHK, Cangjie, Quick, and 5-Stroke.
  - **Reverse Lookup & OneKey (`` `c ``):** Ordered Cantonese targets (NewYale, Yale, Sidney Lau, EduHK, RelaxHK) first in **Preferences -> General -> Reverse Lookup** (opt-in, disabled by default; suppresses redundant self-lookup inside Smart Cantonese), and updated `` `c `` Cangjie radical lookup to prioritize Cantonese reading metadata ahead of Bopomofo.
  - **User Phrases, Appearance Preview & Legacy Cleanup:** Updated **Preferences -> Phrases** with Cantonese-first default reading mode and dynamic-frequency guidance for `.cin` tables, switched the **Preferences -> Appearance** candidate preview to Hong Kong Cantonese examples (`唔該晒`, `唔該`, `唔好意思`), and retired legacy 1-byte `@CA:` abbreviations (filtered during read-only startup loading and removed automatically via schema-v3 migration on the first writable user database open).
- **Experimental Scheme-Native Cantonese Initial Abbreviations (`EnablePhonologicalAbbreviations`, disabled by default):**
  - **Opt-in only (OFF by default)** to keep standard full-syllable typing completely undisturbed; enable anytime in **Preferences -> Cantonese -> Initial abbreviations (Experimental, e.g. mgs → 唔該晒, jhy → 張學友)**.
  - Powered by a 25-symbol phonological onset index (`@CI:`, 28,242 onset keys / 53,948 Hong Kong Cantonese 2 to 6 character phrases) natively supporting all 5 Cantonese schemes (**NewYale** default, Yale, Sidney Lau, EduHK, and **Jyutping strictly last**) plus 7 digraph onsets (`gw`, `kw`, `ng`, `ch`, `sh`, `ts`, `dz`, e.g. `mgs` -> `唔該晒`, `jhy`/`dzhj`/`zhj` -> `張學友`, `gdw`/`gwdw` -> `廣東話`, `chsb`/`tssb`/`csb` -> `叉燒包`).
  - Enforces hard single-syllable disqualification (attested syllables such as `moh`, `fuk`, `haang`, and `cong` are never hijacked; explicit apostrophe `f'u'k` unlocks `返屋企`), structural 6-tier lexicographic Viterbi ranking so full-syllable and trailing-prefix decodes (`sikf` -> `食飯`) always outrank abbreviations, live custom user `@C:` phrase indexing, canonical `@C:` frequency and `Delete` exclusion persistence, preserved digraph slot spans on pinned candidates, and `Tab` forced-break clause support.
- **Important Reboot Notice:** After installing or upgrading to `v1.0.17`, **please reboot Windows** (or close and reopen already-open apps) so every desktop, browser, and system host loads the updated KeyKeyWin engine and lexicon cleanly.
- **Upgrade Path:** Upgrade via **Floating Bar gear -> Check for Updates...** (or **Preferences -> About -> Check for Updates**) or run `KeyKeyWin-Setup-1.0.17.exe` directly while preserving `%APPDATA%\KeyKey` user data, then **reboot Windows**.

### 下載與校驗 / Downloads & Checksums

- **安裝及一鍵升級程式 / Recommended Installer & Upgrader:** `KeyKeyWin-Setup-1.0.17.exe` (~16.2 MiB, Windows 11 x64 + WOW64)
- **免安裝便攜版 / Portable Archive:** `KeyKeyWin-Portable-1.0.17-win11.zip` (~15.7 MiB)
- **SHA-256 校驗碼 / Checksums:** `SHA256SUMS.txt`

KeyKeyWin created by Keith Li, follow me on [LinkedIn](https://www.linkedin.com/in/keithlihk/) or [keithli.com](https://keithli.com/). MIT License.

**Full Changelog**: https://github.com/keithligh/KeyKeyWin/compare/v1.0.16...v1.0.17
