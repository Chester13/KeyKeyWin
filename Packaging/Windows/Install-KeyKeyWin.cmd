@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-KeyKeyWin.ps1" %*
exit /b %ERRORLEVEL%
