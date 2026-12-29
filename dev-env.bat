@echo off
rem Local development settings shared by start-debug.bat and devdata.bat. Not for stage, UAT or production.
rem Sets variables in the caller, so no setlocal here.
if exist "%~dp0start-debug.local.bat" call "%~dp0start-debug.local.bat"

set "ASPNETCORE_ENVIRONMENT=Development"
set "DOTNET_ENVIRONMENT=Development"

set "USE_LOCALDB="
if not defined ConnectionStrings__WalletDb set "USE_LOCALDB=1"
if not defined ConnectionStrings__WalletDb set "ConnectionStrings__WalletDb=Server=(localdb)\MSSQLLocalDB;Database=QBWalletDev;Integrated Security=true"

if not defined Logging__Spool__Directory set "Logging__Spool__Directory=%~dp0src\QBWallet.WebApi\App_Data\logspool"

rem One random signing key per machine, so the API accepts the tokens made by "devdata login".
if not defined Authentication__Jwt__SigningKey for /f "delims=" %%k in ('powershell -NoProfile -Command "$f = Join-Path $env:LOCALAPPDATA 'QBWallet\jwt-dev-key.txt'; if (-not (Test-Path $f)) { New-Item -ItemType Directory -Force (Split-Path $f) | Out-Null; Set-Content $f ([guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')) }; Get-Content $f"') do set "Authentication__Jwt__SigningKey=%%k"
exit /b 0
