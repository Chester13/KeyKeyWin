@echo off
rem One-command KeyKeyWin build. Double-click for the default target (x64 + x86 + installer),
rem or run "build.cmd <target> ..." from a terminal. "build.cmd help" lists all targets.
rem Runs build.ps1 with a process-only execution policy bypass, like Install-KeyKeyWin.cmd.
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1" %*
exit /b %ERRORLEVEL%
