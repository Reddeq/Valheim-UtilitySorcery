@echo off
setlocal
where pwsh.exe >nul 2>nul
if errorlevel 1 (
    echo PowerShell 7.2 or newer is required. Install PowerShell 7 and try again.
    pause
    exit /b 1
)
pwsh.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0build-test.ps1"
set "result=%ERRORLEVEL%"
echo.
if not "%result%"=="0" echo Build or deployment failed. See the error above.
pause
exit /b %result%
