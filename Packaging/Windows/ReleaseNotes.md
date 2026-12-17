## KeyKey for Windows 11 v1.0.8

本版本以繁體中文與英文雙語發佈版本說明。
KeyKey for Windows 11 publishes bilingual Traditional Chinese and English release notes.

### 繁體中文

- **修復倉頡三代與嚴格 TSF 應用程式（例如 LINE 電腦版）吞字問題：** 修正 `KeyKeyEngineSession::handleVirtualKey` 在 `OnTestKeyDown`（`testOnly = true`）預先宣告攔截所有可列印 ASCII 按鍵，卻於 `OnKeyDown` 退回不處理的契約不一致。改由無副作用的 Rust 預檢介面（`kk_session_test_key` / `EngineSession::test_ov_key`）與 `OnKeyDown` 保持一對一一致，還原原版 Yahoo! KeyKey `1.1.2528` 的 `ImeProcessKey` 放行行為，讓倉頡三代的閒置半形數字（`0..9`）、實體數字鍵盤、未綁定 `-`、`=`、`/`、`@` 等符號的碼表（例如香港倉頡五代與速成五代；倉頡三代本身仍依 `%keyname`/`%endkey` 輸出全形標點），以及通用 `.cin` 與傳統注音中的 `Ctrl+0`、`Ctrl+1`（智慧注音與智慧廣東話仍保留為標點清單快捷鍵）能直接送入 LINE、Chrome、Office 與所有 Windows 11 應用程式，同時完整保留「鬆馳粵拼（RelaxHK）」的閒置數字放行。
- **完全對齊原版 Yahoo! KeyKey `1.1.2528` 倉頡三代與數字鍵盤行為：**
  - **已輸入字根後按主鍵盤數字（候選視窗未開啟）：** 維持原版 `OVIMGeneric.cpp` 行為，發出提示音、保留組字區字根且不送出字根或數字（例如打 `a` 後按 `3` 會嗶聲並保留 `日`）。
  - **實體數字鍵盤（`MOD_NUMLOCK`）：** 閒置半形直接放行；於倉頡、通用 `.cin` 或傳統注音已輸入字根且候選視窗未開啟時，清除字根並直接輸出數字鍵盤字元（不嗶聲，亦不會在傳統注音把數字鍵盤 `1` 誤輸為 `ㄅ`）；候選視窗開啟時仍可直接用數字鍵盤選字。
  - **中文全形模式（`Shift+Space`）：** 閒置時輸入倉頡未攔截之數字、符號或空白鍵，會正確輸出對應全形字元（例如 `０..９`、`－`、`　`）。
  - **聯想詞與標點候選視窗邊界修正：** 按下放行鍵（例如未按 Shift 的數字鍵）時，會在 `OnTestKeyDown` 立即關閉暫時顯示的聯想詞視窗；開啟倉頡替代標點候選視窗（無組字字根）時按 `Backspace` 可直接關閉視窗；傳統注音組字中按無效未移位鍵會正確發出提示音。
- **重要提示（必須重新啟動 Windows）：** 安裝或升級至 `v1.0.8` 後，**請務必重新啟動 Windows**，讓所有系統宿主與應用程式載入新版 KeyKeyWin 引擎。
- **升級方式：** 已安裝舊版本的用戶可透過浮動語言列齒輪圖示的 **「檢查更新...」** 或直接執行下方 `KeyKeyWin-Setup-1.0.8.exe` 升級（完整保留個人詞庫、自訂 `.cin` 碼表與偏好設定），**完成後請重新啟動 Windows**。

### English

- **Fixed Swallowed Digits in Cangjie 3 on Strict TSF/Qt Hosts (e.g., LINE Desktop):** Resolved the `ITfKeyEventSink::OnTestKeyDown` vs. `OnKeyDown` contract mismatch in `KeyKeyEngineSession::handleVirtualKey`, where `testOnly = true` unconditionally returned `*pfEaten = TRUE` for every printable ASCII key even when `OnKeyDown` returned `FALSE` with empty text. `OnTestKeyDown` now probes a non-mutating Rust helper (`kk_session_test_key` / `EngineSession::test_ov_key`) in 1-to-1 agreement with `OnKeyDown`, restoring original Yahoo! KeyKey `1.1.2528` `ImeProcessKey` passthrough so Cangjie 3 idle half-width digits (`0..9`), physical Numpad keys, unbound ASCII symbols (such as `-`, `=`, `/`, `@` in tables like Cangjie 5 HK / Quick 5 HK that do not bind them; Cangjie 3 still maps top-row punctuation through its `%keyname`/`%endkey` table), and `Ctrl+0`/`Ctrl+1` in Generic `.cin` and Traditional Mandarin (while Smart Mandarin and Smart Cantonese keep them bound to `_punctuation_list`) pass straight through in LINE, Chrome, Office, and all Windows 11 apps while preserving RelaxHK idle-digit passthrough.
- **Strict Parity with Original Yahoo! KeyKey `1.1.2528` Cangjie 3 & Numpad Behavior:**
  - **Buffered radicals + top-row digit (no candidate panel open):** Strictly matches `OVIMGeneric.cpp` by beeping, committing nothing, and preserving the buffered reading (e.g., `a` then `3` beeps and keeps `日`).
  - **Physical Numpad (`MOD_NUMLOCK`):** Passes through when idle in half-width mode; discards buffered radicals/Bopomofo without beeping and commits the Numpad character when composing with no candidate panel open (also preventing Numpad `1` from entering `ㄅ` in Traditional Mandarin); continues selecting candidates `1..9` when a modal candidate panel is open.
  - **Chinese Full-Width Mode (`Shift+Space`):** Idle unhandled printable ASCII and `Space` in Cangjie and other input methods now commit full-width characters (`０..９`, `－`, `　`, etc.) matching original Yahoo! KeyKey.
  - **Associated Phrase & Candidate Panel Edge Cases:** Transient Associated Phrase popups dismiss cleanly inside `OnTestKeyDown` before returning `*pfEaten = FALSE` (when TSF hosts skip `OnKeyDown`), pressing `Backspace` on an override-table punctuation popup with an empty reading buffer closes the popup, and Traditional Mandarin beeps on invalid unshifted keys while a Bopomofo reading is buffered.
- **Important Reboot Notice:** After installing or upgrading to `v1.0.8`, **please reboot Windows** so every desktop, browser, and system host loads the updated KeyKeyWin engine cleanly.
- **Upgrade Path:** Upgrade via **Floating Bar gear -> Check for Updates...** (or **Preferences -> About -> Check for Updates**) or run `KeyKeyWin-Setup-1.0.8.exe` directly while preserving `%APPDATA%\KeyKey` user data, then **reboot Windows**.

### 下載與校驗 / Downloads & Checksums

- **安裝及一鍵升級程式 / Recommended Installer & Upgrader:** `KeyKeyWin-Setup-1.0.8.exe` (~14 MiB, Windows 11 x64 + WOW64)
- **免安裝便攜版 / Portable Archive:** `KeyKeyWin-Portable-1.0.8-win11.zip` (~13.9 MiB)
- **SHA-256 校驗碼 / Checksums:** `SHA256SUMS.txt`

KeyKeyWin created by Keith Li, follow me on [LinkedIn](https://www.linkedin.com/in/keithlihk/) or [keithli.com](https://keithli.com/). MIT License.

**Full Changelog**: https://github.com/keithligh/KeyKeyWin/compare/v1.0.7...v1.0.8
