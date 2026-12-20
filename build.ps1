<#
.SYNOPSIS
    One-command local build for KeyKeyWin: x64 / x86 binaries, the installer and portable
    packages, tests, and lexicon cooking.

.DESCRIPTION
    Usage:  .\build.ps1 [target ...] [-Arch x64|x86|all] [-Package setup|portable|all|none]
                        [-DataDir <dir>]
            build.cmd   (same arguments; double-click build.cmd for "build")

    Targets run in the order given (default: build):
      build    Build the chosen architecture(s), then stage the chosen package(s)
      x64      Build the x64 tree only (build-x64)
      x86      Build the x86 tree only (build-x86)
      package  Stage the chosen package(s) from the existing build-x64 / build-x86 trees
      test     Build x64, then run the Rust, TSF, Core, Preferences, and Uninstall tests
      lexicon  Cook KeyKeyLexicon.klm into build\data with Tools\BuildDatabase.py
               (Python 3; first run downloads pinned, SHA-256-verified upstream
               corpora into .cache\lexicon)
      install  Launch the staged installer (setup .exe, else the portable installer; UAC)
      clean    Delete build-x64, build-x86, and dist (keeps build\data and .cache)
      help     Show this help

    Options (asked interactively at start when omitted; Enter takes the default):
      -Arch     x64  64-bit apps (most of Windows 11) + Preferences, UIHost, Uninstall
                x86  32-bit (WOW64) apps only (KeyKeyTSF32.dll)
                all  both (default)
      -Package  setup     dist\KeyKeyWin-Setup-<version>.exe (default)
                portable  dist\KeyKeyWin-Portable-<version>-win11.zip
                all       both
                none      build binaries only
      Packages always contain both TSF DLLs: an architecture not built in this run is
      reused from its earlier build tree, or (x86 only) from the installed KeyKeyWin.
      Without an interactive console the defaults are used.
      -Arch / -Package imply the build target: without "build", a "package" target runs
      as "build" when -Arch is given, and otherwise "build" is added after any clean /
      lexicon and before the other targets (e.g. "-Package all test" = "build test").

    Lexicon used by package and test: -DataDir if given, else build\data (cooked from this
    repo), else the installed KeyKeyWin runtime (with a warning: it may be older than this
    repo), else one is cooked into build\data automatically as the lexicon target would.
    Core tests assert lexicon content, so they only run against a lexicon cooked from this
    repo or one passed with -DataDir.

    Prerequisites: Visual Studio 2019/2022 (or Build Tools) with the C++ x86/x64 toolset and
    CMake, Rust with the x86_64-pc-windows-msvc and i686-pc-windows-msvc targets, and Python 3
    to cook the lexicon (the lexicon target, or package / test when none exists yet).
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0, ValueFromRemainingArguments = $true)]
    [string[]]$Targets = @("build"),
    [ValidateSet("x64", "x86", "all")]
    [string]$Arch = "",
    [ValidateSet("setup", "portable", "all", "none")]
    [string]$Package = "",
    [string]$DataDir = ""
)

$ErrorActionPreference = "Stop"
$RepoRoot = $PSScriptRoot
$BuildX64 = Join-Path $RepoRoot "build-x64"
$BuildX86 = Join-Path $RepoRoot "build-x86"
$DistDir = Join-Path $RepoRoot "dist"
$RepoDataDir = Join-Path $RepoRoot "build\data"
$KnownTargets = @("build", "x64", "x86", "package", "test", "lexicon", "install", "clean", "help")
$DefaultArch = "all"
$DefaultPackage = "setup"
# Package inputs taken from build-x64 (everything except the 32-bit TSF DLL).
$X64PackageFiles = @("KeyKeyTSF64.dll", "KeyKeyPhraseHelper.dll", "KeyKeyPreferences.exe", "KeyKeyUIHost.exe", "KeyKeyUninstall.exe")
$script:Completed = @{}
$script:Summary = New-Object System.Collections.Generic.List[string]

function Write-Step([string]$Message) {
    Write-Host ""
    Write-Host "==> $Message" -ForegroundColor Cyan
}

function Write-Note([string]$Message) {
    Write-Host "    $Message" -ForegroundColor Yellow
}

function Show-Usage {
    $inBlock = $false
    foreach ($line in (Get-Content -LiteralPath $PSCommandPath -TotalCount 60)) {
        if ($line -match '^\s*Usage:') { $inBlock = $true }
        if ($inBlock) {
            if ($line -match '^#>') { break }
            Write-Host $line
        }
    }
}

function Test-CanPrompt {
    try {
        return [Environment]::UserInteractive -and -not [Console]::IsInputRedirected
    } catch {
        return $false
    }
}

function Read-Choice([string]$Title, [object[]]$Options, [string]$Default) {
    Write-Host ""
    Write-Host $Title -ForegroundColor Cyan
    for ($i = 0; $i -lt $Options.Count; $i++) {
        $o = $Options[$i]
        $mark = if ($o.Key -eq $Default) { "  (default)" } else { "" }
        Write-Host ("  [{0}] {1,-9} {2}{3}" -f ($i + 1), $o.Key, $o.Text, $mark)
    }
    while ($true) {
        $answer = Read-Host ("Select 1-{0} or a name (Enter = {1})" -f $Options.Count, $Default)
        if ([string]::IsNullOrWhiteSpace($answer)) { return $Default }
        $a = $answer.Trim().ToLowerInvariant()
        $n = 0
        if ([int]::TryParse($a, [ref]$n) -and $n -ge 1 -and $n -le $Options.Count) { return $Options[$n - 1].Key }
        foreach ($o in $Options) {
            if ($o.Key -eq $a) { return $o.Key }
        }
        Write-Host "    Invalid choice '$answer'." -ForegroundColor Yellow
    }
}

function Resolve-ImpliedTargets([string[]]$TargetList, [bool]$ArchGiven, [bool]$PackageGiven) {
    # -Arch / -Package only apply to "build" (and -Package to "package"), so make them imply it
    # instead of silently ignoring them.
    $list = New-Object System.Collections.Generic.List[string]
    foreach ($t in $TargetList) { $list.Add($t) }
    if (-not ($ArchGiven -or $PackageGiven) -or $list.Contains("help") -or $list.Contains("build")) {
        return , $list.ToArray()
    }
    $pkgIdx = $list.IndexOf("package")
    if ($pkgIdx -ge 0) {
        if ($ArchGiven) {
            $list[$pkgIdx] = "build"
            Write-Note "-Arch given: running 'package' as 'build' so the chosen architecture is built first."
        }
        return , $list.ToArray()
    }
    $insertAt = 0
    for ($i = 0; $i -lt $list.Count; $i++) {
        if ($list[$i] -eq "clean" -or $list[$i] -eq "lexicon") { $insertAt = $i + 1 }
    }
    $list.Insert($insertAt, "build")
    Write-Note "-Arch/-Package given: added the 'build' target."
    return , $list.ToArray()
}

function Resolve-BuildChoices([string[]]$TargetList) {
    $needArch = $TargetList -contains "build"
    $needPackage = ($TargetList -contains "build") -or ($TargetList -contains "package")
    $canPrompt = Test-CanPrompt
    if ($needArch) {
        if ([string]::IsNullOrEmpty($Arch)) {
            if ($canPrompt) {
                $script:ArchChoice = Read-Choice "Architecture to build:" @(
                    @{ Key = "x64"; Text = "64-bit apps (most of Windows 11) + Preferences, UIHost, Uninstall" },
                    @{ Key = "x86"; Text = "32-bit (WOW64) apps only: KeyKeyTSF32.dll" },
                    @{ Key = "all"; Text = "both architectures" }) $DefaultArch
            } else {
                $script:ArchChoice = $DefaultArch
            }
        } else {
            $script:ArchChoice = $Arch.ToLowerInvariant()
        }
    }
    if ($needPackage) {
        if ([string]::IsNullOrEmpty($Package)) {
            if ($canPrompt) {
                $version = Get-ReleaseVersion
                $script:PackageChoice = Read-Choice "Package to stage:" @(
                    @{ Key = "setup"; Text = "dist\KeyKeyWin-Setup-$version.exe (single-file installer)" },
                    @{ Key = "portable"; Text = "dist\KeyKeyWin-Portable-$version-win11.zip" },
                    @{ Key = "all"; Text = "both" },
                    @{ Key = "none"; Text = "build binaries only" }) $DefaultPackage
            } else {
                $script:PackageChoice = $DefaultPackage
            }
        } else {
            $script:PackageChoice = $Package.ToLowerInvariant()
        }
    }
    $chosen = @()
    if ($needArch) { $chosen += "arch=$($script:ArchChoice)" }
    if ($needPackage) { $chosen += "package=$($script:PackageChoice)" }
    if ($chosen.Count -gt 0) {
        Write-Host ""
        Write-Host ("Options: {0}" -f ($chosen -join ", ")) -ForegroundColor Green
    }
}

function Get-ReleaseVersion {
    $cmake = Get-Content -LiteralPath (Join-Path $RepoRoot "CMakeLists.txt") -Raw -Encoding UTF8
    if ($cmake -notmatch 'project\(KeyKeyWin VERSION (\d+\.\d+\.\d+)\s') {
        throw "Unable to parse the KeyKeyWin version from CMakeLists.txt."
    }
    return $Matches[1]
}

function Invoke-Native([string]$What, [string]$FilePath, [string[]]$Arguments) {
    & $FilePath @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$What failed (exit code $LASTEXITCODE)."
    }
}

function Ensure-CargoOnPath {
    if (Get-Command cargo.exe -ErrorAction SilentlyContinue) { return }
    $cargoBin = Join-Path $env:USERPROFILE ".cargo\bin"
    if (Test-Path -LiteralPath (Join-Path $cargoBin "cargo.exe")) {
        $env:PATH = "$cargoBin;$env:PATH"
        return
    }
    throw "cargo.exe not found. Install Rust from https://rustup.rs and add the x86_64/i686 MSVC targets."
}

function Resolve-Python {
    # The WindowsApps python.exe is a Microsoft Store stub, so prefer the py launcher.
    $candidates = @()
    $py = Get-Command py.exe -ErrorAction SilentlyContinue
    if ($py) { $candidates += , @($py.Source, "-3") }
    foreach ($name in @("python.exe", "python3.exe")) {
        $cmd = Get-Command $name -ErrorAction SilentlyContinue
        if ($cmd -and $cmd.Source -notlike "*\WindowsApps\*") { $candidates += , @($cmd.Source) }
    }
    foreach ($cand in $candidates) {
        $exe = $cand[0]
        $probeArgs = @($cand | Select-Object -Skip 1) + "--version"
        $savedEap = $ErrorActionPreference
        try {
            $ErrorActionPreference = "Continue"
            & $exe @probeArgs *> $null
            if ($LASTEXITCODE -eq 0) { return , $cand }
        } catch {
        } finally {
            $ErrorActionPreference = $savedEap
        }
    }
    throw "Python 3 not found. Install it from https://www.python.org (the py launcher is enough)."
}

function Get-InstalledRuntimeDirs {
    $dirs = @()
    $uninst = Get-ItemProperty -LiteralPath "HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\KeyKeyWin" -ErrorAction SilentlyContinue
    if ($uninst -and $uninst.ActiveRuntimeDir) { $dirs += [string]$uninst.ActiveRuntimeDir }
    $dirs += (Join-Path $env:ProgramFiles "KeyKeyWin")
    return $dirs
}

function Get-NewestSourceTime([string[]]$RelativeDirs) {
    $newest = [DateTime]::MinValue
    foreach ($rel in $RelativeDirs) {
        $dir = Join-Path $RepoRoot $rel
        if (-not (Test-Path -LiteralPath $dir)) { continue }
        foreach ($f in (Get-ChildItem -LiteralPath $dir -Recurse -File -ErrorAction SilentlyContinue)) {
            if ($f.LastWriteTime -gt $newest) { $newest = $f.LastWriteTime }
        }
    }
    return $newest
}

function Write-ReuseNote([string]$What, [string]$FilePath, [string[]]$SourceDirs, [string]$Impact) {
    # Invariant culture: a zh-TW locale with the ROC calendar would otherwise print year 115.
    $inv = [System.Globalization.CultureInfo]::InvariantCulture
    $built = (Get-Item -LiteralPath $FilePath).LastWriteTime
    $line = "Reusing {0} built {1}; {2}" -f $What, $built.ToString("yyyy-MM-dd HH:mm", $inv), $Impact
    Write-Note $line
    $script:Summary.Add($line)
    $newestSrc = Get-NewestSourceTime $SourceDirs
    if ($newestSrc -gt $built) {
        $stale = "WARNING: it is older than your latest source change ({0}); rebuild with -Arch all to include it." -f $newestSrc.ToString("yyyy-MM-dd HH:mm", $inv)
        Write-Note $stale
        $script:Summary.Add($stale)
    }
}

function Resolve-X64PackageDir {
    $missing = @($X64PackageFiles | Where-Object { -not (Test-Path -LiteralPath (Join-Path $BuildX64 $_)) })
    if ($missing.Count -gt 0) {
        throw "build-x64 is missing $($missing -join ', '). Build x64 first (-Arch x64 or all)."
    }
    if (-not $script:Completed.ContainsKey("x64")) {
        Write-ReuseNote "the x64 build (build-x64)" (Join-Path $BuildX64 "KeyKeyTSF64.dll") `
            @("EngineRust\src", "WindowsModern") "64-bit apps and Preferences come from that build."
    }
    return $BuildX64
}

function Resolve-X86PackageDir {
    $dll = Join-Path $BuildX86 "KeyKeyTSF32.dll"
    if (Test-Path -LiteralPath $dll) {
        if (-not $script:Completed.ContainsKey("x86")) {
            Write-ReuseNote "build-x86\KeyKeyTSF32.dll" $dll @("EngineRust\src", "WindowsModern\Core", "WindowsModern\TSF") `
                "32-bit apps run that build."
        }
        return $BuildX86
    }
    foreach ($dir in (Get-InstalledRuntimeDirs)) {
        $installedDll = Join-Path $dir "KeyKeyTSF32.dll"
        if (Test-Path -LiteralPath $installedDll) {
            Write-ReuseNote "the installed KeyKeyTSF32.dll ($dir)" $installedDll @("EngineRust\src", "WindowsModern\Core", "WindowsModern\TSF") `
                "32-bit apps keep the installed engine."
            return $dir
        }
    }
    throw "No KeyKeyTSF32.dll to package. Build x86 once (-Arch all or x86)."
}

function Find-Lexicon {
    # Returns $null when no lexicon exists yet; Resolve-Lexicon then cooks one.
    if (-not [string]::IsNullOrWhiteSpace($DataDir)) {
        $full = [System.IO.Path]::GetFullPath($DataDir)
        if (-not (Test-Path -LiteralPath (Join-Path $full "Databases\KeyKeyLexicon.klm"))) {
            throw "-DataDir '$full' has no Databases\KeyKeyLexicon.klm."
        }
        return @{ Path = $full; Source = "param" }
    }
    if (Test-Path -LiteralPath (Join-Path $RepoDataDir "Databases\KeyKeyLexicon.klm")) {
        return @{ Path = $RepoDataDir; Source = "repo" }
    }
    foreach ($dir in (Get-InstalledRuntimeDirs)) {
        if (Test-Path -LiteralPath (Join-Path $dir "Databases\KeyKeyLexicon.klm")) {
            return @{ Path = $dir; Source = "installed" }
        }
    }
    return $null
}

function Test-NeedsLexicon([string[]]$TargetList) {
    if ($TargetList -contains "test") { return $true }
    $packages = ($TargetList -contains "build") -or ($TargetList -contains "package")
    return ($packages -and $script:PackageChoice -ne "none")
}

function Assert-LexiconSource([string[]]$TargetList) {
    # Runs before any compile so a missing lexicon (and no Python to cook one) fails in
    # seconds instead of after the build.
    if (-not (Test-NeedsLexicon $TargetList)) { return }
    if ($null -ne (Find-Lexicon)) { return }
    try {
        Resolve-Python | Out-Null
    } catch {
        throw ("No KeyKeyLexicon.klm in build\data or an installed KeyKeyWin, and cooking one needs " +
            "Python 3 (https://www.python.org; the py launcher is enough). Or pass -DataDir <dir " +
            "containing Databases\KeyKeyLexicon.klm>.")
    }
    if ($TargetList -notcontains "lexicon") {
        Write-Note "No KeyKeyLexicon.klm in build\data or an installed KeyKeyWin: it will be cooked"
        Write-Note "into build\data before it is needed (first run downloads pinned corpora into .cache\lexicon)."
    }
}

function Resolve-Lexicon {
    $found = Find-Lexicon
    if ($null -eq $found) {
        Write-Note "No KeyKeyLexicon.klm found: cooking one into build\data now."
        Invoke-Target "lexicon"
        $found = Find-Lexicon
        if ($null -eq $found) {
            throw "Lexicon cooking finished without $(Join-Path $RepoDataDir 'Databases\KeyKeyLexicon.klm')."
        }
    }
    if ($found.Source -eq "installed") {
        Write-Note "Using the installed lexicon from '$($found.Path)'."
        Write-Note "It may be older than this repo; run 'build.cmd lexicon' once to cook a matching one."
    }
    return $found
}

function Invoke-ArchBuild([string]$ArchName) {
    Write-Step "Building $ArchName (Tools\Build-KeyKeyWin.bat $ArchName)"
    Invoke-Native "$ArchName build" (Join-Path $RepoRoot "Tools\Build-KeyKeyWin.bat") @($ArchName)
}

function Invoke-Build {
    switch ($script:ArchChoice) {
        "x64" { Invoke-Target "x64" }
        "x86" { Invoke-Target "x86" }
        default { Invoke-Target "x64"; Invoke-Target "x86" }
    }
    Invoke-Target "package"
}

function Invoke-Package {
    if ($script:PackageChoice -eq "none") {
        Write-Step "Packaging skipped (package=none)"
        return
    }
    $version = Get-ReleaseVersion
    $artifacts = switch ($script:PackageChoice) {
        "setup" { "Setup" }
        "portable" { "Portable" }
        default { "All" }
    }
    Write-Step "Staging $($script:PackageChoice) package v$version (Packaging\Windows\Stage-Distribution.ps1)"
    $x64Dir = Resolve-X64PackageDir
    $x86Dir = Resolve-X86PackageDir
    $lexicon = Resolve-Lexicon
    $stage = Join-Path $RepoRoot "Packaging\Windows\Stage-Distribution.ps1"
    Invoke-Native "Staging" "powershell.exe" @(
        "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $stage,
        "-RepoRoot", $RepoRoot, "-BuildX64", $x64Dir, "-BuildX86", $x86Dir,
        "-DataDir", $lexicon.Path, "-ReleaseVersion", $version, "-Artifacts", $artifacts)
    if ($artifacts -ne "Portable") {
        $script:Summary.Add("Installer: $(Join-Path $DistDir "KeyKeyWin-Setup-$version.exe")")
    }
    if ($artifacts -ne "Setup") {
        $script:Summary.Add("Portable:  $(Join-Path $DistDir "KeyKeyWin-Portable-$version-win11.zip")")
    }
    if ($lexicon.Source -eq "installed") {
        $script:Summary.Add("Lexicon:   reused from the installed KeyKeyWin ($($lexicon.Path))")
    }
}

function Invoke-ConsoleSuite([string]$Name, [string]$Exe, [string[]]$Arguments) {
    $logDir = Join-Path $BuildX64 "test-logs"
    New-Item -ItemType Directory -Force -Path $logDir | Out-Null
    $outLog = Join-Path $logDir "$Name.out.log"
    $errLog = Join-Path $logDir "$Name.err.log"
    $quoted = $Arguments | ForEach-Object { '"' + $_ + '"' }
    $proc = Start-Process -FilePath $Exe -ArgumentList $quoted -Wait -PassThru -NoNewWindow `
        -RedirectStandardOutput $outLog -RedirectStandardError $errLog
    $lines = @(Get-Content -LiteralPath $outLog, $errLog -ErrorAction SilentlyContinue)
    $pass = @($lines | Where-Object { $_ -match '^\[PASS\]' }).Count
    $failLines = @($lines | Where-Object { $_ -match '\[FAIL\]' })
    foreach ($f in $failLines) { Write-Host "    $f" -ForegroundColor Red }
    $ok = ($proc.ExitCode -eq 0 -and $failLines.Count -eq 0)
    $status = if ($ok) { "PASS" } else { "FAIL" }
    $script:Summary.Add(("{0,-22} {1}  ({2} passed, {3} failed; logs in build-x64\test-logs)" -f $Name, $status, $pass, $failLines.Count))
    return $ok
}

function Invoke-SelfTest([string]$Name, [string]$Exe, [string]$WorkDir) {
    $proc = Start-Process -FilePath $Exe -ArgumentList @("--self-test", ('"' + $WorkDir + '"')) -Wait -PassThru -NoNewWindow
    $ok = ($proc.ExitCode -eq 0)
    $status = if ($ok) { "PASS" } else { "FAIL (exit $($proc.ExitCode))" }
    $script:Summary.Add(("{0,-22} {1}" -f $Name, $status))
    return $ok
}

function Invoke-Tests {
    $allOk = $true

    Write-Step "Rust engine tests (cargo test)"
    Ensure-CargoOnPath
    & cargo.exe test --quiet --manifest-path (Join-Path $RepoRoot "EngineRust\Cargo.toml")
    $rustOk = ($LASTEXITCODE -eq 0)
    $script:Summary.Add(("{0,-22} {1}" -f "Rust engine", $(if ($rustOk) { "PASS" } else { "FAIL" })))
    $allOk = $allOk -and $rustOk

    $lexicon = Resolve-Lexicon

    Write-Step "TSF tests (KeyKeyTsfTests.exe)"
    $allOk = (Invoke-ConsoleSuite "KeyKeyTsfTests" (Join-Path $BuildX64 "KeyKeyTsfTests.exe") @(
        (Join-Path $BuildX64 "KeyKeyTSF64.dll"), $lexicon.Path)) -and $allOk

    if ($lexicon.Source -eq "installed") {
        Write-Step "Core tests skipped"
        Write-Note "They assert lexicon content, which only matches a lexicon cooked from this repo."
        Write-Note "Run 'build.cmd lexicon' once, then 'build.cmd test' again to include them."
        $script:Summary.Add(("{0,-22} {1}" -f "KeyKeyCoreTests", "SKIPPED (needs build.cmd lexicon)"))
    } else {
        Write-Step "Core tests (KeyKeyCoreTests.exe)"
        $allOk = (Invoke-ConsoleSuite "KeyKeyCoreTests" (Join-Path $BuildX64 "KeyKeyCoreTests.exe") @($lexicon.Path)) -and $allOk
    }

    Write-Step "Preferences and Uninstall self-tests"
    $savedDataEnv = $env:KEYKEYWIN_DATA_DIR
    try {
        $env:KEYKEYWIN_DATA_DIR = $lexicon.Path
        $allOk = (Invoke-SelfTest "KeyKeyPreferences" (Join-Path $BuildX64 "KeyKeyPreferences.exe") (Join-Path $BuildX64 "pref_selftest_appdata")) -and $allOk
    } finally {
        $env:KEYKEYWIN_DATA_DIR = $savedDataEnv
    }
    $allOk = (Invoke-SelfTest "KeyKeyUninstall" (Join-Path $BuildX64 "KeyKeyUninstall.exe") (Join-Path $BuildX64 "uninst_selftest_dir")) -and $allOk

    if (-not $allOk) {
        throw "One or more test suites failed."
    }
}

function Invoke-Lexicon {
    $cooker = Join-Path $BuildX64 "KeyKeyDbCooker.exe"
    if (-not (Test-Path -LiteralPath $cooker)) {
        Invoke-Target "x64"
    }
    Write-Step "Cooking the lexicon into build\data (Tools\BuildDatabase.py)"
    $python = Resolve-Python
    $pyArgs = @($python | Select-Object -Skip 1) + @(
        (Join-Path $RepoRoot "Tools\BuildDatabase.py"),
        "--cooker", $cooker,
        "--repo-root", $RepoRoot,
        "--output", (Join-Path $RepoDataDir "Databases\KeyKey.db"))
    Invoke-Native "Lexicon cooking" $python[0] $pyArgs
    $script:Summary.Add("Lexicon:   $(Join-Path $RepoDataDir 'Databases\KeyKeyLexicon.klm')")
}

function Invoke-Install {
    $version = Get-ReleaseVersion
    $setup = Join-Path $DistDir "KeyKeyWin-Setup-$version.exe"
    $portableInstaller = Join-Path $DistDir "KeyKeyWin\Install-KeyKeyWin.cmd"
    if (Test-Path -LiteralPath $setup) {
        Write-Step "Launching $setup"
        Start-Process -FilePath $setup | Out-Null
        $script:Summary.Add("Installer launched: $setup")
    } elseif (Test-Path -LiteralPath $portableInstaller) {
        Write-Step "Launching $portableInstaller"
        Start-Process -FilePath $portableInstaller -WorkingDirectory (Split-Path -Parent $portableInstaller) | Out-Null
        $script:Summary.Add("Portable installer launched: $portableInstaller")
    } else {
        throw "Nothing to install in '$DistDir'. Run 'build.cmd' (or 'build.cmd package') first."
    }
}

function Invoke-Clean {
    foreach ($dir in @($BuildX64, $BuildX86, $DistDir)) {
        if (Test-Path -LiteralPath $dir) {
            Write-Step "Removing $dir"
            Remove-Item -LiteralPath $dir -Recurse -Force
        }
    }
}

function Invoke-Target([string]$Name) {
    if ($script:Completed.ContainsKey($Name)) { return }
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    switch ($Name) {
        "build"   { Invoke-Build }
        "x64"     { Invoke-ArchBuild "x64" }
        "x86"     { Invoke-ArchBuild "x86" }
        "package" { Invoke-Package }
        "test"    { Invoke-Target "x64"; Invoke-Tests }
        "lexicon" { Invoke-Lexicon }
        "install" { Invoke-Install }
        "clean"   { Invoke-Clean; $script:Completed.Clear() }
        "help"    { Show-Usage }
    }
    $script:Completed[$Name] = $true
    if ($Name -ne "help") {
        Write-Host ("    [{0} done in {1:mm\:ss}]" -f $Name, $sw.Elapsed) -ForegroundColor DarkGray
    }
}

function Test-LaunchedFromExplorer {
    # Keep the console open when started by double-clicking build.cmd / build.ps1.
    try {
        $self = Get-CimInstance Win32_Process -Filter "ProcessId=$PID" -ErrorAction Stop
        $parent = Get-CimInstance Win32_Process -Filter "ProcessId=$($self.ParentProcessId)" -ErrorAction Stop
        if ($parent.Name -ieq "explorer.exe") { return $true }
        if ($parent.Name -ieq "cmd.exe") {
            $grand = Get-CimInstance Win32_Process -Filter "ProcessId=$($parent.ParentProcessId)" -ErrorAction Stop
            return ($null -ne $grand -and $grand.Name -ieq "explorer.exe")
        }
    } catch {
    }
    return $false
}

$exitCode = 0
$script:ArchChoice = $DefaultArch
$script:PackageChoice = $DefaultPackage
$normalized = @($Targets | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | ForEach-Object { $_.Trim().ToLowerInvariant() })
if ($normalized.Count -eq 0) { $normalized = @("build") }
$unknown = @($normalized | Where-Object { $KnownTargets -notcontains $_ })
$total = [System.Diagnostics.Stopwatch]::StartNew()
try {
    if ($unknown.Count -gt 0) {
        Show-Usage
        throw "Unknown target(s): $($unknown -join ', ')"
    }
    $normalized = Resolve-ImpliedTargets $normalized (-not [string]::IsNullOrEmpty($Arch)) (-not [string]::IsNullOrEmpty($Package))
    if (-not ($normalized.Count -eq 1 -and $normalized[0] -eq "help")) {
        Write-Host ("Targets: {0}" -f ($normalized -join " ")) -ForegroundColor Green
    }
    Resolve-BuildChoices $normalized
    Assert-LexiconSource $normalized
    foreach ($t in $normalized) {
        Invoke-Target $t
    }
    if ($script:Summary.Count -gt 0) {
        Write-Host ""
        Write-Host "Summary" -ForegroundColor Green
        foreach ($line in $script:Summary) { Write-Host "  $line" }
    }
    if (-not ($normalized.Count -eq 1 -and $normalized[0] -eq "help")) {
        Write-Host ("Finished: {0} in {1:mm\:ss}" -f ($normalized -join " "), $total.Elapsed) -ForegroundColor Green
    }
} catch {
    if ($script:Summary.Count -gt 0) {
        Write-Host ""
        foreach ($line in $script:Summary) { Write-Host "  $line" }
    }
    Write-Host ""
    Write-Host "FAILED: $($_.Exception.Message)" -ForegroundColor Red
    $exitCode = 1
}

if (Test-LaunchedFromExplorer) {
    Write-Host ""
    Read-Host "Press Enter to close" | Out-Null
}
exit $exitCode
