@echo off
setlocal
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Uninstall-KeepSoundbarAwake.ps1" %*
exit /b %errorlevel%

