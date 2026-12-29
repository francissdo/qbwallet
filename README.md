# QBWallet foundation

## CLI setup

The checked-in projects target .NET 11 because that is the SDK available during scaffolding; .NET 11 satisfies the requested .NET 8+ baseline. These commands reproduce this workspace:

```powershell
dotnet new sln -n QBWallet --format sln
dotnet new classlib -n QBWallet.Domain -o src\QBWallet.Domain --framework net11.0
dotnet new classlib -n QBWallet.Application -o src\QBWallet.Application --framework net11.0
dotnet new classlib -n QBWallet.Infrastructure -o src\QBWallet.Infrastructure --framework net11.0
dotnet new webapi -n QBWallet.WebApi -o src\QBWallet.WebApi --framework net11.0 --use-controllers
dotnet sln QBWallet.sln add src\QBWallet.Domain\QBWallet.Domain.csproj src\QBWallet.Application\QBWallet.Application.csproj src\QBWallet.Infrastructure\QBWallet.Infrastructure.csproj src\QBWallet.WebApi\QBWallet.WebApi.csproj --in-root
dotnet add src\QBWallet.Application\QBWallet.Application.csproj reference src\QBWallet.Domain\QBWallet.Domain.csproj
dotnet add src\QBWallet.Infrastructure\QBWallet.Infrastructure.csproj reference src\QBWallet.Domain\QBWallet.Domain.csproj src\QBWallet.Application\QBWallet.Application.csproj
dotnet add src\QBWallet.WebApi\QBWallet.WebApi.csproj reference src\QBWallet.Application\QBWallet.Application.csproj src\QBWallet.Infrastructure\QBWallet.Infrastructure.csproj

dotnet add src\QBWallet.Infrastructure package Microsoft.AspNetCore.Identity.EntityFrameworkCore --version 11.0.1 --no-restore
dotnet add src\QBWallet.Infrastructure package Microsoft.EntityFrameworkCore.SqlServer --version 11.0.1 --no-restore
dotnet add src\QBWallet.Infrastructure package Microsoft.EntityFrameworkCore.Tools --version 11.0.1 --no-restore
dotnet add src\QBWallet.Infrastructure package NBitcoin --version 7.0.42 --no-restore
dotnet add src\QBWallet.Infrastructure package VaultSharp --version 1.17.5.1 --no-restore
dotnet add src\QBWallet.WebApi package Microsoft.AspNetCore.Authentication.Google --version 11.0.1 --no-restore
dotnet add src\QBWallet.WebApi package Microsoft.AspNetCore.Authentication.Facebook --version 11.0.1 --no-restore
dotnet add src\QBWallet.WebApi package Microsoft.AspNetCore.Authentication.JwtBearer --version 11.0.1 --no-restore
dotnet add src\QBWallet.WebApi package Microsoft.Bcl.Cryptography --version 11.0.1 --no-restore
dotnet add src\QBWallet.WebApi package FluentValidation.AspNetCore --version 11.3.0 --no-restore
dotnet add src\QBWallet.WebApi package Microsoft.Extensions.Http.Resilience --version 11.0.0 --no-restore
dotnet restore QBWallet.sln --source https://api.nuget.org/v3/index.json

npm create vite@latest frontend -- --template react-ts
Set-Location frontend
npm install
npm install axios react-router-dom
npm install --save-dev tailwindcss @tailwindcss/vite
```

In this workspace, the projects and package references are already generated. For .NET 8, retarget projects and select the latest supported 8.x package servicing versions before deployment.
Restore this solution with `dotnet restore QBWallet.sln --source https://api.nuget.org/v3/index.json` if your inherited NuGet configuration only enables the legacy v2 feed.
The Vite 8 starter requires Node.js 20.19+ or 22.12+.

## Local configuration

Supply secrets through a secret manager or environment variables, never in `appsettings.json` or source control. The API requires:

```powershell
$env:ConnectionStrings__WalletDb = "Server=localhost;Database=QBWallet;User Id=...;Password=...;TrustServerCertificate=False;Encrypt=True"
$env:Authentication__Jwt__Issuer = "QBWallet"
$env:Authentication__Jwt__Audience = "QBWallet.Web"
$env:Authentication__Jwt__SigningKey = "<at-least-32-random-UTF8-bytes>"
$env:Authentication__Google__ClientId = "<google-client-id>"
$env:Authentication__Google__ClientSecret = "<google-client-secret>"
$env:Authentication__Facebook__AppId = "<facebook-app-id>"
$env:Authentication__Facebook__AppSecret = "<facebook-app-secret>"
$env:Vault__Address = "https://127.0.0.1:8200"
$env:Vault__Token = "<short-lived-vault-token>"
$env:Vault__TransitKeyName = "qbwallet-data"
$env:Api__PublicOrigin = "https://api.example.test"
$env:Frontend__Origin = "https://wallet.example.test"
```

Create a Vault Transit key and grant the API identity only the encrypt/decrypt capabilities required for that key. The app uses Transit to wrap random per-operation data-encryption keys; local AEAD algorithms never persist the raw data key. `VAULT-TRANSIT` is an alternative provider that encrypts the seed directly through Vault. Vault Transit ciphertext contains its own key revision, while `KeyVersion` is the wallet's application-level migration revision.

Set Google and Facebook OAuth redirect URIs to the API's `/signin-google` and `/signin-facebook` callback paths. Configure HTTPS and trusted reverse-proxy forwarded headers in production. The development `Api:PublicOrigin` and `Frontend:Origin` values are intentionally local-only.

## Project layout

```text
src/
  QBWallet.Domain/          Entities
  QBWallet.Application/     Crypto abstractions and migration use case
  QBWallet.Infrastructure/  Identity, EF Core, Vault, and AEAD providers
  QBWallet.WebApi/           OAuth/MFA and MFA-protected wallet API
frontend/                    React + TypeScript + Vite + Tailwind starter
tests/QBWallet.Infrastructure.Tests/  AEAD and key-migration tests
```

Run backend validation with `dotnet test QBWallet.sln --no-restore`.

## Security and scope

- Every `/api/wallet` endpoint requires a validated JWT with `amr=mfa`; the pre-MFA token is short-lived and only satisfies the MFA setup/verification policy.
- TOTP enrollment and verification use ASP.NET Core Identity's authenticator token provider. WebAuthn is not wired in this starter.
- Re-encryption operates on an existing wallet row, changes no Bitcoin key material, increments `KeyVersion`, and uses a SQL Server rowversion to detect concurrent updates.
- The frontend keeps the access token in memory and removes the OAuth callback fragment immediately. This starter has no refresh-token flow.
- NBitcoin is installed, but wallet creation, seed backup/recovery, node integration, transaction construction/signing/broadcast, and balance indexing are intentionally not exposed. The UI disables fund movement and must not be used with real funds.
- Production custodial use requires independent threat modeling, audited recovery/rotation procedures, managed Identity/Data Protection key persistence, Vault policy hardening, monitoring, rate limits, and external security review.
