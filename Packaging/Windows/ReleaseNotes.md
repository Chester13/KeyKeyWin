## KeyKey for Windows 11 v1.0.16

本版本以繁體中文與英文雙語發佈版本說明。
KeyKey for Windows 11 publishes bilingual Traditional Chinese and English release notes.

### 繁體中文

- **五筆畫（`Generic-stroke5-cin`）新增 macOS／香港六碼 `jkluio` 右手鍵位（同時支援三組字母鍵位）：**
  - 現可於五筆畫內同時使用標準 `hspnz`、香港粵語順手鍵位 `wsadz`，以及 Apple macOS／香港六碼右手 `jklui`（`j = 一`、`k = 丨`、`l = 丿`、`u = 丶`、`i = 乛`），零設定切換即打即用。
  - `o` 鍵同時作為 `＊`（`*` 不限長度萬用字元，例如 `luoi` -> `分／合`、`ljkoijj` -> `香`），並跟隨「偏好設定 -> 通用 -> 五筆畫」內的「不限長度萬用字元」設定自動啟用或停用。
  - 內建詞庫（`KeyKeyLexicon.klm`）、偏好設定說明文字與安裝精靈輸入法選項已同步更新。
- **五筆畫新增可選 G6 數字小鍵盤單手操作模式（`UseNumpadStrokeKeys`，預設停用）：**
  - 可於 **「偏好設定 -> 通用 -> 五筆畫 -> 數字小鍵盤單手操作（G6 模式）」** 一鍵啟用（此設定區塊僅顯示於五筆畫分頁，預設停用，完全不影響其他輸入法或現有小鍵盤輸出數字行為）。
  - 啟用並開啟 `NumLock` 後即可於數字小鍵盤單手打字與選字：
    - `7 8 9 4 5` 對應五筆畫 `一 丨 丿 丶 乛`（`h s p n z`），`6` 為 `＊`（`*` 萬用字元）。
    - 小數點 `.` 於組字中刪除上一筆畫；鎖定選字時返回組字（若已關閉「打字時同時組字」則收起候選窗並保留字根）；空白狀態直接放行輸出 `.`。
    - `Enter`／空白鍵立即送出首選字；按 `0` 鎖定候選字窗後即可用小鍵盤 `1–9` 選字（已鎖定時再按 `0` 送出目前高亮度候選字）；`+`／`*` 與 `-`／`/` 鎖定並向下／向上翻頁。
    - 空白狀態下未指派的小鍵盤按鍵（`0`、`1`、`2`、`3`、`.`、`+`、`-`、`*`、`/`）直接放行，組字中亦保留主鍵盤上排數字鍵 `1–9` 直接選字。
- **重要提示（必須重新啟動 Windows）：** 安裝或升級至 `v1.0.16` 後，**請務必重新啟動 Windows**（或關閉並重開已開啟之應用程式），讓所有系統宿主與應用程式載入新版 KeyKeyWin 引擎與詞庫。
- **升級方式：** 已安裝舊版本的用戶可透過浮動語言列齒輪圖示的 **「檢查更新...」**（或 **「偏好設定 -> 關於 -> 檢查更新」**）或直接執行下方 `KeyKeyWin-Setup-1.0.16.exe` 升級（完整保留 `%APPDATA%\KeyKey` 內的個人詞庫、自訂 `.cin` 碼表與偏好設定），**完成後請重新啟動 Windows**。

### English

- **5-Stroke (`Generic-stroke5-cin`) Triple Letter Keymap (`hspnz` + `wsadz` + `jkluio`):**
  - 5-Stroke now supports standard `hspnz`, Hong Kong Cantonese `wsadz`, and Apple macOS / HK G6 right-hand `jklui` (`j = 一`, `k = 丨`, `l = 丿`, `u = 丶`, `i = 乛`) simultaneously out of the box with zero mode switching.
  - `o` acts as the `＊` (`*` zero-or-more wildcard, e.g. `luoi` -> `分/合`, `ljkoijj` -> `香`), automatically respecting the **Match zero or more** wildcard setting in **Preferences -> Generic -> 5-Stroke**.
  - Updated in the cooked lexicon (`KeyKeyLexicon.klm`), Preferences subtitle, and Setup Wizard input method selector.
- **Opt-In G6 One-Handed Numpad Mode for 5-Stroke (`UseNumpadStrokeKeys`, disabled by default):**
  - Enable anytime at the top of **Preferences -> Generic -> 5-Stroke -> One-Handed Numpad Mode (G6 Style)** (shown exclusively for 5-Stroke and disabled by default, keeping standard Numpad digit passthrough 100% unchanged across all input methods unless opted in).
  - When enabled with `NumLock` ON:
    - `7 8 9 4 5` input `一 丨 丿 丶 乛` (`h s p n z`), and `6` inputs `＊` (`*` wildcard when configured).
    - `.` (`VK_DECIMAL`) deletes the last stroke during live composition, unlocks locked candidate selection back to live editing (or closes candidates cleanly while preserving strokes when *Auto compose on typing* is off), and passes through when idle.
    - `Enter` / `Space` commits the highlighted candidate immediately; `0` locks the candidate list for `1–9` Numpad selection (or commits the highlighted candidate when already locked); `+` / `*` and `-` / `/` lock and page Down / Up.
    - Idle non-stroke Numpad keys (`0`, `1`, `2`, `3`, `.`, `+`, `-`, `*`, `/`) pass straight through, and main-keyboard top-row `1–9` selection remains active during live composition.
- **Important Reboot Notice:** After installing or upgrading to `v1.0.16`, **please reboot Windows** (or close and reopen already-open apps) so every desktop, browser, and system host loads the updated KeyKeyWin engine and lexicon cleanly.
- **Upgrade Path:** Upgrade via **Floating Bar gear -> Check for Updates...** (or **Preferences -> About -> Check for Updates**) or run `KeyKeyWin-Setup-1.0.16.exe` directly while preserving `%APPDATA%\KeyKey` user data, then **reboot Windows**.

### 下載與校驗 / Downloads & Checksums

- **安裝及一鍵升級程式 / Recommended Installer & Upgrader:** `KeyKeyWin-Setup-1.0.16.exe` (~15.3 MiB, Windows 11 x64 + WOW64)
- **免安裝便攜版 / Portable Archive:** `KeyKeyWin-Portable-1.0.16-win11.zip` (~14.9 MiB)
- **SHA-256 校驗碼 / Checksums:** `SHA256SUMS.txt`

KeyKeyWin created by Keith Li, follow me on [LinkedIn](https://www.linkedin.com/in/keithlihk/) or [keithli.com](https://keithli.com/). MIT License.

**Full Changelog**: https://github.com/keithligh/KeyKeyWin/compare/v1.0.15...v1.0.16
