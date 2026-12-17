## KeyKey for Windows 11 v1.0.6

本版本以繁體中文與英文雙語發佈版本說明。
KeyKey for Windows 11 publishes bilingual Traditional Chinese and English release notes.

### 繁體中文

- **重要提示（必須重新啟動 Windows）：** 安裝或升級至 `v1.0.6` 後，**請務必重新啟動 Windows**，讓所有系統宿主與應用程式載入新版 KeyKeyWin 引擎，以確保浮動語言列與選字窗正常運作。安裝程式介面、偏好設定更新提示及說明文件已同步加入明確重啟提醒。
- **內建並隨附 Keith Li 個人「鬆馳粵拼 (RelaxHK)」(`.cin`)：** 完整收錄作者 Keith Li 個人長期親手修訂的粵拼碼表 `DataTables/Relaxhk.cin`（11,671 筆字根對照），並直接編譯進零複製詞庫 `KeyKeyLexicon.klm`（同時隨安裝包附帶原始 `.cin` 檔）。鬆馳粵拼具備寬鬆拼法容錯，接受多種常見廣東話懶音變體，原生支援即時選字、空白鍵翻頁、常用字置頂（MRU）及字根反查，工作列與浮動語言列會顯示「鬆」字徽章，亦可於安裝精靈及偏好設定內一鍵選用。
- **預設關閉智慧粵語「懶音容錯」與「首字母簡拼」：** 為減少誤配並令標準拼音輸入更精準，智慧粵語（Smart Cantonese）預設改為關閉「懶音容錯 (`FuzzyLazySounds`)」與「首字母簡拼 (`EnableInitialAbbreviations`)」。既有使用者已手動儲存的設定會完整保留；如有需要，隨時可在「偏好設定 -> 粵語」重新勾選啟用。
- **延續 `v1.0.5` 全方位穩定性修復：** 完整保留 Windows 11 工作列搜尋欄（`SearchHost.exe`）、Microsoft Store 及原生 UWP 應用程式（`KeyKeyUIHost.exe`）、Windows 檔案總管搜尋欄切換與浮動語言列穩定度改進，並完整保留 `%APPDATA%\KeyKey` 個人詞庫及同系統速成輸入法。
- **升級方式：** 已安裝舊版本的用戶可透過浮動語言列齒輪圖示的 **「檢查更新...」** 或直接執行下方 `KeyKeyWin-Setup-1.0.6.exe` 升級（完整保留個人詞庫、自訂 `.cin` 碼表與偏好設定），**完成後請重新啟動 Windows**。

### English

- **Important Reboot Notice:** After installing or upgrading to `v1.0.6`, **please reboot Windows** so every desktop, browser, and system host loads the new KeyKeyWin engine cleanly and operates properly. Prominent reboot notices have been added across Setup, Preferences Update prompts, installer output, and documentation.
- **Bundled Keith Li's Personal RelaxHK Cantonese (`鬆馳粵拼`, `DataTables/Relaxhk.cin`):** Includes Keith Li's personal Cantonese `.cin` table (11,671 character definitions), cooked directly into the zero-copy `KeyKeyLexicon.klm` lexicon for instant `Win+Space` switching and full UWP/LPAC compatibility while also bundling the original `DataTables\Relaxhk.cin`. RelaxHK offers relaxed spelling tolerance accepting common Cantonese lazy-sound (`懶音`) variants, live candidates, Space-bar paging, dynamic MRU promotion, reverse lookup, and a `鬆` badge glyph, selectable in both Setup and Preferences.
- **Disabled Smart Cantonese Lazy-Sound Tolerance & Initial Abbreviations by Default:** Smart Cantonese now defaults `FuzzyLazySounds` (`懶音容錯`) and `EnableInitialAbbreviations` (`首字母簡拼`) to OFF for tighter, more predictable standard typing. Existing user-saved preferences are preserved, and either option can be re-enabled anytime under **Preferences -> Cantonese**.
- **Carries Forward All `v1.0.5` Fixes:** Retains all Direct2D DC/DIB Taskbar Search fixes, `KeyKeyUIHost.exe` Microsoft Store / UWP popup support, Windows Explorer Search switching improvements, and non-destructive upgrade preservation of `%APPDATA%\KeyKey` and sibling Quick IMEs.
- **Upgrade Path:** Upgrade via **Floating Bar gear -> Check for Updates...** (or **Preferences -> About -> Check for Updates**) or run `KeyKeyWin-Setup-1.0.6.exe` directly while preserving 100% of `%APPDATA%\KeyKey` user data, then **reboot Windows**.

### 下載與校驗 / Downloads & Checksums

- **安裝及一鍵升級程式 / Recommended Installer & Upgrader:** `KeyKeyWin-Setup-1.0.6.exe` (~14 MiB, Windows 11 x64 + WOW64)
- **免安裝便攜版 / Portable Archive:** `KeyKeyWin-Portable-1.0.6-win11.zip` (~13.5 MiB)
- **SHA-256 校驗碼 / Checksums:** `SHA256SUMS.txt`

KeyKeyWin created by Keith Li, follow me on [LinkedIn](https://www.linkedin.com/in/keithlihk/) or [keithli.com](https://keithli.com/). MIT License.

**Full Changelog**: https://github.com/keithligh/KeyKeyWin/compare/v1.0.5...v1.0.6
