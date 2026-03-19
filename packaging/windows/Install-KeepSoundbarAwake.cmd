@echo off
setlocal
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-KeepSoundbarAwake.ps1" %*
exit /b %errorlevel%

