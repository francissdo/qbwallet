# Starts and unseals a Vault for local development only, on http://127.0.0.1:<Port>.
# Unlike "vault server -dev" it keeps its data, so wallets and settings survive restarts.
# The unseal key and root token are stored unprotected next to the data: never put real secrets in it.
param(
    [string]$DataDirectory = (Join-Path $env:LOCALAPPDATA 'QBWallet\vault'),
    [int]$Port = 8200,
    [string]$VaultExe = 'vault'
)
$ErrorActionPreference = 'Stop'
$address = "http://127.0.0.1:$Port"
$initFile = Join-Path $DataDirectory 'init.json'

function Invoke-Vault($Method, $Path, $Body, $Token) {
    $request = @{ Method = $Method; Uri = "$address/v1/$Path"; TimeoutSec = 10 }
    if ($Token) { $request.Headers = @{ 'X-Vault-Token' = $Token } }
    if ($Body) { $request.Body = ($Body | ConvertTo-Json); $request.ContentType = 'application/json' }
    Invoke-RestMethod @request
}

function Get-Health {
    try { Invoke-Vault Get 'sys/health?uninitcode=200&sealedcode=200&standbyok=true' } catch { $null }
}

$health = Get-Health
if (-not $health) {
    $command = Get-Command $VaultExe -ErrorAction SilentlyContinue
    if (-not $command) {
        throw 'Vault is not installed. Run "winget install Hashicorp.Vault", open a new command prompt and try again.'
    }
    New-Item -ItemType Directory -Force (Join-Path $DataDirectory 'data') | Out-Null
    $config = Join-Path $DataDirectory 'config.hcl'
    $storage = (Join-Path $DataDirectory 'data').Replace('\', '/')
    @"
storage "file" {
  path = "$storage"
}
listener "tcp" {
  address     = "127.0.0.1:$Port"
  tls_disable = true
}
disable_mlock = true
api_addr      = "$address"
"@ | Set-Content -Path $config -Encoding Ascii
    Start-Process -FilePath $command.Source -ArgumentList 'server', "-config=`"$config`"" -WindowStyle Minimized
    for ($i = 0; $i -lt 30 -and -not $health; $i++) {
        Start-Sleep 1
        $health = Get-Health
    }
    if (-not $health) { throw "Vault did not start on $address." }
}

if (-not $health.initialized) {
    $init = Invoke-Vault Put 'sys/init' @{ secret_shares = 1; secret_threshold = 1 }
    $init | ConvertTo-Json | Set-Content -Path $initFile -Encoding Ascii
}
if (-not (Test-Path $initFile)) {
    throw "A Vault that this script did not set up is using $address. Set Vault__Address and Vault__Token yourself."
}
$init = Get-Content -Raw $initFile | ConvertFrom-Json
if ((Get-Health).sealed) {
    Invoke-Vault Put 'sys/unseal' @{ key = $init.keys_base64[0] } | Out-Null
}

$token = $init.root_token
$mounts = (Invoke-Vault Get 'sys/mounts' $null $token).data.PSObject.Properties.Name
if ($mounts -notcontains 'transit/') { Invoke-Vault Post 'sys/mounts/transit' @{ type = 'transit' } $token | Out-Null }
if ($mounts -notcontains 'secret/') { Invoke-Vault Post 'sys/mounts/secret' @{ type = 'kv'; options = @{ version = '2' } } $token | Out-Null }
# Creating a key that already exists leaves it unchanged.
Invoke-Vault Post 'transit/keys/qbwallet-dev' $null $token | Out-Null

Set-Content -Path (Join-Path $DataDirectory 'token.txt') -Value $token -Encoding Ascii
Write-Host "Local development Vault is ready at $address (data in $DataDirectory)."
