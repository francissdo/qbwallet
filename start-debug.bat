@echo off
rem Starts QBWallet locally in debug mode: API first (http://localhost:5000), then UI (http://localhost:5173).
rem Put your own settings and secrets in start-debug.local.bat (git-ignored), for example:
rem   set "Authentication__Google__ClientId=..."
setlocal
set "ROOT=%~dp0"
if exist "%ROOT%start-debug.local.bat" call "%ROOT%start-debug.local.bat"

set "ASPNETCORE_ENVIRONMENT=Development"
set "DOTNET_ENVIRONMENT=Development"
if not defined Logging__LogLevel__Default set "Logging__LogLevel__Default=Debug"
if not defined Logging__LogLevel__Microsoft.AspNetCore set "Logging__LogLevel__Microsoft.AspNetCore=Information"
set "VITE_API_BASE_URL=http://localhost:5000"

set "USE_LOCALDB="
if not defined ConnectionStrings__WalletDb set "USE_LOCALDB=1"
if not defined ConnectionStrings__WalletDb set "ConnectionStrings__WalletDb=Server=(localdb)\MSSQLLocalDB;Database=QBWalletDev;Integrated Security=true"

if not defined Authentication__Jwt__SigningKey for /f "delims=" %%k in ('powershell -NoProfile -Command "[guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')"') do set "Authentication__Jwt__SigningKey=%%k"

set "PLACEHOLDER_OAUTH="
if not defined Authentication__Google__ClientId if not defined Authentication__Facebook__AppId set "PLACEHOLDER_OAUTH=1"
if not defined Authentication__Google__ClientId set "Authentication__Google__ClientId=local-placeholder"
if not defined Authentication__Google__ClientSecret set "Authentication__Google__ClientSecret=local-placeholder"
if not defined Authentication__Facebook__AppId set "Authentication__Facebook__AppId=local-placeholder"
if not defined Authentication__Facebook__AppSecret set "Authentication__Facebook__AppSecret=local-placeholder"

where dotnet >nul 2>&1
if errorlevel 1 echo ERROR: .NET SDK not found. Install the .NET 11 SDK.& goto :fail

where npm >nul 2>&1
if not errorlevel 1 goto :node_ready
for /d %%v in ("%ProgramFiles%\Microsoft Visual Studio\*") do for /d %%e in ("%%v\*") do if exist "%%e\MSBuild\Microsoft\VisualStudio\NodeJs\npm.cmd" set "NODE_DIR=%%e\MSBuild\Microsoft\VisualStudio\NodeJs"
if not defined NODE_DIR echo ERROR: Node.js not found. Install Node.js 22.12 or later.& goto :fail
set "PATH=%NODE_DIR%;%PATH%"
:node_ready

powershell -NoProfile -Command "if (Get-NetTCPConnection -State Listen -LocalPort 5000,5173 -ErrorAction SilentlyContinue) { exit 1 }"
if errorlevel 1 echo ERROR: Port 5000 or 5173 is already in use. Close the running API/UI windows first.& goto :fail

echo.
echo [1/5] Building the solution (Debug)...
dotnet restore "%ROOT%QBWallet.sln" --source https://api.nuget.org/v3/index.json
if errorlevel 1 goto :fail
dotnet build "%ROOT%QBWallet.sln" -c Debug --no-restore
if errorlevel 1 goto :fail

echo.
echo [2/5] Preparing the database and Vault...
if not defined USE_LOCALDB echo Using your ConnectionStrings__WalletDb. Migrations are NOT applied automatically; see README.md.& goto :database_ready
sqllocaldb start MSSQLLocalDB
if errorlevel 1 echo ERROR: Could not start SQL Server LocalDB.& goto :fail
pushd "%ROOT%"
dotnet tool restore --add-source https://api.nuget.org/v3/index.json
if errorlevel 1 popd & goto :fail
dotnet ef database update --project src\QBWallet.Infrastructure --startup-project src\QBWallet.Infrastructure
if errorlevel 1 popd & goto :fail
popd
:database_ready

rem The API stays offline without Vault. A Vault of your own is used when Vault__Address is set.
if defined Vault__Address goto :vault_ready
powershell -NoProfile -ExecutionPolicy Bypass -File "%ROOT%start-vault-dev.ps1"
if errorlevel 1 goto :fail
set /p Vault__Token=<"%LOCALAPPDATA%\QBWallet\vault\token.txt"
set "Vault__Address=http://127.0.0.1:8200"
set "Vault__AllowInsecureLoopback=true"
set "Vault__TransitKeyName=qbwallet-dev"
:vault_ready

echo.
echo [3/5] Checking UI packages...
if exist "%ROOT%frontend\node_modules\.bin\vite.cmd" goto :packages_ready
pushd "%ROOT%frontend"
call npm install
if errorlevel 1 popd & goto :fail
popd
:packages_ready

echo.
echo [4/5] Starting the API...
start "QBWallet API" /d "%ROOT%src\QBWallet.WebApi" cmd /k dotnet run --no-build -c Debug --no-launch-profile --urls http://localhost:5000
powershell -NoProfile -Command "for ($i = 0; $i -lt 90; $i++) { try { (New-Object Net.Sockets.TcpClient('localhost', 5000)).Close(); exit 0 } catch { Start-Sleep 1 } }; exit 1"
if errorlevel 1 echo ERROR: The API did not start. Check the "QBWallet API" window.& goto :fail

echo.
echo [5/5] Starting the UI...
start "QBWallet UI" /d "%ROOT%frontend" cmd /k npm run dev
powershell -NoProfile -Command "for ($i = 0; $i -lt 60; $i++) { try { (New-Object Net.Sockets.TcpClient('localhost', 5173)).Close(); exit 0 } catch { Start-Sleep 1 } }; exit 1"
if errorlevel 1 echo ERROR: The UI did not start. Check the "QBWallet UI" window.& goto :fail

echo.
echo API: http://localhost:5000
echo UI:  http://localhost:5173
echo To stop, press Ctrl+C in the "QBWallet API" and "QBWallet UI" windows.
if defined PLACEHOLDER_OAUTH echo WARNING: Sign-in will not work until you set Google or Facebook credentials in start-debug.local.bat.
if not defined QBWALLET_NO_BROWSER start "" http://localhost:5173
exit /b 0

:fail
echo Startup failed.
exit /b 1
