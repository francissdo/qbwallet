@echo off
rem Points the caller at Vault. A Vault of your own is used when Vault__Address is already set.
rem Sets variables in the caller, so no setlocal here.
if defined Vault__Address exit /b 0
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0start-vault-dev.ps1"
if errorlevel 1 exit /b 1
set /p Vault__Token=<"%LOCALAPPDATA%\QBWallet\vault\token.txt"
set "Vault__Address=http://127.0.0.1:8200"
set "Vault__AllowInsecureLoopback=true"
set "Vault__TransitKeyName=qbwallet-dev"
exit /b 0
