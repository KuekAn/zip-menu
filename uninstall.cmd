@echo off
if not exist "%~dp0uninstall.ps1" (
    echo Please extract the whole ZIP first, then run uninstall.cmd from the extracted folder.
    pause
    exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0uninstall.ps1" %*
set "RC=%ERRORLEVEL%"
if not defined ZIPMENU_NOPAUSE pause
exit /b %RC%
