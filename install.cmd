@echo off
if not exist "%~dp0install.ps1" (
    echo Please extract the whole ZIP first, then run install.cmd from the extracted folder.
    pause
    exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" %*
set "RC=%ERRORLEVEL%"
if not defined ZIPMENU_NOPAUSE pause
exit /b %RC%
