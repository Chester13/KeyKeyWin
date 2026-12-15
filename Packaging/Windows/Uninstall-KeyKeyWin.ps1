<#
.SYNOPSIS
    Unregisters and removes KeyKey for Windows 11 (TSF).
#>
[CmdletBinding()]
param(
    [string]$InstallDir = "$env:ProgramFiles\KeyKeyWin",
    [switch]$NoElevate,
    [string]$TargetUserSid = "",
    [string]$TargetUserAppData = "",
    [switch]$SkipLanguageListUpdate,
    [switch]$RemoveUserData,
    [string]$QuietSelfExe = "",
    [string]$QuarantineRoot = ""
)

$ErrorActionPreference = "Stop"

$tipClsid = "{B87C6A12-3D49-4B7E-9A51-7F2B4E91C101}"
$tipProfileGuid = "{B87C6A12-3D49-4B7E-9A51-7F2B4E91C102}"
$tipIdHk = "0C04:$tipClsid$tipProfileGuid"
$tipIdTw = "0404:$tipClsid$tipProfileGuid"
$msQuickHkTip = "0C04:{B115690A-EA02-48D5-A231-E3578D2FDF80}{6024B45F-5C54-11D4-B921-0080C882687E}"
$msBopomofoTip = "0404:{B115690A-EA02-48D5-A231-E3578D2FDF80}{B2F9C502-1742-11D4-9790-0080C882687E}"

if (-not ("KeyKeyWinNative.InputTipInterop" -as [type])) {
    Add-Type -Namespace "KeyKeyWinNative" -Name "InputTipInterop" -MemberDefinition @"
[System.Runtime.InteropServices.DllImport("input.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling = true)]
public static extern bool InstallLayoutOrTip(string psz, uint dwFlags);

[System.Runtime.InteropServices.DllImport("input.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling = true)]
public static extern bool InstallLayoutOrTipUserReg(
    string pszUserReg,
    string pszSystemReg,
    string pszSoftwareReg,
    string psz,
    uint dwFlags);
"@
}

if (-not ("KeyKeyWinNative.TsfHotSwapInterop" -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace KeyKeyWinNative
{
    public static class TsfHotSwapInterop
    {
        private static readonly Guid ClsidTfInputProcessorProfiles = new Guid("33C53A50-F456-4884-B049-85FD643ECFED");
        private static readonly Guid ClsidKeyKeyTextService = new Guid("B87C6A12-3D49-4B7E-9A51-7F2B4E91C101");
        private static readonly Guid GuidKeyKeyProfile = new Guid("B87C6A12-3D49-4B7E-9A51-7F2B4E91C102");
        private static readonly Guid GuidTfcatTipKeyboard = new Guid("34745C63-B2F0-4784-8B67-5E12C8701A31");

        private const uint TfProfileTypeInputProcessor = 0x0001;
        private const uint TfRipFlagFreeUnusedLibraries = 0x00000001;
        private const uint TfIppmfForSession = 0x20000000;
        private const uint IlotUninstall = 0x00000001;

        [StructLayout(LayoutKind.Sequential)]
        private struct TF_INPUTPROCESSORPROFILE
        {
            public uint dwProfileType;
            public ushort langid;
            public Guid clsid;
            public Guid guidProfile;
            public Guid catid;
            public IntPtr hklSubstitute;
            public uint dwCaps;
            public IntPtr hkl;
            public uint dwFlags;
        }

        [ComImport]
        [Guid("71C6E74C-0F28-11D8-A82A-00065B84435C")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITfInputProcessorProfileMgr
        {
            [PreserveSig] int ActivateProfile(uint dwProfileType, ushort langid, ref Guid clsid, ref Guid guidProfile, IntPtr hkl, uint dwFlags);
            [PreserveSig] int DeactivateProfile(uint dwProfileType, ushort langid, ref Guid clsid, ref Guid guidProfile, IntPtr hkl, uint dwFlags);
            [PreserveSig] int GetProfile(uint dwProfileType, ushort langid, ref Guid clsid, ref Guid guidProfile, IntPtr hkl, out TF_INPUTPROCESSORPROFILE pProfile);
            [PreserveSig] int EnumProfiles(ushort langid, out IntPtr ppEnum);
            [PreserveSig] int ReleaseInputProcessor(ref Guid rclsid, uint dwFlags);
            [PreserveSig] int RegisterProfile(ref Guid rclsid, ushort langid, ref Guid guidProfile, [MarshalAs(UnmanagedType.LPWStr)] string pchDesc, uint cchDesc, [MarshalAs(UnmanagedType.LPWStr)] string pchIconFile, uint cchFile, uint uIconIndex, IntPtr hklsubstitute, uint dwPreferredLayout, int bEnabledByDefault, uint dwFlags);
            [PreserveSig] int UnregisterProfile(ref Guid rclsid, ushort langid, ref Guid guidProfile, uint dwFlags);
            [PreserveSig] int GetActiveProfile(ref Guid catid, out TF_INPUTPROCESSORPROFILE pProfile);
        }

        [DllImport("input.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool InstallLayoutOrTip(string psz, uint dwFlags);

        private static void RunSta(Action action)
        {
            Thread t = new Thread(() => { try { action(); } catch { } });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join(5000);
        }

        public static int ReleaseActiveKeyKeyTip(string tipIdHk, string tipIdTw)
        {
            int activeLang = 0;
            EventWaitHandle evictEvent = null;
            try
            {
                try
                {
                    var evSec = new EventWaitHandleSecurity();
                    var curUser = WindowsIdentity.GetCurrent().User;
                    if (curUser != null)
                    {
                        evSec.AddAccessRule(new EventWaitHandleAccessRule(
                            curUser, EventWaitHandleRights.FullControl, AccessControlType.Allow));
                    }
                    evSec.AddAccessRule(new EventWaitHandleAccessRule(
                        new SecurityIdentifier("S-1-15-2-1"), EventWaitHandleRights.Synchronize, AccessControlType.Allow));
                    bool createdNew;
                    evictEvent = new EventWaitHandle(
                        true, EventResetMode.ManualReset, @"Local\KeyKeyWin_EvictRuntimeEvent", out createdNew, evSec);
                    evictEvent.Set();
                }
                catch
                {
                    try
                    {
                        evictEvent = new EventWaitHandle(
                            true, EventResetMode.ManualReset, @"Local\KeyKeyWin_EvictRuntimeEvent");
                        evictEvent.Set();
                    }
                    catch { }
                }

                object hotSwapGate = new object();
                int fallbackClaimed = 0;
                int tipHkUninstalled = 0;
                int tipTwUninstalled = 0;
                RunSta(() =>
                {
                    object rawMgr = null;
                    ITfInputProcessorProfileMgr profMgr = null;
                    try
                    {
                        try
                        {
                            Type comType = Type.GetTypeFromCLSID(ClsidTfInputProcessorProfiles, false);
                            if (comType != null)
                            {
                                rawMgr = Activator.CreateInstance(comType);
                                profMgr = rawMgr as ITfInputProcessorProfileMgr;
                            }
                        }
                        catch { }

                        if (Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0)
                        {
                            return;
                        }

                        bool workerGateTaken = false;
                        try
                        {
                            Monitor.TryEnter(hotSwapGate, 1000, ref workerGateTaken);
                            if (!workerGateTaken || Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0)
                            {
                                return;
                            }

                            Guid clsid = ClsidKeyKeyTextService;
                            Guid guidProfile = GuidKeyKeyProfile;
                            if (profMgr != null)
                            {
                                Guid catKeyboard = GuidTfcatTipKeyboard;
                                TF_INPUTPROCESSORPROFILE prof;
                                if (Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0) return;
                                if (profMgr.GetActiveProfile(ref catKeyboard, out prof) == 0 &&
                                    prof.clsid == ClsidKeyKeyTextService &&
                                    Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) == 0)
                                {
                                    int detectedLang = (prof.langid == 0x0404 || prof.langid == 0x0C04) ? (int)prof.langid : 0x0C04;
                                    Interlocked.Exchange(ref activeLang, detectedLang);
                                }
                                if (Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0) return;
                                try { profMgr.DeactivateProfile(TfProfileTypeInputProcessor, 0x0C04, ref clsid, ref guidProfile, IntPtr.Zero, TfIppmfForSession); } catch { }
                                if (Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0) return;
                                try { profMgr.DeactivateProfile(TfProfileTypeInputProcessor, 0x0404, ref clsid, ref guidProfile, IntPtr.Zero, TfIppmfForSession); } catch { }
                            }

                            if (Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0) return;
                            if (Interlocked.CompareExchange(ref tipHkUninstalled, 1, 0) == 0)
                            {
                                try { InstallLayoutOrTip(tipIdHk, IlotUninstall); } catch { }
                            }

                            if (Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0) return;
                            if (Interlocked.CompareExchange(ref tipTwUninstalled, 1, 0) == 0)
                            {
                                try { InstallLayoutOrTip(tipIdTw, IlotUninstall); } catch { }
                            }

                            if (profMgr != null && Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) == 0)
                            {
                                try { profMgr.ReleaseInputProcessor(ref clsid, TfRipFlagFreeUnusedLibraries); } catch { }
                            }
                        }
                        finally
                        {
                            if (workerGateTaken)
                            {
                                Monitor.Exit(hotSwapGate);
                            }
                        }
                    }
                    catch { }
                    finally
                    {
                        if (rawMgr != null) { try { Marshal.ReleaseComObject(rawMgr); } catch { } }
                    }
                });
                Interlocked.Exchange(ref fallbackClaimed, 1);
                bool fallbackGateTaken = false;
                try
                {
                    Monitor.TryEnter(hotSwapGate, 1000, ref fallbackGateTaken);
                    if (fallbackGateTaken)
                    {
                        if (Interlocked.CompareExchange(ref tipHkUninstalled, 1, 0) == 0)
                        {
                            try { InstallLayoutOrTip(tipIdHk, IlotUninstall); } catch { }
                        }
                        if (Interlocked.CompareExchange(ref tipTwUninstalled, 1, 0) == 0)
                        {
                            try { InstallLayoutOrTip(tipIdTw, IlotUninstall); } catch { }
                        }
                    }
                }
                finally
                {
                    if (fallbackGateTaken)
                    {
                        Monitor.Exit(hotSwapGate);
                    }
                }
                Thread.Sleep(120);
            }
            finally
            {
                if (evictEvent != null)
                {
                    try { evictEvent.Reset(); } catch { }
                    try { evictEvent.Dispose(); } catch { }
                }
            }
            return Interlocked.CompareExchange(ref activeLang, 0, 0);
        }
    }
}
"@
}

function Resolve-RoamingAppDataForSid {
    param(
        [string]$Sid
    )
    if ([string]::IsNullOrWhiteSpace($Sid)) {
        return $null
    }

    $callerTokenSid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $isSameSid = [string]::Equals($Sid, $callerTokenSid, [StringComparison]::OrdinalIgnoreCase)
    $userScopedVars = if ($isSameSid) {
        @('USERPROFILE', 'APPDATA', 'LOCALAPPDATA', 'HOME', 'TEMP', 'TMP')
    } else {
        @('USERPROFILE', 'APPDATA', 'LOCALAPPDATA', 'HOME', 'HOMEDRIVE', 'HOMEPATH', 'USERNAME', 'TEMP', 'TMP')
    }
    $rawProfilePath = $null
    $hklm64 = $null
    $profRegKey = $null
    try {
        $hklm64 = [Microsoft.Win32.RegistryKey]::OpenBaseKey(
            [Microsoft.Win32.RegistryHive]::LocalMachine,
            [Microsoft.Win32.RegistryView]::Registry64)
        $profRegKey = $hklm64.OpenSubKey("SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\$Sid", $false)
        if ($profRegKey) {
            $rawProfilePath = [string]$profRegKey.GetValue(
                "ProfileImagePath", $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
        }
    } finally {
        if ($profRegKey) { $profRegKey.Dispose() }
        if ($hklm64) { $hklm64.Dispose() }
    }
    if ([string]::IsNullOrWhiteSpace($rawProfilePath)) {
        return $null
    }

    $expandedProfile = [regex]::Replace(
        $rawProfilePath,
        '%([^%]+)%',
        [System.Text.RegularExpressions.MatchEvaluator]{
            param($m)
            $varName = $m.Groups[1].Value
            if ($userScopedVars -contains $varName.ToUpperInvariant()) {
                return $m.Value
            }
            $val = [Environment]::GetEnvironmentVariable($varName)
            if ($null -ne $val) { return $val }
            return $m.Value
        }
    )
    if ([string]::IsNullOrWhiteSpace($expandedProfile) -or
        ($expandedProfile -match '%') -or
        ($expandedProfile -notmatch '^([A-Za-z]:[\\/]|\\\\[^\\/])')) {
        return $null
    }

    $candidateAppData = $null
    $usfRegKey = [Microsoft.Win32.Registry]::Users.OpenSubKey(
        "$Sid\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders", $false)
    if ($null -eq $usfRegKey -and $isSameSid) {
        $usfRegKey = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey(
            "Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders", $false)
    }
    try {
        if ($usfRegKey) {
            $rawAppData = [string]$usfRegKey.GetValue(
                "AppData", $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
            if (-not [string]::IsNullOrWhiteSpace($rawAppData)) {
                $expandedAppData = [regex]::Replace(
                    $rawAppData,
                    '%([^%]+)%',
                    [System.Text.RegularExpressions.MatchEvaluator]{
                        param($m)
                        $varName = $m.Groups[1].Value
                        if ([string]::Equals($varName, 'USERPROFILE', [StringComparison]::OrdinalIgnoreCase)) {
                            return $expandedProfile
                        }
                        if ($userScopedVars -contains $varName.ToUpperInvariant()) {
                            return $m.Value
                        }
                        $val = [Environment]::GetEnvironmentVariable($varName)
                        if ($null -ne $val) { return $val }
                        return $m.Value
                    }
                )
                if (-not [string]::IsNullOrWhiteSpace($expandedAppData) -and
                    ($expandedAppData -notmatch '%') -and
                    ($expandedAppData -match '^([A-Za-z]:[\\/]|\\\\[^\\/])') -and
                    (Test-Path -LiteralPath $expandedAppData)) {
                    $candidateAppData = $expandedAppData
                }
            }
        }
    } finally {
        if ($usfRegKey) { $usfRegKey.Dispose() }
    }

    if ([string]::IsNullOrWhiteSpace($candidateAppData)) {
        $fallbackAppData = Join-Path $expandedProfile "AppData\Roaming"
        if (Test-Path -LiteralPath $fallbackAppData) {
            $candidateAppData = $fallbackAppData
        }
    }
    return $candidateAppData
}

function Resolve-TargetUserContext {
    param(
        [string]$RequestedSid,
        [string]$RequestedAppData
    )
    $currentSid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value

    if (-not [string]::IsNullOrWhiteSpace($RequestedSid)) {
        if (-not [string]::IsNullOrWhiteSpace($RequestedAppData)) {
            return [pscustomobject]@{
                CurrentSid = $currentSid
                Sid        = $RequestedSid
                AppData    = $RequestedAppData
            }
        }
        if ([string]::Equals($RequestedSid, $currentSid, [StringComparison]::OrdinalIgnoreCase)) {
            $canonicalCurrentAppData = Resolve-RoamingAppDataForSid -Sid $currentSid
            return [pscustomobject]@{
                CurrentSid = $currentSid
                Sid        = $currentSid
                AppData    = $(if (-not [string]::IsNullOrWhiteSpace($canonicalCurrentAppData)) { $canonicalCurrentAppData } else { $env:APPDATA })
            }
        }
        $resolvedForeignAppData = Resolve-RoamingAppDataForSid -Sid $RequestedSid
        if ([string]::IsNullOrWhiteSpace($resolvedForeignAppData)) {
            throw "Cannot resolve Roaming AppData directory for TargetUserSid '$RequestedSid'. Supply -TargetUserAppData explicitly."
        }
        return [pscustomobject]@{
            CurrentSid = $currentSid
            Sid        = $RequestedSid
            AppData    = $resolvedForeignAppData
        }
    }

    if (-not [string]::IsNullOrWhiteSpace($RequestedAppData)) {
        return [pscustomobject]@{
            CurrentSid = $currentSid
            Sid        = $currentSid
            AppData    = $RequestedAppData
        }
    }

    $resolvedSid = $currentSid
    $canonicalCurrentAppData = Resolve-RoamingAppDataForSid -Sid $currentSid
    $resolvedAppData = if (-not [string]::IsNullOrWhiteSpace($canonicalCurrentAppData)) { $canonicalCurrentAppData } else { $env:APPDATA }

    try {
        $mySessionId = [System.Diagnostics.Process]::GetCurrentProcess().SessionId
        $explorer = Get-CimInstance Win32_Process -Filter "Name='explorer.exe' AND SessionId=$mySessionId" -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($explorer) {
            $owner = Invoke-CimMethod -InputObject $explorer -MethodName GetOwnerSid -ErrorAction SilentlyContinue
            if ($owner -and -not [string]::IsNullOrWhiteSpace($owner.Sid) -and $owner.Sid -ne $currentSid) {
                $candidateAppData = Resolve-RoamingAppDataForSid -Sid $owner.Sid
                if (-not [string]::IsNullOrWhiteSpace($candidateAppData)) {
                    $resolvedSid = $owner.Sid
                    $resolvedAppData = $candidateAppData
                }
            }
        }
    } catch {
        # Fall back to the current process token when desktop shell probing is unavailable.
    }

    return [pscustomobject]@{
        CurrentSid = $currentSid
        Sid        = $resolvedSid
        AppData    = $resolvedAppData
    }
}

function Get-KeyKeyOwnedUserProfileLangSubKeys {
    param(
        [Parameter(Mandatory = $true)]
        [Microsoft.Win32.RegistryKey]$UserHiveRoot,
        [Parameter(Mandatory = $true)]
        [string]$TipClsid
    )
    $owned = New-Object System.Collections.Generic.List[string]
    $upKey = $UserHiveRoot.OpenSubKey("Control Panel\International\User Profile", $false)
    if (-not $upKey) {
        return @()
    }
    try {
        foreach ($subName in @($upKey.GetSubKeyNames())) {
            $isHk = ($subName -match '^zh-(Hant-)?(HK|MO)$')
            $isTw = ($subName -match '^zh-(Hant-)?TW$')
            if (-not $isHk -and -not $isTw) {
                continue
            }
            $langSub = $upKey.OpenSubKey($subName, $false)
            if ($langSub) {
                try {
                    foreach ($valName in @($langSub.GetValueNames())) {
                        if ($valName.IndexOf($TipClsid, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                            $owned.Add($subName)
                            break
                        }
                    }
                } finally {
                    $langSub.Dispose()
                }
            }
        }
    } finally {
        $upKey.Dispose()
    }
    return @($owned.ToArray())
}

function Repair-KeyKeyUserHiveLanguageState {
    param(
        [Parameter(Mandatory = $true)]
        [Microsoft.Win32.RegistryKey]$UserHiveRoot,
        [Parameter(Mandatory = $true)]
        [string]$TipClsid,
        [int]$AddedZhHk = 0,
        [int]$AddedZhTw = 0,
        [string]$FallbackHkTip = "",
        [string]$FallbackTwTip = "",
        [string]$ForeignUserSid = "",
        [string[]]$PreRemovedLangSubKeys = @()
    )

    # Clear per-user CTF\TIP\{CLSID} activation state if present.
    try {
        $UserHiveRoot.DeleteSubKeyTree("Software\Microsoft\CTF\TIP\$TipClsid", $false)
    } catch { }

    $upKey = $UserHiveRoot.OpenSubKey("Control Panel\International\User Profile", $true)
    if (-not $upKey) {
        return
    }
    try {
        $imo = [string]$upKey.GetValue("InputMethodOverride", "")
        if (-not [string]::IsNullOrWhiteSpace($imo) -and
            $imo.IndexOf($TipClsid, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            $upKey.DeleteValue("InputMethodOverride", $false)
        }

        $rawLangs = $upKey.GetValue("Languages", $null)
        $langList = @()
        if ($rawLangs -is [string[]]) {
            $langList = @($rawLangs)
        } elseif ($rawLangs -is [string] -and -not [string]::IsNullOrWhiteSpace($rawLangs)) {
            $langList = @($rawLangs)
        }

        $removedLangs = New-Object System.Collections.Generic.List[string]
        $fallbackTargets = New-Object System.Collections.Generic.List[pscustomobject]
        foreach ($subName in @($upKey.GetSubKeyNames())) {
            $isHk = ($subName -match '^zh-(Hant-)?(HK|MO)$')
            $isTw = ($subName -match '^zh-(Hant-)?TW$')
            if (-not $isHk -and -not $isTw) {
                continue
            }
            $langSub = $upKey.OpenSubKey($subName, $true)
            $remainingTips = 0
            $removedKeyKeyTip = $false
            if ($PreRemovedLangSubKeys) {
                foreach ($preSub in $PreRemovedLangSubKeys) {
                    if ([string]::Equals($preSub, $subName, [StringComparison]::OrdinalIgnoreCase)) {
                        $removedKeyKeyTip = $true
                        break
                    }
                }
            }
            if ($langSub) {
                try {
                    foreach ($valName in @($langSub.GetValueNames())) {
                        if ($valName.IndexOf($TipClsid, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                            $langSub.DeleteValue($valName, $false)
                            $removedKeyKeyTip = $true
                        }
                    }
                    foreach ($valName in @($langSub.GetValueNames())) {
                        if ($valName -match '^[0-9A-Fa-f]{4}:') {
                            $remainingTips++
                        }
                    }
                } finally {
                    $langSub.Dispose()
                }
            }

            $canPrune = ($langList.Count -gt 1) -and (($isHk -and $AddedZhHk -eq 1) -or ($isTw -and $AddedZhTw -eq 1))
            if ($remainingTips -eq 0) {
                if ($canPrune) {
                    $removedLangs.Add($subName)
                } elseif ($removedKeyKeyTip) {
                    $fbTip = if ($isHk) { $FallbackHkTip } else { $FallbackTwTip }
                    if (-not [string]::IsNullOrWhiteSpace($fbTip)) {
                        $fallbackTargets.Add([pscustomobject]@{ SubName = $subName; Tip = $fbTip })
                    }
                }
            }
        }

        if ($removedLangs.Count -gt 0 -and $langList.Count -gt 1) {
            $filtered = New-Object System.Collections.Generic.List[string]
            foreach ($l in $langList) {
                $drop = $false
                foreach ($rem in $removedLangs) {
                    if ([string]::Equals($l, $rem, [StringComparison]::OrdinalIgnoreCase)) {
                        $drop = $true
                        break
                    }
                }
                if (-not $drop) {
                    $filtered.Add($l)
                }
            }
            if ($filtered.Count -ge 1 -and $filtered.Count -lt $langList.Count) {
                $upKey.SetValue("Languages", $filtered.ToArray(), [Microsoft.Win32.RegistryValueKind]::MultiString)
                foreach ($rem in $removedLangs) {
                    try { $upKey.DeleteSubKeyTree($rem, $false) } catch { }
                    try {
                        $UserHiveRoot.DeleteSubKeyTree(
                            "Software\Microsoft\Windows\CurrentVersion\Control Panel\International\User Profile\$rem",
                            $false)
                    } catch { }
                }
            }
        }

        foreach ($fb in $fallbackTargets) {
            $langSub = $upKey.OpenSubKey($fb.SubName, $true)
            if ($langSub) {
                try {
                    $langSub.SetValue($fb.Tip, 1, [Microsoft.Win32.RegistryValueKind]::DWord)
                } finally {
                    $langSub.Dispose()
                }
            }
            if (-not [string]::IsNullOrWhiteSpace($ForeignUserSid) -and ("KeyKeyWinNative.InputTipInterop" -as [type])) {
                [void][KeyKeyWinNative.InputTipInterop]::InstallLayoutOrTipUserReg(
                    $ForeignUserSid, "SYSTEM", "SOFTWARE", $fb.Tip, 0x00000020)
            }
        }
    } finally {
        $upKey.Dispose()
    }
}

function Reset-KeyKeyUserDataPermissions {
    param(
        [Parameter(Mandatory = $true)]
        [string]$UserDataDir
    )
    if (-not (Test-Path -LiteralPath $UserDataDir)) {
        return
    }
    & icacls.exe $UserDataDir /remove "*S-1-15-2-1" /T /Q | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "[Uninstall-KeyKeyWin] icacls failed removing AppContainer ACEs from '$UserDataDir' (exit code $LASTEXITCODE). Retaining uninstall entry so cleanup can be retried."
    }
    & icacls.exe $UserDataDir /setintegritylevel "(OI)(CI)M" /T /Q | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "[Uninstall-KeyKeyWin] icacls failed resetting directory integrity level on '$UserDataDir' (exit code $LASTEXITCODE). Retaining uninstall entry so cleanup can be retried."
    }
    # Windows icacls /setintegritylevel "(OI)(CI)M" /T silently skips files that carry an explicit
    # Low Mandatory Level:(NW) label; explicitly reset every preserved file to Medium Mandatory Level.
    $preservedFiles = @(Get-ChildItem -LiteralPath $UserDataDir -Recurse -File -Force -ErrorAction Stop)
    foreach ($f in $preservedFiles) {
        & icacls.exe $f.FullName /setintegritylevel M /Q | Out-Null
        if ($LASTEXITCODE -ne 0) {
            throw "[Uninstall-KeyKeyWin] icacls failed resetting Medium integrity level on preserved file '$($f.FullName)' (exit code $LASTEXITCODE). Retaining uninstall entry so cleanup can be retried."
        }
    }
}

function Restore-KeyKeyCinAssociation {
    param(
        [Parameter(Mandatory = $true)]
        [Microsoft.Win32.RegistryKey]$ClassesRoot,
        [hashtable]$Snapshot = @{}
    )

    try {
        $ClassesRoot.DeleteSubKeyTree("KeyKeyWin.CinFile", $false)
    } catch { }

    $captured = ($Snapshot -and $Snapshot.ContainsKey("Captured") -and ([int]$Snapshot["Captured"] -eq 1))
    $prevProgId = if ($Snapshot -and $Snapshot.ContainsKey("ProgId")) { [string]$Snapshot["ProgId"] } else { "" }
    $prevKeyExisted = if ($captured -and $Snapshot.ContainsKey("KeyExisted")) { [int]$Snapshot["KeyExisted"] } elseif (-not [string]::IsNullOrWhiteSpace($prevProgId)) { 1 } else { 0 }
    $prevOpenWithExisted = if ($captured -and $Snapshot.ContainsKey("OpenWithExisted")) { [int]$Snapshot["OpenWithExisted"] } else { 0 }
    $prevHadContentType = if ($captured -and $Snapshot.ContainsKey("HadContentType")) { [int]$Snapshot["HadContentType"] } else { -1 }
    $prevContentType = if ($Snapshot -and $Snapshot.ContainsKey("ContentType")) { [string]$Snapshot["ContentType"] } else { "" }
    $prevContentTypeKind = if ($Snapshot -and $Snapshot.ContainsKey("ContentTypeKind")) { [Microsoft.Win32.RegistryValueKind]([int]$Snapshot["ContentTypeKind"]) } else { [Microsoft.Win32.RegistryValueKind]::String }
    $prevHadPerceivedType = if ($captured -and $Snapshot.ContainsKey("HadPerceivedType")) { [int]$Snapshot["HadPerceivedType"] } else { 0 }
    $prevPerceivedType = if ($Snapshot -and $Snapshot.ContainsKey("PerceivedType")) { [string]$Snapshot["PerceivedType"] } else { "" }
    $prevPerceivedTypeKind = if ($Snapshot -and $Snapshot.ContainsKey("PerceivedTypeKind")) { [Microsoft.Win32.RegistryValueKind]([int]$Snapshot["PerceivedTypeKind"]) } else { [Microsoft.Win32.RegistryValueKind]::String }

    $cinExtReg = $ClassesRoot.OpenSubKey(".cin", $true)
    if (-not $cinExtReg) {
        return
    }

    $noExpand = [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames
    $deleteCinRoot = $false
    try {
        $owEmpty = $false
        $cinOpenWithKey = $cinExtReg.OpenSubKey("OpenWithProgids", $true)
        if ($cinOpenWithKey) {
            try {
                $cinOpenWithKey.DeleteValue("KeyKeyWin.CinFile", $false)
                if ($cinOpenWithKey.ValueCount -eq 0 -and $cinOpenWithKey.SubKeyCount -eq 0 -and $prevOpenWithExisted -ne 1) {
                    $owEmpty = $true
                }
            } finally {
                $cinOpenWithKey.Dispose()
            }
            if ($owEmpty) {
                try { $cinExtReg.DeleteSubKeyTree("OpenWithProgids", $false) } catch { }
            }
        }

        $currentDefault = [string]$cinExtReg.GetValue("", "", $noExpand)
        $ownedByKeyKeyOrEmpty = [string]::IsNullOrWhiteSpace($currentDefault) -or
            [string]::Equals($currentDefault, "KeyKeyWin.CinFile", [StringComparison]::OrdinalIgnoreCase)

        if ($ownedByKeyKeyOrEmpty) {
            if (-not [string]::IsNullOrWhiteSpace($prevProgId)) {
                $cinExtReg.SetValue("", $prevProgId)
            } else {
                $cinExtReg.DeleteValue("", $false)
            }

            # Restore PerceivedType only if it still holds the value KeyKey wrote (preserve newer third-party edits).
            $curPt = $cinExtReg.GetValue("PerceivedType", $null, $noExpand)
            if ($null -ne $curPt -and [string]::Equals([string]$curPt, "text", [StringComparison]::OrdinalIgnoreCase)) {
                if ($prevHadPerceivedType -eq 1) {
                    $cinExtReg.SetValue("PerceivedType", $prevPerceivedType, $prevPerceivedTypeKind)
                } else {
                    $cinExtReg.DeleteValue("PerceivedType", $false)
                }
            }

            # Restore or remove Content Type only if it still holds KeyKey's text/plain (preserve newer third-party edits);
            # distinguish captured explicit absence (0) from legacy uncaptured installs (-1).
            $curCt = $cinExtReg.GetValue("Content Type", $null, $noExpand)
            if ($null -ne $curCt -and [string]::Equals([string]$curCt, "text/plain", [StringComparison]::OrdinalIgnoreCase)) {
                if ($prevHadContentType -eq 1) {
                    $cinExtReg.SetValue("Content Type", $prevContentType, $prevContentTypeKind)
                } elseif ($prevHadContentType -eq 0 -or ($prevHadContentType -eq -1 -and $prevKeyExisted -eq 0)) {
                    $cinExtReg.DeleteValue("Content Type", $false)
                }
            }
        }

        if ($prevKeyExisted -eq 0 -and $cinExtReg.SubKeyCount -eq 0 -and $cinExtReg.ValueCount -eq 0) {
            $deleteCinRoot = $true
        }
    } finally {
        $cinExtReg.Dispose()
    }

    if ($deleteCinRoot) {
        try { $ClassesRoot.DeleteSubKeyTree(".cin", $false) } catch { }
    }
}

function Clear-UserExplorerCinCache {
    param(
        [Parameter(Mandatory = $true)]
        [Microsoft.Win32.RegistryKey]$UserHiveRoot
    )

    $feKey = $UserHiveRoot.OpenSubKey("Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.cin", $true)
    if (-not $feKey) {
        return
    }
    try {
        $owKey = $feKey.OpenSubKey("OpenWithProgids", $true)
        if ($owKey) {
            try { $owKey.DeleteValue("KeyKeyWin.CinFile", $false) } finally { $owKey.Dispose() }
        }
        $owlKey = $feKey.OpenSubKey("OpenWithList", $true)
        if ($owlKey) {
            try {
                $mru = [string]$owlKey.GetValue("MRUList", "")
                $mruChanged = $false
                foreach ($vName in @($owlKey.GetValueNames())) {
                    if ([string]::Equals($vName, "MRUList", [StringComparison]::OrdinalIgnoreCase)) { continue }
                    $vVal = [string]$owlKey.GetValue($vName, "")
                    if ($vVal.IndexOf("KeyKeyPreferences.exe", [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                        $owlKey.DeleteValue($vName, $false)
                        if ($vName.Length -eq 1 -and $mru.IndexOf($vName, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                            $mru = ($mru.ToCharArray() | Where-Object { -not [string]::Equals([string]$_, $vName, [StringComparison]::OrdinalIgnoreCase) }) -join ""
                            $mruChanged = $true
                        }
                    }
                }
                if ($mruChanged) {
                    $owlKey.SetValue("MRUList", $mru)
                }
            } finally {
                $owlKey.Dispose()
            }
        }
        $ucKey = $feKey.OpenSubKey("UserChoice", $false)
        $deleteUc = $false
        if ($ucKey) {
            try {
                $ucProg = [string]$ucKey.GetValue("ProgId", "")
                if ([string]::Equals($ucProg, "KeyKeyWin.CinFile", [StringComparison]::OrdinalIgnoreCase)) {
                    $deleteUc = $true
                }
            } finally {
                $ucKey.Dispose()
            }
        }
        if ($deleteUc) {
            try { $feKey.DeleteSubKeyTree("UserChoice", $false) } catch { }
        }
    } finally {
        $feKey.Dispose()
    }
}

function Sweep-KeyKeyMachineComAndCtfRegistry {
    param(
        [Parameter(Mandatory = $true)]
        [string]$TipClsid
    )
    $failures = New-Object System.Collections.Generic.List[string]
    foreach ($view in @([Microsoft.Win32.RegistryView]::Registry64, [Microsoft.Win32.RegistryView]::Registry32)) {
        $hklm = $null
        try {
            $hklm = [Microsoft.Win32.RegistryKey]::OpenBaseKey([Microsoft.Win32.RegistryHive]::LocalMachine, $view)
            foreach ($subPath in @("SOFTWARE\Classes\CLSID\$TipClsid", "SOFTWARE\Microsoft\CTF\TIP\$TipClsid")) {
                $probe = $null
                $exists = $false
                try {
                    $probe = $hklm.OpenSubKey($subPath, $false)
                    $exists = ($null -ne $probe)
                } finally {
                    if ($probe) { $probe.Dispose() }
                }
                if ($exists) {
                    try {
                        $hklm.DeleteSubKeyTree($subPath, $false)
                    } catch {
                        $failures.Add("HKLM($view)\$subPath`: $($_.Exception.Message)")
                    }
                }
            }
        } catch {
            $failures.Add("HKLM($view): $($_.Exception.Message)")
        } finally {
            if ($hklm) { $hklm.Dispose() }
        }
    }
    if ($failures.Count -gt 0) {
        throw "[Uninstall-KeyKeyWin] Failed to remove residual COM/CTF registry key(s): $($failures -join '; '). Retaining uninstall entry so cleanup can be retried."
    }
}

function Disable-KeyKeyUserTip {
    param(
        [string]$ResolvedSid
    )
    $currentSid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    if ([string]::Equals($currentSid, $ResolvedSid, [StringComparison]::OrdinalIgnoreCase)) {
        $stateKey = "HKCU:\Software\KeyKeyWin"
        $addedZhHk = 0
        $addedZhTw = 0
        if (Test-Path $stateKey) {
            $props = Get-ItemProperty -Path $stateKey -ErrorAction SilentlyContinue
            if ($props -and $null -ne $props.AddedZhHkLanguageEntry) {
                $addedZhHk = [int]$props.AddedZhHkLanguageEntry
            }
            if ($props -and $null -ne $props.AddedZhTwLanguageEntry) {
                $addedZhTw = [int]$props.AddedZhTwLanguageEntry
            }
        }

        $preOwnedCurrent = @(Get-KeyKeyOwnedUserProfileLangSubKeys -UserHiveRoot ([Microsoft.Win32.Registry]::CurrentUser) -TipClsid $tipClsid)
        try {
            [void][KeyKeyWinNative.TsfHotSwapInterop]::ReleaseActiveKeyKeyTip($tipIdHk, $tipIdTw)
        } catch {
            [void][KeyKeyWinNative.InputTipInterop]::InstallLayoutOrTip($tipIdHk, 1)
            [void][KeyKeyWinNative.InputTipInterop]::InstallLayoutOrTip($tipIdTw, 1)
        }

        if (Get-Command Get-WinUserLanguageList -ErrorAction SilentlyContinue) {
            $langList = Get-WinUserLanguageList
            $modified = $false
            for ($idx = $langList.Count - 1; $idx -ge 0; $idx--) {
                $entry = $langList[$idx]
                if ($entry.LanguageTag -match '^zh-(Hant-)?(HK|MO)$') {
                    for ($t = $entry.InputMethodTips.Count - 1; $t -ge 0; $t--) {
                        if ([string]::Equals($entry.InputMethodTips[$t], $tipIdHk, [StringComparison]::OrdinalIgnoreCase)) {
                            $entry.InputMethodTips.RemoveAt($t)
                            $modified = $true
                        }
                    }
                    if ($entry.InputMethodTips.Count -eq 0) {
                        if ($addedZhHk -eq 1 -and $langList.Count -gt 1) {
                            $langList.RemoveAt($idx)
                        } else {
                            $entry.InputMethodTips.Add($msQuickHkTip)
                        }
                        $modified = $true
                    }
                } elseif ($entry.LanguageTag -match '^zh-(Hant-)?TW$') {
                    for ($t = $entry.InputMethodTips.Count - 1; $t -ge 0; $t--) {
                        if ([string]::Equals($entry.InputMethodTips[$t], $tipIdTw, [StringComparison]::OrdinalIgnoreCase)) {
                            $entry.InputMethodTips.RemoveAt($t)
                            $modified = $true
                        }
                    }
                    if ($entry.InputMethodTips.Count -eq 0) {
                        if ($addedZhTw -eq 1 -and $langList.Count -gt 1) {
                            $langList.RemoveAt($idx)
                        } else {
                            $entry.InputMethodTips.Add($msBopomofoTip)
                        }
                        $modified = $true
                    }
                }
            }
            if ($modified) {
                Set-WinUserLanguageList -LanguageList $langList -Force -WarningAction SilentlyContinue
            }
        }
        Repair-KeyKeyUserHiveLanguageState `
            -UserHiveRoot ([Microsoft.Win32.Registry]::CurrentUser) `
            -TipClsid $tipClsid `
            -AddedZhHk $addedZhHk `
            -AddedZhTw $addedZhTw `
            -FallbackHkTip $msQuickHkTip `
            -FallbackTwTip $msBopomofoTip `
            -PreRemovedLangSubKeys $preOwnedCurrent
        # Remove the added-language marker only after language repair succeeds so retries preserve it.
        if (Test-Path $stateKey) {
            Remove-Item -Path $stateKey -Recurse -Force -ErrorAction SilentlyContinue
        }
    } elseif (-not [string]::IsNullOrWhiteSpace($ResolvedSid) -and (Test-Path "Registry::HKEY_USERS\$ResolvedSid")) {
        $stateKey = "Registry::HKEY_USERS\$ResolvedSid\Software\KeyKeyWin"
        $addedZhHk = 0
        $addedZhTw = 0
        if (Test-Path $stateKey) {
            $props = Get-ItemProperty -Path $stateKey -ErrorAction SilentlyContinue
            if ($props -and $null -ne $props.AddedZhHkLanguageEntry) {
                $addedZhHk = [int]$props.AddedZhHkLanguageEntry
            }
            if ($props -and $null -ne $props.AddedZhTwLanguageEntry) {
                $addedZhTw = [int]$props.AddedZhTwLanguageEntry
            }
        }
        # Snapshot KeyKey-owned language subkeys BEFORE InstallLayoutOrTipUserReg deletes KeyKey's TIP values,
        # so sole/kept zh-HK or zh-TW languages still receive a fallback TIP without touching unrelated empty entries.
        $userHiveKey = [Microsoft.Win32.Registry]::Users.OpenSubKey($ResolvedSid, $true)
        if ($userHiveKey) {
            try {
                $preOwned = @(Get-KeyKeyOwnedUserProfileLangSubKeys -UserHiveRoot $userHiveKey -TipClsid $tipClsid)
                # Set-WinUserLanguageList only mutates the calling token; InstallLayoutOrTipUserReg disables the TIP directly in HKEY_USERS\<SID>
                # using bare hive-relative subkeys and ILOT_UNINSTALL | ILOT_NOAPPLYTOCURRENTSESSION (0x21).
                [void][KeyKeyWinNative.InputTipInterop]::InstallLayoutOrTipUserReg($ResolvedSid, "SYSTEM", "SOFTWARE", $tipIdHk, 0x00000021)
                [void][KeyKeyWinNative.InputTipInterop]::InstallLayoutOrTipUserReg($ResolvedSid, "SYSTEM", "SOFTWARE", $tipIdTw, 0x00000021)
                Repair-KeyKeyUserHiveLanguageState `
                    -UserHiveRoot $userHiveKey `
                    -TipClsid $tipClsid `
                    -AddedZhHk $addedZhHk `
                    -AddedZhTw $addedZhTw `
                    -FallbackHkTip $msQuickHkTip `
                    -FallbackTwTip $msBopomofoTip `
                    -ForeignUserSid $ResolvedSid `
                    -PreRemovedLangSubKeys $preOwned
            } finally {
                $userHiveKey.Dispose()
            }
        } else {
            [void][KeyKeyWinNative.InputTipInterop]::InstallLayoutOrTipUserReg($ResolvedSid, "SYSTEM", "SOFTWARE", $tipIdHk, 0x00000021)
            [void][KeyKeyWinNative.InputTipInterop]::InstallLayoutOrTipUserReg($ResolvedSid, "SYSTEM", "SOFTWARE", $tipIdTw, 0x00000021)
        }
        if (Test-Path $stateKey) {
            Remove-Item -Path $stateKey -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
}

$explicitInstallDir = $PSBoundParameters.ContainsKey('InstallDir')
if ($explicitInstallDir -and -not [string]::IsNullOrWhiteSpace($InstallDir)) {
    $InstallDir = [System.IO.Path]::GetFullPath($InstallDir)
    if ($InstallDir.Length -gt 3) {
        $InstallDir = $InstallDir.TrimEnd('\', '/')
    }
}

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $isAdmin) {
    if ($NoElevate) {
        throw "Administrator privileges are required to unregister Windows 11 TSF DLLs."
    }
    $callerSid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $hasExplicitSid = -not [string]::IsNullOrWhiteSpace($TargetUserSid)
    $hasExplicitAppData = -not [string]::IsNullOrWhiteSpace($TargetUserAppData)
    $effectiveSid = if ($hasExplicitSid) { $TargetUserSid } else { $callerSid }
    $parentOwnsTarget = [string]::Equals($effectiveSid, $callerSid, [StringComparison]::OrdinalIgnoreCase)

    $argList = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -TargetUserSid `"$effectiveSid`""
    if ($hasExplicitAppData) {
        $argList += " -TargetUserAppData `"$TargetUserAppData`""
    } elseif ($parentOwnsTarget) {
        $callerCanonicalAppData = Resolve-RoamingAppDataForSid -Sid $callerSid
        $effectiveCallerAppData = if (-not [string]::IsNullOrWhiteSpace($callerCanonicalAppData)) { $callerCanonicalAppData } else { $env:APPDATA }
        $argList += " -TargetUserAppData `"$effectiveCallerAppData`""
    }
    if ($SkipLanguageListUpdate -or $parentOwnsTarget) {
        $argList += " -SkipLanguageListUpdate"
    }
    if ($explicitInstallDir) {
        $argList += " -InstallDir `"$InstallDir`""
    }
    if (-not [string]::IsNullOrWhiteSpace($QuarantineRoot)) {
        $argList += " -QuarantineRoot `"$QuarantineRoot`""
    }
    if ($RemoveUserData) {
        $argList += " -RemoveUserData"
    }
    $elevated = Start-Process -FilePath "powershell.exe" -Verb RunAs -ArgumentList $argList -Wait -PassThru
    if ($elevated.ExitCode -ne 0) {
        exit $elevated.ExitCode
    }
    if (-not $SkipLanguageListUpdate -and $parentOwnsTarget) {
        Disable-KeyKeyUserTip -ResolvedSid $effectiveSid
    }
    exit 0
}

$uninstKey = "HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\KeyKeyWin"
$runtimeDir = $null
$regInstallLocation = $null
$cinSnapshot = @{}
$hklm64ReadUninst = $null
$uninstRegRead = $null
try {
    $hklm64ReadUninst = [Microsoft.Win32.RegistryKey]::OpenBaseKey(
        [Microsoft.Win32.RegistryHive]::LocalMachine,
        [Microsoft.Win32.RegistryView]::Registry64)
    $uninstRegRead = $hklm64ReadUninst.OpenSubKey("Software\Microsoft\Windows\CurrentVersion\Uninstall\KeyKeyWin", $false)
    if ($uninstRegRead) {
        $noExpand = [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames
        $rtVal = [string]$uninstRegRead.GetValue("ActiveRuntimeDir", "")
        if (-not [string]::IsNullOrWhiteSpace($rtVal)) { $runtimeDir = $rtVal }
        $locVal = [string]$uninstRegRead.GetValue("InstallLocation", "")
        if (-not [string]::IsNullOrWhiteSpace($locVal)) { $regInstallLocation = $locVal }
        foreach ($pair in @(
            @("PreviousCinSnapshotCaptured", "Captured", $true),
            @("PreviousCinKeyExisted", "KeyExisted", $true),
            @("PreviousCinProgId", "ProgId", $false),
            @("PreviousCinHadContentType", "HadContentType", $true),
            @("PreviousCinContentType", "ContentType", $false),
            @("PreviousCinContentTypeKind", "ContentTypeKind", $true),
            @("PreviousCinHadPerceivedType", "HadPerceivedType", $true),
            @("PreviousCinPerceivedType", "PerceivedType", $false),
            @("PreviousCinPerceivedTypeKind", "PerceivedTypeKind", $true),
            @("PreviousCinOpenWithExisted", "OpenWithExisted", $true)
        )) {
            $rawVal = $uninstRegRead.GetValue($pair[0], $null, $noExpand)
            if ($null -ne $rawVal) {
                $cinSnapshot[$pair[1]] = if ($pair[2]) { [int]$rawVal } else { [string]$rawVal }
            }
        }
    }
} finally {
    if ($uninstRegRead) { $uninstRegRead.Dispose() }
    if ($hklm64ReadUninst) { $hklm64ReadUninst.Dispose() }
}

if (-not $explicitInstallDir -and -not [string]::IsNullOrWhiteSpace($regInstallLocation)) {
    $InstallDir = $regInstallLocation
}
if (-not [string]::IsNullOrWhiteSpace($InstallDir)) {
    $InstallDir = [System.IO.Path]::GetFullPath($InstallDir)
    if ($InstallDir.Length -gt 3) {
        $InstallDir = $InstallDir.TrimEnd('\', '/')
    }
}

$regsvr64 = Join-Path $env:SystemRoot "System32\regsvr32.exe"
$regsvr32 = Join-Path $env:SystemRoot "SysWOW64\regsvr32.exe"

$dll64List = @()
$dll32List = @()
if ($runtimeDir -and (Test-Path $runtimeDir)) {
    $dll64List += Join-Path $runtimeDir "KeyKeyTSF64.dll"
    $dll32List += Join-Path $runtimeDir "KeyKeyTSF32.dll"
}
if ($InstallDir -and (Test-Path $InstallDir)) {
    $dll64List += (Get-ChildItem $InstallDir -Recurse -Filter "KeyKeyTSF64.dll" -ErrorAction SilentlyContinue | Select-Object -ExpandProperty FullName)
    $dll32List += (Get-ChildItem $InstallDir -Recurse -Filter "KeyKeyTSF32.dll" -ErrorAction SilentlyContinue | Select-Object -ExpandProperty FullName)
}

# Resolve target user and disable the user TIP before regsvr32 /u removes HKLM TSF profile metadata (reverse of install order).
$targetCtx = Resolve-TargetUserContext -RequestedSid $TargetUserSid -RequestedAppData $TargetUserAppData
if (-not $SkipLanguageListUpdate) {
    Disable-KeyKeyUserTip -ResolvedSid $targetCtx.Sid
}

foreach ($d in ($dll64List | Where-Object { $_ } | Select-Object -Unique)) {
    if (Test-Path $d) {
        $proc = Start-Process -FilePath $regsvr64 -ArgumentList "/s /u `"$d`"" -Wait -PassThru
        if ($proc.ExitCode -ne 0) {
            throw "[Uninstall-KeyKeyWin] Failed to unregister 64-bit TSF DLL '$d' (regsvr32 exit code $($proc.ExitCode)). Aborting before deleting files or uninstall metadata."
        }
    }
}
foreach ($d in ($dll32List | Where-Object { $_ } | Select-Object -Unique)) {
    if (Test-Path $d) {
        if (-not (Test-Path $regsvr32)) {
            throw "[Uninstall-KeyKeyWin] Cannot unregister 32-bit TSF DLL '$d' because '$regsvr32' was not found."
        }
        $proc = Start-Process -FilePath $regsvr32 -ArgumentList "/s /u `"$d`"" -Wait -PassThru
        if ($proc.ExitCode -ne 0) {
            throw "[Uninstall-KeyKeyWin] Failed to unregister 32-bit TSF DLL '$d' (regsvr32 exit code $($proc.ExitCode)). Aborting before deleting files or uninstall metadata."
        }
    }
}

# Remove any residual CLSID or CTF\TIP\{CLSID} skeleton keys on both 64-bit and 32-bit views
# (also recovers cleanly if a TSF DLL file was deleted before running uninstall).
Sweep-KeyKeyMachineComAndCtfRegistry -TipClsid $tipClsid

function Stop-InstalledKeyKeyPreferences {
    param([string]$RootInstallDir)
    if ([string]::IsNullOrWhiteSpace($RootInstallDir)) {
        return
    }
    $prefix = $RootInstallDir.TrimEnd('\', '/') + "\"
    Get-Process -Name "KeyKeyPreferences" -ErrorAction SilentlyContinue | ForEach-Object {
        $pPath = $null
        try { $pPath = $_.MainModule.FileName } catch { }
        if (-not [string]::IsNullOrWhiteSpace($pPath) -and
            $pPath.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
            try {
                if ($_.CloseMainWindow()) {
                    [void]$_.WaitForExit(1500)
                }
                if (-not $_.HasExited) {
                    Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue
                    [void]$_.WaitForExit(1000)
                }
            } catch { }
        }
    }
}

Stop-InstalledKeyKeyPreferences -RootInstallDir $InstallDir

# Revoke KeyKey-added ALL APPLICATION PACKAGES (S-1-15-2-1) ACEs and reset Mandatory Integrity Level
# to Medium (including per-file Medium-IL) on %APPDATA%\KeyKey. Preserve user .plist, .db, and .cin files unless -RemoveUserData is explicitly set.
$userDataDir = Join-Path $targetCtx.AppData "KeyKey"
$userDataExisted = Test-Path -LiteralPath $userDataDir
$userDataRemoved = $false
if ($userDataExisted) {
    if ($RemoveUserData) {
        & icacls.exe $userDataDir /remove "*S-1-15-2-1" /T /C /Q | Out-Null
        if (-not [string]::Equals((Split-Path -Leaf $userDataDir), "KeyKey", [StringComparison]::OrdinalIgnoreCase)) {
            throw "[Uninstall-KeyKeyWin] Refusing to remove unexpected user data path '$userDataDir'. Retaining uninstall entry so cleanup can be retried."
        }
        try {
            Remove-Item -LiteralPath $userDataDir -Recurse -Force -ErrorAction Stop
        } catch {
            throw "[Uninstall-KeyKeyWin] Failed to remove user data directory '$userDataDir': $($_.Exception.Message). Close applications holding KeyKey user databases and retry uninstall; retaining uninstall entry so cleanup can be retried."
        }
        if (Test-Path -LiteralPath $userDataDir) {
            throw "[Uninstall-KeyKeyWin] User data directory '$userDataDir' still exists after removal attempt. Retaining uninstall entry so cleanup can be retried."
        }
        $userDataRemoved = $true
    } else {
        Reset-KeyKeyUserDataPermissions -UserDataDir $userDataDir
    }
}
if ($RemoveUserData -and -not [string]::IsNullOrWhiteSpace($targetCtx.AppData)) {
    try {
        $appDataParent = Split-Path -Parent $targetCtx.AppData
        if (-not [string]::IsNullOrWhiteSpace($appDataParent)) {
            $localTempFallback = Join-Path $appDataParent "Local\Temp\KeyKeyAppContainer"
            if (Test-Path -LiteralPath $localTempFallback) {
                Remove-Item -LiteralPath $localTempFallback -Recurse -Force -ErrorAction SilentlyContinue
            }
            $pkgRoot = Join-Path $appDataParent "Local\Packages"
            if (Test-Path -LiteralPath $pkgRoot) {
                Get-ChildItem -LiteralPath $pkgRoot -Directory -ErrorAction SilentlyContinue | ForEach-Object {
                    $acFallback = Join-Path $_.FullName "AC\Temp\KeyKeyAppContainer"
                    if (Test-Path -LiteralPath $acFallback) {
                        Remove-Item -LiteralPath $acFallback -Recurse -Force -ErrorAction SilentlyContinue
                    }
                }
            }
        }
    } catch { }
}

$startMenuDir = Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\KeyKey"
if (Test-Path $startMenuDir) {
    Remove-Item -Path $startMenuDir -Recurse -Force -ErrorAction SilentlyContinue
}

# Clean up Windows Explorer .cin association (64-bit HKLM) and user-scoped FileExts\.cin cache.
$hklm64Cin = $null
$classesSub = $null
try {
    $hklm64Cin = [Microsoft.Win32.RegistryKey]::OpenBaseKey(
        [Microsoft.Win32.RegistryHive]::LocalMachine,
        [Microsoft.Win32.RegistryView]::Registry64)
    $classesSub = $hklm64Cin.OpenSubKey("Software\Classes", $true)
    if ($classesSub) {
        Restore-KeyKeyCinAssociation -ClassesRoot $classesSub -Snapshot $cinSnapshot
    }
} finally {
    if ($classesSub) { $classesSub.Dispose() }
    if ($hklm64Cin) { $hklm64Cin.Dispose() }
}
if (-not [string]::IsNullOrWhiteSpace($targetCtx.Sid)) {
    $userHiveForCin = $null
    try {
        $userHiveForCin = if ([string]::Equals($targetCtx.Sid, $targetCtx.CurrentSid, [StringComparison]::OrdinalIgnoreCase)) {
            [Microsoft.Win32.Registry]::CurrentUser
        } else {
            [Microsoft.Win32.Registry]::Users.OpenSubKey($targetCtx.Sid, $true)
        }
        if ($userHiveForCin) {
            Clear-UserExplorerCinCache -UserHiveRoot $userHiveForCin
        }
    } finally {
        if ($userHiveForCin -and -not [string]::Equals($targetCtx.Sid, $targetCtx.CurrentSid, [StringComparison]::OrdinalIgnoreCase)) {
            $userHiveForCin.Dispose()
        }
    }
}
if (-not ("KeyKeyWinNative.ShellAssocInterop" -as [type])) {
    Add-Type -Namespace "KeyKeyWinNative" -Name "ShellAssocInterop" -MemberDefinition @"
[System.Runtime.InteropServices.DllImport("shell32.dll")]
public static extern void SHChangeNotify(int wEventId, uint uFlags, System.IntPtr dwItem1, System.IntPtr dwItem2);
"@
}
[KeyKeyWinNative.ShellAssocInterop]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)

# Sweep only stale (>10 min old) unlocked ProgramData\KeyKeyWin-Uninst-* folders not owned by any running uninstaller.
try {
    $selfScriptDir = [System.IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\', '/')
    $staleCutoff = (Get-Date).ToUniversalTime().AddMinutes(-10)
    $activeUninstDirs = New-Object System.Collections.Generic.List[string]
    Get-Process -Name "KeyKeyUninstall" -ErrorAction SilentlyContinue | ForEach-Object {
        try {
            $mPath = $_.MainModule.FileName
            if (-not [string]::IsNullOrWhiteSpace($mPath)) {
                $activeUninstDirs.Add([System.IO.Path]::GetDirectoryName([System.IO.Path]::GetFullPath($mPath)).TrimEnd('\', '/'))
            }
        } catch { }
    }
    Get-ChildItem -LiteralPath $env:ProgramData -Directory -Filter "KeyKeyWin-Uninst-*" -ErrorAction SilentlyContinue | ForEach-Object {
        $candFull = [System.IO.Path]::GetFullPath($_.FullName).TrimEnd('\', '/')
        if ([string]::Equals($candFull, $selfScriptDir, [StringComparison]::OrdinalIgnoreCase)) { return }
        if ($_.LastWriteTimeUtc -gt $staleCutoff) { return }
        $isActive = $false
        foreach ($ad in $activeUninstDirs) {
            if ([string]::Equals($candFull, $ad, [StringComparison]::OrdinalIgnoreCase)) {
                $isActive = $true
                break
            }
        }
        if (-not $isActive) {
            Remove-Item -LiteralPath $_.FullName -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
} catch { }

function Initialize-KeyKeyPendingFileOps {
    if (-not ("KeyKeyWinNative.PendingFileOps" -as [type])) {
        Add-Type -Namespace "KeyKeyWinNative" -Name "PendingFileOps" -MemberDefinition @"
[System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "MoveFileExW", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
public static extern bool MoveFileExRename(string lpExistingFileName, string lpNewFileName, int dwFlags);

[System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "MoveFileExW", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
public static extern bool MoveFileExDeleteOnReboot(string lpExistingFileName, System.IntPtr lpNewFileName, int dwFlags);
"@
    }
}

function New-KeyKeyProtectedQuarantineDir {
    param(
        [Parameter(Mandatory = $true)]
        [string]$BaseDir,
        [bool]$ApplyAdminOnlyAcl = $true
    )
    if (-not (Test-Path -LiteralPath $BaseDir)) {
        New-Item -ItemType Directory -Path $BaseDir -Force | Out-Null
    }
    $qDir = Join-Path $BaseDir ("KeyKeyWin-PendingDelete-" + [Guid]::NewGuid().ToString("N"))
    if ($ApplyAdminOnlyAcl) {
        $sec = New-Object System.Security.AccessControl.DirectorySecurity
        $sec.SetAccessRuleProtection($true, $false)
        $admins = New-Object System.Security.Principal.SecurityIdentifier([System.Security.Principal.WellKnownSidType]::BuiltinAdministratorsSid, $null)
        $system = New-Object System.Security.Principal.SecurityIdentifier([System.Security.Principal.WellKnownSidType]::LocalSystemSid, $null)
        $inherit = [System.Security.AccessControl.InheritanceFlags]::ContainerInherit -bor [System.Security.AccessControl.InheritanceFlags]::ObjectInherit
        $prop = [System.Security.AccessControl.PropagationFlags]::None
        $allow = [System.Security.AccessControl.AccessControlType]::Allow
        $sec.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($admins, [System.Security.AccessControl.FileSystemRights]::FullControl, $inherit, $prop, $allow)))
        $sec.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($system, [System.Security.AccessControl.FileSystemRights]::FullControl, $inherit, $prop, $allow)))
        [void][System.IO.Directory]::CreateDirectory($qDir, $sec)
    } else {
        [void][System.IO.Directory]::CreateDirectory($qDir)
    }
    return $qDir
}

function Clear-StaleKeyKeyPendingDeleteDirs {
    param(
        [string]$BaseDir = "",
        [string]$ExcludeDir = ""
    )
    if ([string]::IsNullOrWhiteSpace($BaseDir)) {
        $BaseDir = Join-Path $env:SystemRoot "Temp"
    }
    if (-not (Test-Path -LiteralPath $BaseDir)) {
        return
    }
    $normExclude = if (-not [string]::IsNullOrWhiteSpace($ExcludeDir)) {
        [System.IO.Path]::GetFullPath($ExcludeDir).TrimEnd('\', '/')
    } else {
        ""
    }
    Get-ChildItem -LiteralPath $BaseDir -Directory -Filter "KeyKeyWin-PendingDelete-*" -ErrorAction SilentlyContinue | ForEach-Object {
        $candFull = [System.IO.Path]::GetFullPath($_.FullName).TrimEnd('\', '/')
        if (-not [string]::IsNullOrWhiteSpace($normExclude) -and
            [string]::Equals($candFull, $normExclude, [StringComparison]::OrdinalIgnoreCase)) {
            return
        }
        $files = @(Get-ChildItem -LiteralPath $_.FullName -Recurse -File -Force -ErrorAction SilentlyContinue)
        foreach ($f in $files) {
            try { [System.IO.File]::SetAttributes($f.FullName, [System.IO.FileAttributes]::Normal) } catch { }
            Remove-Item -LiteralPath $f.FullName -Force -ErrorAction SilentlyContinue
        }
        $remaining = @(Get-ChildItem -LiteralPath $_.FullName -Recurse -Force -ErrorAction SilentlyContinue)
        if ($remaining.Count -eq 0) {
            Remove-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue
        }
    }
}

function Remove-KeyKeyInstallTree {
    param(
        [Parameter(Mandatory = $true)]
        [string]$TargetInstallDir,
        [string]$QuarantineBaseDir = "",
        [string]$DeferredCallerExe = "",
        [bool]$ApplyAdminAcl = $true,
        [switch]$SkipRebootScheduleForTest
    )

    $result = [pscustomobject]@{
        RebootScheduledCount = 0
        QuarantineDir        = ""
        InstallDirRemoved    = $true
    }

    if ([string]::IsNullOrWhiteSpace($TargetInstallDir) -or -not (Test-Path -LiteralPath $TargetInstallDir)) {
        return $result
    }

    $fullInstall = [System.IO.Path]::GetFullPath($TargetInstallDir)
    if ($fullInstall.Length -gt 3) {
        $fullInstall = $fullInstall.TrimEnd('\', '/')
    }

    $normalizedDeferredExe = if (-not [string]::IsNullOrWhiteSpace($DeferredCallerExe)) {
        [System.IO.Path]::GetFullPath($DeferredCallerExe)
    } else {
        ""
    }

    # Pass 1: delete all unlocked files and subdirectories (deepest first).
    $children = @(Get-ChildItem -LiteralPath $fullInstall -Recurse -Force -ErrorAction SilentlyContinue |
        Sort-Object { $_.FullName.Length } -Descending)
    foreach ($item in $children) {
        if (Test-Path -LiteralPath $item.FullName) {
            if (-not $item.PSIsContainer) {
                try { [System.IO.File]::SetAttributes($item.FullName, [System.IO.FileAttributes]::Normal) } catch { }
            }
            Remove-Item -LiteralPath $item.FullName -Force -Recurse -ErrorAction SilentlyContinue
        }
    }
    if (Test-Path -LiteralPath $fullInstall) {
        Remove-Item -LiteralPath $fullInstall -Force -Recurse -ErrorAction SilentlyContinue
    }
    if (-not (Test-Path -LiteralPath $fullInstall)) {
        return $result
    }

    Initialize-KeyKeyPendingFileOps

    # Pass 2: quarantine still-mapped DLLs / running caller EXEs onto the same NTFS volume so
    # $TargetInstallDir (e.g. C:\Program Files\KeyKeyWin) can be deleted immediately without waiting for reboot.
    $effectiveQBase = if (-not [string]::IsNullOrWhiteSpace($QuarantineBaseDir)) {
        [System.IO.Path]::GetFullPath($QuarantineBaseDir)
    } else {
        Join-Path $env:SystemRoot "Temp"
    }

    $installRoot = [System.IO.Path]::GetPathRoot($fullInstall)
    $qBaseRoot = [System.IO.Path]::GetPathRoot($effectiveQBase)
    $sameVolume = (-not [string]::IsNullOrWhiteSpace($installRoot)) -and
                  [string]::Equals($installRoot, $qBaseRoot, [StringComparison]::OrdinalIgnoreCase)

    $quarantineDir = ""
    $quarantinedFiles = New-Object System.Collections.Generic.List[string]
    if ($sameVolume) {
        $lockedFiles = @(Get-ChildItem -LiteralPath $fullInstall -Recurse -File -Force -ErrorAction SilentlyContinue)
        if ($lockedFiles.Count -gt 0) {
            $quarantineDir = New-KeyKeyProtectedQuarantineDir -BaseDir $effectiveQBase -ApplyAdminOnlyAcl $ApplyAdminAcl
            $fileIdx = 0
            foreach ($lf in $lockedFiles) {
                if (-not (Test-Path -LiteralPath $lf.FullName)) { continue }
                try { [System.IO.File]::SetAttributes($lf.FullName, [System.IO.FileAttributes]::Normal) } catch { }
                $destName = "locked-" + $fileIdx.ToString([System.Globalization.CultureInfo]::InvariantCulture) + "-" + $lf.Name + ".pending"
                $destPath = Join-Path $quarantineDir $destName
                if ([KeyKeyWinNative.PendingFileOps]::MoveFileExRename($lf.FullName, $destPath, 0x1)) {
                    $quarantinedFiles.Add($destPath)
                    $fileIdx++
                }
            }
            if ($quarantinedFiles.Count -eq 0) {
                Remove-Item -LiteralPath $quarantineDir -Force -ErrorAction SilentlyContinue
                $quarantineDir = ""
            } else {
                # Now that mapped binaries have been moved out of $fullInstall, sweep empty subfolders and root.
                $emptyDirs = @(Get-ChildItem -LiteralPath $fullInstall -Recurse -Force -ErrorAction SilentlyContinue |
                    Sort-Object { $_.FullName.Length } -Descending)
                foreach ($ed in $emptyDirs) {
                    if (Test-Path -LiteralPath $ed.FullName) {
                        Remove-Item -LiteralPath $ed.FullName -Force -Recurse -ErrorAction SilentlyContinue
                    }
                }
                if (Test-Path -LiteralPath $fullInstall) {
                    Remove-Item -LiteralPath $fullInstall -Force -Recurse -ErrorAction SilentlyContinue
                }

                $result.QuarantineDir = $quarantineDir
                if (-not $SkipRebootScheduleForTest) {
                    # Schedule FIFO child-first, parent-dir-last reboot removal using true C NULL (IntPtr.Zero).
                    $qTargets = @($quarantinedFiles.ToArray()) + @($quarantineDir)
                    foreach ($qt in $qTargets) {
                        if (Test-Path -LiteralPath $qt) {
                            if ([KeyKeyWinNative.PendingFileOps]::MoveFileExDeleteOnReboot($qt, [System.IntPtr]::Zero, 0x4)) {
                                $result.RebootScheduledCount++
                            } else {
                                $qErr = [System.Runtime.InteropServices.Marshal]::GetLastWin32Error()
                                if ((Test-Path -LiteralPath $qt) -and ($qErr -ne 2)) {
                                    Write-Warning "[Uninstall-KeyKeyWin] Could not schedule reboot removal for quarantined item '$qt' (Win32 error $qErr); temporary file remains under '$quarantineDir'."
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    # Pass 3: Cross-volume fallback (or directory still held by an external process CWD).
    if (Test-Path -LiteralPath $fullInstall) {
        $remainingItems = @(Get-ChildItem -LiteralPath $fullInstall -Recurse -Force -ErrorAction SilentlyContinue |
            Sort-Object @{ Expression = { -not $_.PSIsContainer }; Descending = $true }, @{ Expression = { $_.FullName.Length }; Descending = $true })

        $nonSelfRemaining = @($remainingItems | Where-Object {
            [string]::IsNullOrWhiteSpace($normalizedDeferredExe) -or
            -not [string]::Equals([System.IO.Path]::GetFullPath($_.FullName), $normalizedDeferredExe, [StringComparison]::OrdinalIgnoreCase)
        })

        if ($nonSelfRemaining.Count -gt 0 -or [string]::IsNullOrWhiteSpace($normalizedDeferredExe)) {
            if (-not $SkipRebootScheduleForTest) {
                $targets = @($remainingItems | Select-Object -ExpandProperty FullName) + @($fullInstall)
                $failedTargets = @()
                foreach ($targetPath in $targets) {
                    if (Test-Path -LiteralPath $targetPath) {
                        if ([KeyKeyWinNative.PendingFileOps]::MoveFileExDeleteOnReboot($targetPath, [System.IntPtr]::Zero, 0x4)) {
                            $result.RebootScheduledCount++
                        } else {
                            $win32Err = [System.Runtime.InteropServices.Marshal]::GetLastWin32Error()
                            if ((Test-Path -LiteralPath $targetPath) -and ($win32Err -ne 2)) {
                                $failedTargets += "$targetPath (Win32 error $win32Err)"
                            }
                        }
                    }
                }
                if ($failedTargets.Count -gt 0) {
                    throw "[Uninstall-KeyKeyWin] Could neither delete nor schedule reboot removal for in-use files: $($failedTargets -join '; '). Retaining uninstall entry so removal can be retried."
                }
            }
        }
    }

    $result.InstallDirRemoved = -not (Test-Path -LiteralPath $fullInstall)
    return $result
}

# Ensure our own shell working directory does not hold a handle on $InstallDir during removal.
Set-Location $env:SystemRoot

$effectiveQuarantineRoot = if (-not [string]::IsNullOrWhiteSpace($QuarantineRoot)) {
    $QuarantineRoot
} else {
    Join-Path $env:SystemRoot "Temp"
}
Clear-StaleKeyKeyPendingDeleteDirs -BaseDir $effectiveQuarantineRoot

$treeResult = Remove-KeyKeyInstallTree `
    -TargetInstallDir $InstallDir `
    -QuarantineBaseDir $effectiveQuarantineRoot `
    -DeferredCallerExe $QuietSelfExe `
    -ApplyAdminAcl $true

$rebootScheduledCount = $treeResult.RebootScheduledCount
if (-not [string]::IsNullOrWhiteSpace($treeResult.QuarantineDir)) {
    Write-Output "[KEYKEY_QUARANTINE_DIR]$($treeResult.QuarantineDir)"
}

if (Test-Path $uninstKey) {
    Remove-Item -Path $uninstKey -Force
}

if ($rebootScheduledCount -gt 0) {
    if ($treeResult.InstallDirRemoved) {
        Write-Warning "[Uninstall-KeyKeyWin] '$InstallDir' was removed immediately. $rebootScheduledCount in-use runtime file(s)/folder(s) mapped in open applications were moved to a temporary quarantine folder and scheduled for deletion on the next Windows reboot."
    } else {
        Write-Warning "[Uninstall-KeyKeyWin] $rebootScheduledCount in-use runtime file(s)/folder(s) under '$InstallDir' remain mapped in open applications and have been scheduled for deletion on the next Windows reboot."
    }
}
if ($RemoveUserData) {
    if ($userDataRemoved) {
        Write-Host "[Uninstall-KeyKeyWin] Unregistered KeyKey for Windows 11 and removed user data under '$userDataDir'."
    } else {
        Write-Host "[Uninstall-KeyKeyWin] Unregistered KeyKey for Windows 11. No user data directory existed under '$userDataDir'."
    }
} else {
    Write-Host "[Uninstall-KeyKeyWin] Unregistered KeyKey for Windows 11. User data in %APPDATA%\KeyKey was preserved."
}
