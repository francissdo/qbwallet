@echo off
rem Local development data: mock data, reset to zero and mock sign-in. Run "devdata" for the commands.
setlocal
set "ROOT=%~dp0"
call "%ROOT%dev-env.bat"
if "%~1"=="" goto :run
if /i "%~1"=="help" goto :run

if /i "%~1"=="reset" goto :stopped
if /i "%~1"=="reload" goto :stopped
goto :prepare
:stopped
powershell -NoProfile -Command "if (Get-NetTCPConnection -State Listen -LocalPort 5000 -ErrorAction SilentlyContinue) { exit 1 }"
if errorlevel 1 echo ERROR: Stop the API first ^(Ctrl+C in the "QBWallet API" window^).& exit /b 1

:prepare
if defined USE_LOCALDB sqllocaldb start MSSQLLocalDB >nul
if /i "%~1"=="status" goto :run
if /i "%~1"=="login" goto :run
call "%ROOT%dev-vault.bat"
if errorlevel 1 exit /b 1

:run
dotnet run --project "%ROOT%tools\QBWallet.DevData" -- %*
