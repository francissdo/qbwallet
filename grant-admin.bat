@echo off
rem Makes an existing account an administrator. Sign in to the app once first.
rem Usage: grant-admin.bat you@example.com   (or the account's user ID)
setlocal
set "ROOT=%~dp0"
if "%~1"=="" echo Usage: grant-admin.bat you@example.com& exit /b 1
if exist "%ROOT%start-debug.local.bat" call "%ROOT%start-debug.local.bat"
set "ASPNETCORE_ENVIRONMENT=Development"
set "DOTNET_ENVIRONMENT=Development"
if not defined ConnectionStrings__WalletDb set "ConnectionStrings__WalletDb=Server=(localdb)\MSSQLLocalDB;Database=QBWalletDev;Integrated Security=true"
dotnet run --project "%ROOT%src\QBWallet.WebApi" --no-launch-profile -- grant-admin "%~1"
