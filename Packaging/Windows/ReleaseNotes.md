## KeyKey for Windows 11 v1.0.10

本版本以繁體中文與英文雙語發佈版本說明。
KeyKey for Windows 11 publishes bilingual Traditional Chinese and English release notes.

### 繁體中文

- **強化跨磁碟隔離容器、舊版升級相容性與背景清理安全性（`v1.0.9` 後續修正）：**
  - **修正非系統磁碟從 `<= v1.0.8` 升級失敗問題：** 舊版（`<= v1.0.8`）於非系統 NTFS 磁碟區建立的 `<磁碟根目錄>\KeyKeyWin-PendingDelete` 具備繼承權限且未排程於重開機後刪除。`v1.0.10` 檢查到非重解析點且由 `Administrators`、`SYSTEM` 或目前提權管理員擁有的舊版容器時，會先清理其中已解鎖且通過嚴格權限驗證的 `KeyKeyWin-PendingDelete-*` 子資料夾；若清理後容器為空，再透過 `Directory.Delete` 移除並以 `CreateDirectoryW` 原子重建為受保護容器（若期間遭並行重建則重新驗證或拒絕）。若該根目錄容器仍非空或無法使用，則安全退回於檔案所在非重解析父資料夾內建立獨立的 `KeyKeyWin-PendingDelete-*` 子資料夾隔離映射中的 `KeyKeyLexicon.klm`（不排程刪除父資料夾），避免升級中斷。
  - **支援企業群組原則 `NoDefaultAdminOwner=1` 與權限檢查修正：** 無參數 `BuildAdminOnlyDirectorySecurity()` 維持僅含 DACL 以相容現有安裝程式清理；提權狀態下的 `CreateAdminOnlyDirectory` 改於 `CreateDirectoryW` 安全性描述元中明確指派 `Administrators`（或 `SYSTEM`）為擁有者，避免在「物件建立者為預設擁有者」原則下被自家驗證拒絕（僅於 Win32 `1307` `ERROR_INVALID_OWNER` 時退回僅含 DACL）。同時修正 `IsStrictlyAdminAndSystemOwnedAndProtected`，排除僅供繼承（`InheritOnly`）的 `FullControl` 項目，確保目錄本身具備完整控制權限。
  - **統一隔離子資料夾建立與競態重試：** 將安裝與解除安裝流程的隔離子資料夾建立統一至 `TsfHotSwapInterop.CreateProtectedQuarantineChildDirectory`，當背景清理或並行掃描於驗證、建立或建立後驗證期間移除空容器時最多嘗試 3 次（1 次初始嘗試與最多 2 次重試），並保留準確的錯誤上下文（不再吞掉升級過程中的例外）。
  - **強化解除安裝後背景清理（`KeyKeyUninstall.exe`）：** 於派發背景 `powershell.exe` 清理前先預先驗證隔離子資料夾與專用外層 `KeyKeyWin-PendingDelete` 容器，並於每次輪詢以純 `.NET 4.8` BCL（不啟動額外編譯器）驗證擁有者、`Administrators + SYSTEM` 受保護 DACL、非 `InheritOnly` 完整控制、非重解析點與失敗即拒的建立時間戳；將外層空容器刪除移出子資料夾存在判斷以支援暫時鎖定後的重試，並於刪除完成後立即清除追蹤路徑，避免剩餘輪詢期間受 NTFS 建立時間通道效應影響。
- **重要提示（必須重新啟動 Windows）：** 安裝或升級至 `v1.0.10` 後，**請務必重新啟動 Windows**，讓所有系統宿主與應用程式載入新版 KeyKeyWin 引擎。
- **升級方式：** 已安裝舊版本的用戶可透過浮動語言列齒輪圖示的 **「檢查更新...」**（或 **「偏好設定 -> 關於 -> 檢查更新」**）或直接執行下方 `KeyKeyWin-Setup-1.0.10.exe` 升級（完整保留 `%APPDATA%\KeyKey` 內的個人詞庫、自訂 `.cin` 碼表與偏好設定），**完成後請重新啟動 Windows**。

### English

- **Cross-Drive Quarantine Hardening, Legacy Upgrade Compatibility & Deferred Cleanup Fixes (follow-up to `v1.0.9`):**
  - **Fix secondary-drive upgrades from `<= v1.0.8`:** Earlier releases (`<= v1.0.8`) created `<DriveRoot>\KeyKeyWin-PendingDelete` with inherited ACLs and did not schedule the outer folder for reboot deletion. When `v1.0.10` encounters a non-reparse legacy container owned by `Administrators`, `SYSTEM`, or the current elevated admin, it sweeps any unlocked strict-admin `KeyKeyWin-PendingDelete-*` child folders first; if the container is then empty, it deletes it via `Directory.Delete` and atomically recreates it via `CreateDirectoryW` (validating or rejecting any directory concurrently recreated in between). If the root container remains non-empty or unusable while retiring a mapped `KeyKeyLexicon.klm`, `TryRetireLockedFileOnVolume` falls back to a fresh atomic `KeyKeyWin-PendingDelete-*` directory inside the file's non-reparse parent folder (never scheduling the parent directory for reboot deletion) instead of aborting the upgrade.
  - **Enterprise `NoDefaultAdminOwner=1` GPO support & stricter ACL validation:** Parameterless `BuildAdminOnlyDirectorySecurity()` remains DACL-only for setup compatibility, while elevated `CreateAdminOnlyDirectory` now sets an explicit `Administrators` (or `SYSTEM`) owner inside the `CreateDirectoryW` security descriptor (falling back to DACL-only solely on Win32 `1307`, `ERROR_INVALID_OWNER`). `IsStrictlyAdminAndSystemOwnedAndProtected` now excludes `PropagationFlags.InheritOnly` ACEs when verifying `FullControl` so permissions must apply to the container directory itself.
  - **Unified quarantine child creation with retry & post-pin verification:** Consolidated install and uninstall child-directory creation into `TsfHotSwapInterop.CreateProtectedQuarantineChildDirectory` (retiring the duplicated PowerShell branch in `Uninstall-KeyKeyWin.ps1`), performing up to 3 total attempts (1 initial attempt plus up to 2 retries) if a concurrent sweep or detached worker removes an empty container during validation, child creation, or post-pin checks, and surfacing accurate `DirectoryNotFoundException` / upgrade error details without swallowing exceptions.
  - **Hardened detached post-uninstall cleanup (`KeyKeyUninstall.exe`):** Pre-validates both the quarantined child and dedicated `KeyKeyWin-PendingDelete` parent directories before spawning `powershell.exe`, then re-verifies them on every tick using pure `.NET 4.8` BCL (`Administrators` / `SYSTEM` ownership, protected DACL, non-`InheritOnly` `FullControl`, non-reparse, and fail-closed `CreationTimeUtc.Ticks` identity). Decoupled outer empty-container removal from child existence so transient locks retry cleanly within the cleanup window, and cleared tracked paths immediately after deletion to guard against NTFS creation-time tunneling on remaining ticks.
- **Important Reboot Notice:** After installing or upgrading to `v1.0.10`, **please reboot Windows** so every desktop, browser, and system host loads the updated KeyKeyWin engine cleanly.
- **Upgrade Path:** Upgrade via **Floating Bar gear -> Check for Updates...** (or **Preferences -> About -> Check for Updates**) or run `KeyKeyWin-Setup-1.0.10.exe` directly while preserving `%APPDATA%\KeyKey` user data, then **reboot Windows**.

### 下載與校驗 / Downloads & Checksums

- **安裝及一鍵升級程式 / Recommended Installer & Upgrader:** `KeyKeyWin-Setup-1.0.10.exe` (~14 MiB, Windows 11 x64 + WOW64)
- **免安裝便攜版 / Portable Archive:** `KeyKeyWin-Portable-1.0.10-win11.zip` (~13.9 MiB)
- **SHA-256 校驗碼 / Checksums:** `SHA256SUMS.txt`

KeyKeyWin created by Keith Li, follow me on [LinkedIn](https://www.linkedin.com/in/keithlihk/) or [keithli.com](https://keithli.com/). MIT License.

**Full Changelog**: https://github.com/keithligh/KeyKeyWin/compare/v1.0.9...v1.0.10