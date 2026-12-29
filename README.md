# QBWallet foundation

## Guides

- [Owner review](docs/OWNER-REVIEW.md): investor, CEO and IT view; revenue priorities and next 90 days.
- [Executive summary](docs/EXECUTIVE-SUMMARY.md) ([Word version](docs/QBWallet-Executive-Summary.docx)): what the product is, its status, roadmap, and risks.
- [Investor pitch deck](docs/pitch/QBWallet-Investor-Pitch.pptx): bracketed items must be completed before use.
- [Legal and financial drafts](docs/legals/README.md): NDA, disclaimers, licensing checklist, disclosures, ownership, and budget; attorney and accountant review required.
- [User manual](docs/USER-MANUAL.md) and [illustrated Word manual](docs/QBWallet-Illustrated-User-Manual.docx): available workflows and preview limitations.
- [Support and administration manual](docs/ADMIN-MANUAL.md): troubleshooting and operational handoff.
- [Logging, alerts and Vault availability](docs/LOGGING.md): outage behaviour, settings and Vault deployment advice.
- [QA execution guide](docs/QA-PLAN.md): test cases, prerequisites, and blocked requirements.
- [Architecture and flow diagrams](docs/diagrams): editable PowerPoint files; `13-planned-features.pptx` shows proposals that are not implemented.

## Run locally in debug mode

From Command Prompt in the repository root, run `start-debug.bat`. It builds the Debug configuration, then starts the API (`http://localhost:5000`) and the UI (`http://localhost:5173`) in separate windows. By default it creates and migrates a `QBWalletDev` database on SQL Server LocalDB.

Sign-in needs real Google or Facebook OAuth credentials. Set them, using the variable names under [Local configuration](#local-configuration), in a git-ignored `start-debug.local.bat` with lines such as `set "Authentication__Google__ClientId=..."`. Register `http://localhost:5000/signin-google` or `http://localhost:5000/signin-facebook` as the redirect URI.

The API stays offline without Vault. Install it once with `winget install Hashicorp.Vault`, then open a new command prompt. Unless you set `Vault__Address`, `start-debug.bat` starts, initializes and unseals a development-only Vault in a minimized window and creates the Transit key; its data is kept in `%LOCALAPPDATA%\QBWallet\vault`. See [Logging and Vault](docs/LOGGING.md#local-vault-and-remote-vault).

## Seed data, mock data and reset

**Seed data** is what every environment needs: the Admin role, application settings, lottery limits and commission rates. It is defined with `HasData` in [`WalletDbContext`](src/QBWallet.Infrastructure/Persistence/WalletDbContext.cs) and applied by the EF migrations, so development, stage, UAT and production receive it when they are migrated. Add new reference data there with a new migration. Changing an existing seed value also generates a migration that overwrites whatever an administrator set for it, so review generated migrations. Grant each environment's first administrator with `grant-admin.bat`.

**Mock data** and reset are for a developer's own machine only, through `devdata.bat`:

| Command | Effect |
| --- | --- |
| `devdata status` | Row counts for each table. |
| `devdata mock [--users N] [--seed N]` | Adds users (default 25, 5-500), an administrator, stores, products, orders, wallets, lotteries, a suspended account and log entries to a database without mock data. |
| `devdata reset` | Drops and rebuilds the database with seed data only, and removes unsent local logs and the saved log and email settings in Vault. |
| `devdata reload [--users N] [--seed N]` | `reset`, then `mock`. |
| `devdata login admin@mock.test` | With the app running, opens a signed-in session for a mock account and prints its authenticator code. No Google or Facebook credentials are needed. |

Stop the API before `reset` or `reload`; both ask you to type the database name (`--yes` skips this). Refresh the browser and sign in again afterwards. The external regtest node is not reset, and mock wallet transactions exist only in the database, not on its chain.

Mock data is synthetic. Do not copy production data to a developer machine, because it contains personal information. The tool is a separate project that no deployable project references and that is not published with the API. It refuses to run unless the environment is `Development`, SQL Server and Vault are on this machine, and the database name ends in `Dev`, `Test` or `Local`. Never give a stage, UAT or production database such a name on a machine that hosts it.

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
dotnet add src\QBWallet.WebApi package MailKit --version 5.2.1 --no-restore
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

For a **new, empty** SQL Server database, restore the pinned EF tool and apply the migrations after setting `ConnectionStrings__WalletDb`:

```powershell
dotnet tool restore --add-source https://api.nuget.org/v3/index.json
dotnet ef database update --project src\QBWallet.Infrastructure\QBWallet.Infrastructure.csproj --startup-project src\QBWallet.Infrastructure\QBWallet.Infrastructure.csproj
```

For a database already managed by these migrations, back it up before applying pending migrations with the same command. Do not apply the initial migration blindly to an existing database without migration history; establish an appropriate baseline first.

Create a Vault Transit key and grant the API identity only the encrypt/decrypt capabilities required for that key. The app uses Transit to wrap random per-operation data-encryption keys; local AEAD algorithms never persist the raw data key. `VAULT-TRANSIT` is an alternative provider that encrypts the seed directly through Vault. Vault Transit ciphertext contains its own key revision, while `KeyVersion` is the wallet's application-level migration revision.

Vault is mandatory: the API refuses requests while it cannot reach it. Besides the Transit key, the application needs a KV version 2 mount (`secret` by default) for its logging settings; the required policy and optional variables are in [Logging and Vault](docs/LOGGING.md#settings).

Vault requires an HTTPS URL and a trusted certificate. Redirects are disabled. For an isolated local Vault without TLS, HTTP is allowed only in the Development environment when `Vault__AllowInsecureLoopback=true` is explicitly set and the address uses a loopback IP such as `http://127.0.0.1:8200`. Never enable this exception for real secrets.

Set Google and Facebook OAuth redirect URIs to the API's `/signin-google` and `/signin-facebook` callback paths. Configure HTTPS and trusted reverse-proxy forwarded headers in production. The development `Api:PublicOrigin` and `Frontend:Origin` values are intentionally local-only.

## Bitcoin regtest node

The optional node-status integration uses the existing NBitcoin library and is disabled by default. Start a local Bitcoin Core node with `regtest=1`, RPC enabled, and credentials supplied through your local Bitcoin Core configuration. Set the following environment variables before starting the API:

```powershell
$env:Bitcoin__Regtest__Enabled = "true"
$env:Bitcoin__Regtest__RpcUrl = "http://127.0.0.1:18443/"
$env:Bitcoin__Regtest__RpcUser = "<local-rpc-user>"
$env:Bitcoin__Regtest__RpcPassword = "<local-rpc-password>"
```

Only HTTP URLs with a loopback IP and no path or embedded credentials are accepted. Keep RPC credentials out of source control and restrict access to the node. The API checks that the node reports `regtest` and exposes its block status only to MFA-authenticated users.

With Vault configured, the dashboard can create or recover a **test-only** wallet. Creation returns an English 24-word BIP-39 phrase once; save it securely before closing the dialog. Recovery accepts a valid English BIP-39 phrase without an additional passphrase. Both use the first native SegWit address at `m/84'/1'/0'/0/0`; the phrase is stored encrypted through the existing Vault-backed provider. Never enter a real wallet's phrase. Balances, chain indexing, additional addresses, and sending are not implemented.

## Marketplace preview

MFA-authenticated users can create one store, manage priced USD listings and inventory, browse listings, add products to a session-only cart, and place test orders. Inventory updates use revisions to detect conflicting edits. Cart contents are not reserved until an order is placed.

Placing an order creates one order per store, reduces stock, and records the platform commission. **No payment is taken.** Buyers can cancel a placed order; sellers can fulfil or cancel it and see gross sales, fees and net. Cancelling returns stock. The commission is set in the database (see below). Sellers cannot order from their own store. Apply the `AddMarketplaceOrders` and `AddCommissionsAndLottery` migrations before using orders.

Each listing can have one owner-only private file of up to 2,000,000 bytes; uploads are limited to five per minute per account. Files are stored in the application database, are not scanned, and cannot be accessed by buyers. Deleting a listing also deletes its file. The BTC conversion calculator uses a manually entered rate, not a live quote.

This is a test preview: payment, shipping, refunds, customer delivery, exchange execution, moderation, and production storage controls are not implemented. Do not use it to sell or transfer real goods, assets, or money.

## Health checks and CI

`GET /health/live` reports that the API process is running; `GET /health/ready` also checks Vault and the database and returns 503 if either is unreachable. GitHub Actions ([ci.yml](.github/workflows/ci.yml)) runs backend tests, frontend tests and the UI build; Dependabot proposes weekly updates.

## Admin console

Sign in once, then run `grant-admin.bat you@example.com` from the repository root to make that account an administrator. The **Admin** menu lets you change the application name, theme, accent colour and announcement, pause features or registrations, set commissions and lottery limits, support users (profile corrections, suspension, unlock, authenticator reset, practice credits), correct orders and listings, cancel lotteries, read the audit log and the application log, and configure logging and outage alerts. Run `start-debug.bat` or apply migrations first. See the [admin manual](docs/ADMIN-MANUAL.md#2-admin-console).

## Commission settings

Commission is stored per feature in the `CommissionRates` table, is edited in **Admin > Settings** (or with SQL), and takes effect without a restart. `RateBasisPoints` is the percentage (500 = 5%) and `FlatFee` is an optional fixed amount (cents for sales, credits for lottery prizes). Both default to 5% and 0. The percentage is rounded to the nearest unit, and commission never exceeds the amount it is taken from.

```sql
UPDATE CommissionRates SET RateBasisPoints = 750, FlatFee = 30 WHERE Feature = 'MarketplaceSale';  -- 7.5% + $0.30 per order
UPDATE CommissionRates SET RateBasisPoints = 1000 WHERE Feature = 'LotteryWinnings';               -- 10% of each prize
```

Existing orders keep their recorded fee. A lottery keeps the rate in force when it was created. Set a rate to 0 rather than deleting its row; a missing row falls back to 5%.

## Pooled lottery (practice credits)

Players create a pool by setting the ticket price, ticket count, per-player limit and prize split (up to 10 places totalling 100%). Others buy tickets. Selling the last ticket draws the winners and credits the prizes, less commission, in the same database save. The platform buys no tickets and funds no prizes. The creator can cancel an unfilled pool, and ticket holders can cancel one that has expired; all tickets are refunded. The disclaimer is shown on the page and must be accepted before creating or buying.

Limits are in the single `LotterySettings` row: `MaxPool` (default 10,000), `StartingCredits` (1,000) and `ExpiryDays` (30).

```sql
UPDATE LotterySettings SET MaxPool = 50000 WHERE Id = 1;
```

**Draw fairness:** the server generates a 256-bit random seed, publishes its SHA-256 hash before sales, and reveals the seed after the draw. Winners are derived from the seed with HMAC-SHA256, and **Verify draw** recomputes them in the browser. This shows the seed was not changed after the pool opened. It does not stop someone with database access from knowing the outcome in advance.

**Credits are not money.** They cannot be bought, withdrawn or exchanged. Do not connect this feature to real money or crypto: private operators generally cannot run lotteries in the United States, and taking a commission from one does not make the platform a bystander. See [legals](docs/legals).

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

Run backend validation with `dotnet test QBWallet.sln --no-restore`, and frontend tests and build with `npm test` and `npm run build` in `frontend`. Most API tests use an in-memory database and test key protector. Optional integration tests run when these variables are set:

- `QBWALLET_TEST_SQL`: a **dedicated, already migrated test database**. The tests insert and remove their own users, wallets, stores, and listings.
- `QBWALLET_TEST_VAULT_ADDRESS`, `QBWALLET_TEST_VAULT_TOKEN`, `QBWALLET_TEST_VAULT_KEY`: an isolated Vault with a pre-created Transit key.
- `QBWALLET_TEST_RPC_URL`, `QBWALLET_TEST_RPC_USER`, `QBWALLET_TEST_RPC_PASSWORD`: an isolated local Bitcoin Core regtest node.

With all variables present, the end-to-end wallet API test uses SQL Server, Vault Transit, and the regtest node together. Never point these test settings at production services.

## Security and scope

- Every `/api/wallet` endpoint requires a validated JWT with `amr=mfa`; the pre-MFA token is short-lived and only satisfies the MFA setup/verification policy.
- TOTP enrollment and verification use ASP.NET Core Identity's authenticator token provider. WebAuthn is not wired in this starter.
- Re-encryption operates on an existing wallet row, changes no Bitcoin key material, increments `KeyVersion`, and uses a SQL Server rowversion to detect concurrent updates.
- The frontend keeps the access token in memory and removes the OAuth callback fragment immediately. This starter has no refresh-token flow.
- The dashboard displays transaction records already stored for the selected wallet; it does not retrieve or verify transactions from the Bitcoin network.
- Wallet creation and recovery are regtest-only. Transaction construction/signing/broadcast and balance indexing are not implemented. The UI disables fund movement and must not be used with real funds.
- Production custodial use requires independent threat modeling, audited recovery/rotation procedures, managed Identity/Data Protection key persistence, Vault policy hardening, monitoring, rate limits, and external security review.
