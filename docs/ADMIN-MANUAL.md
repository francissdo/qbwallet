# QBWallet support and administration manual

This manual is for authorized support and operations staff working with the current **test-only preview**. It describes existing behavior and safe escalation, not a production operating procedure. See the [user manual](USER-MANUAL.md), [QA guide](QA-PLAN.md), [setup instructions](../README.md), and [security report](../SECURITY-REPORT.md).

## 1. Scope and authority

QBWallet does **not** currently have an admin console, support role, impersonation feature, user search, user-deletion workflow, account-linking workflow, MFA reset/recovery-code flow, moderation tools, admin order management, payment ledger, exchange, or payout controls. Do not promise these capabilities or treat direct database edits as a supported alternative.

The app supports external Google/Facebook sign-in, authenticator MFA, regtest-only wallet creation/recovery, owner-managed preview listings and private files, a session cart, test orders without payment, a manual estimate, and pooled lotteries on valueless practice credits. There is no real-funds functionality. See the user manual for exact steps and limitations.

**Never request or accept a user's recovery phrase, authenticator secret or setup URI, one-time code, password, access token, Vault credential, private listing file, or unredacted screenshot containing them.** Do not ask a user to send real funds or enter a real recovery phrase. Follow internal incident and privacy procedures if a secret is disclosed.

## 2. First-response workflow

1. Verify the requester through your organization's approved support process without collecting secrets. Confirm the affected environment is a test environment and establish permission before inspecting any account information.
2. Record the page, action, approximate time and time zone, sanitized error message, browser/device, reproducibility, and a support ticket identifier. If an HTTP status is available, record the status and endpoint path only; omit request/response bodies, authorization headers, cookies, URL fragments, and query values that may contain secrets.
3. Check whether the request is for an unavailable feature. Explain the limitation rather than presenting a workaround that involves real assets.
4. Reproduce with separate test identities and harmless data in an isolated environment. Do not impersonate users, use their credentials, or change their data to troubleshoot.
5. Escalate with sanitized evidence to the service owner. For a suspected security or secret-exposure incident, follow the incident process immediately.
6. Confirm the outcome with the requester. Do not claim a wallet, balance, order, file, payment, or drawing was recovered unless its actual state was independently verified.

Customer data may be sensitive even in test environments. Apply least-privilege access, retention, and approved redaction rules. The app does not supply a built-in support audit trail or correlation ID; use the organization's existing ticketing and operational logging process if available.

## 3. Triage guide

| Symptom | Current behavior or likely area | Safe next action |
|---|---|---|
| Can't sign in / provider callback fails | Check provider configuration, callback URLs, consent, API and frontend origins, and availability. External sign-in is the only registration method. | Ask which provider was used, not for credentials. Escalate provider/configuration errors. |
| Existing-email conflict | A new external identity whose email matches an existing account can be rejected. There is no self-service account linking. | Ask the user to retry the provider originally used. Escalate account-linking requests; do not merge records manually. |
| Invalid authenticator code / returned to sign-in | The API returns 401 for an invalid code, and the frontend clears its in-memory token on a 401. Repeated invalid codes (default 5) lock the account for a short period (default 5 minutes) and return 429. | Check device clock and current code without asking to see it; sign in again if required. Allow the lockout or rate-limit window to expire before retrying; do not edit lockout fields. |
| Lost authenticator | No QBWallet MFA reset or recovery-code UI exists. | User may restore their authenticator provider's own backup; otherwise escalate to the identity/service owner. Do not reset database fields as an ad hoc procedure. |
| Refresh or new tab asks for sign-in | Tokens are stored in browser memory and there is no refresh-token flow. | Sign in and complete MFA again. The marketplace cart is also ephemeral. Lottery tickets and credits are saved. |
| Session expires | The pending MFA token lasts 5 minutes and the completed-MFA token 15 minutes; validation permits a small clock skew. No automatic refresh exists. | Sign in again. Avoid promising that idle time alone is the expiry trigger. |
| Wallet creation/recovery disabled | The frontend disables these actions when node status cannot be loaded. A valid regtest connection is needed; Vault and database are also required to create/recover. | Check the node status and services in the isolated environment. Do not ask for a phrase. |
| Wallet operation fails | API, SQL, Vault, node, configuration, or rate limit may be involved. The UI presents a general error for several failures. | Record sanitized status/time and check service logs and dependencies. A 503 is commonly a node problem; Vault or database errors can surface differently. |
| Invalid or duplicate recovery | Invalid phrase returns 400; the same derived regtest address already registered to the account returns 409. | Ask the user to check their **test** phrase privately and verify whether that wallet is already listed. Never request the phrase. |
| Missing phrase | The interface displays it once at creation and does not provide a redisplay function. | Do not promise recovery. If appropriate, have the user create a new test wallet under the approved test procedure. |
| Missing balance, deposit, send, or transaction | Balance indexing, in-app funding, signing, broadcast, and automatic transaction indexing are absent. | Explain the limitation. Existing history is only stored records and is not node-verified. |
| Store creation says it already exists | One store per account; conflicting creation returns 409. | Have the user re-open Marketplace after signing in again if necessary. Store edit/delete and admin store reassignment are not implemented. |
| Listing edit or file operation says it changed | Product revisions detect stale changes; updates and attachment changes can return 409. | Refresh inventory, review the latest state, and retry once. Do not overwrite or delete data manually. |
| Upload failed | Empty or over-2,000,000-byte files, invalid filenames, stale revisions, service errors, or rate limiting can cause failure. Only owners can manage files. | Confirm size and ownership without requesting the file. Wait after rate limiting, refresh inventory, then retry with a harmless test file. |
| Cart disappears or stock/price differs | Cart is page-local, is not reserved, and may reflect a previously loaded product. | Explain it resets on leaving/refreshing. Refresh the storefront and rebuild the test cart. Check **My purchases** to see whether an order was placed. |
| Test order rejected | 409 for a changed price, short stock, removed listing or duplicate submission; 400 for ordering from one's own store; 429 after 10 checkouts per minute. | Have the user remove the item, refresh the storefront and add it again. |
| Order cannot be cancelled or fulfilled | Only a **Placed** order can change. Buyers can cancel their own; only the seller can fulfil. | Refresh the page and check the status. There is no admin override. |
| Payment, refund, exchange, prize, or delivery requested | Orders are test records; no payment exists. The conversion is only a manual estimate and lottery credits are valueless. | Explain that no money or crypto can be charged, refunded, exchanged, awarded, or delivered. Escalate claims of external real-money requests as appropriate. |
| Disputed lottery result or credit balance | Tickets, prizes and commission are stored. Winners are derived from the published seed. | Ask the user to use **Verify draw**. Check their tickets with the query below. Escalate a mismatch as a security incident. |
| Lottery will not draw | It draws only when every ticket is sold. | The creator can cancel it for a full refund; after the expiry period any ticket holder can. |
| Lottery request rejected | 400: disclaimer not accepted or invalid setup. 409: sold out, per-player limit, too few credits, five open lotteries, or a simultaneous change. 429: over 20 lottery actions a minute. | Refresh the page and check tickets before retrying. |

### Commission and lottery settings

Only the designated database operator may run these, against the intended database, with the owner's approval. Changes apply to the next request; no restart is needed. There is no admin screen or change history, so record who changed what and why.

```sql
-- Current rates: RateBasisPoints 500 = 5%; FlatFee is cents (sales) or credits (lottery)
SELECT * FROM CommissionRates;
UPDATE CommissionRates SET RateBasisPoints = 750 WHERE Feature = 'MarketplaceSale';
UPDATE CommissionRates SET RateBasisPoints = 1000 WHERE Feature = 'LotteryWinnings';

-- Lottery limits
UPDATE LotterySettings SET MaxPool = 50000, StartingCredits = 1000, ExpiryDays = 30 WHERE Id = 1;

-- Commission recorded to date
SELECT SUM(PlatformFeeCents) AS SalesCommissionCents FROM MarketplaceOrders WHERE Status <> 2;
SELECT SUM(Commission) AS LotteryCommissionCredits FROM LotteryTickets;

-- One user's lottery history (Status: 0 open, 1 drawn, 2 cancelled)
DECLARE @user uniqueidentifier = '<user id>';
SELECT l.Title, l.Status, t.Number, t.Place, t.Prize, t.Commission, t.PurchasedAtUtc
FROM LotteryTickets t JOIN Lotteries l ON l.Id = t.LotteryId WHERE t.BuyerId = @user ORDER BY t.PurchasedAtUtc DESC;
SELECT Balance FROM PracticeAccounts WHERE UserId = @user;
```

Do not edit tickets, seeds or drawn results. Never read an open lottery's `Seed` column or share it: it reveals the outcome.

### Useful HTTP distinctions

For authorized debugging only: `400` generally indicates invalid request data; `401` missing/invalid authentication or an invalid MFA code; `403` an authenticated token missing the required MFA policy; `404` a missing or non-owned resource; `409` a duplicate or stale update; `413` an oversized request; `429` rate limiting; and `503` an unavailable/unconfigured regtest node. These are not exhaustive diagnoses. Do not log bearer tokens or secret-bearing payloads while collecting evidence.

The `mfa` fixed-window policy allows five requests per minute per account in a process and is used by MFA verification and regtest wallet create/recover. The separate upload policy allows five uploads per minute, and checkout ten, and lottery actions twenty, per account in a process. These are not a shared, distributed production rate limiter. Wait for a new window; avoid repeated retries.

For monitoring, `GET /health/live` checks the API process and `GET /health/ready` also checks the database (503 if unreachable).

## 4. Environment and service operations

Only the designated technical operator should configure or restart services. Use a dedicated test database, an isolated Bitcoin Core **regtest** node, and a test Vault Transit key. Never point the preview or tests at a real-money wallet or production secrets. The [README](../README.md) lists configuration keys and migration instructions.

For an approved local development environment, after the dependencies and environment variables in the README are configured, an operator can start the API and frontend in separate terminals:

```powershell
# API terminal; local development only
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project .\src\QBWallet.WebApi\QBWallet.WebApi.csproj --no-launch-profile -- --urls http://localhost:5000

# Frontend terminal
Set-Location .\frontend
npm run dev
```

The default frontend is `http://localhost:5173` and the default API base is `http://localhost:5000`. Configure `Frontend:Origin`, `Api:PublicOrigin`, `VITE_API_BASE_URL`, and external-provider callback settings to match the actual deployment. A local HTTP setup is for isolated development only; approved deployments require HTTPS and appropriately configured proxies and origins. Both Google and Facebook credentials are required by the current API startup configuration.

### Dependency checks

- **SQL Server:** Confirm the configured database is reachable by the application identity and has the expected EF migrations. The API requires a connection string at startup. Do not run migration or cleanup commands against an unknown database. For an existing database, follow the backup and baseline warnings in the README.
- **Vault:** Check the configured address, trusted TLS certificate, token lifecycle, transit mount/key, and scoped encrypt/decrypt permissions without revealing the token. Remote HTTP is rejected; the explicit HTTP loopback exception is for isolated Development only. Vault client redirects are disabled. The application does not acquire or renew Vault tokens automatically.
- **Bitcoin Core:** Check `Bitcoin:Regtest:Enabled`, loopback HTTP RPC URL, credentials, process availability, and that the node reports `regtest`. The status endpoint requires completed MFA and can return 503. Do not switch to a real-money network.
- **OAuth and frontend:** Check exact origin/callback registrations, identity provider availability, and browser network errors. Do not capture callback fragments, bearer tokens, or provider credentials. The frontend removes the pending-token fragment after reading it.

Do not run schema resets, delete wallets/files/users, rotate secrets, change identity records, or restart shared services without the relevant owner's approval and an environment-specific procedure. A failure during a write may leave the user uncertain whether it succeeded; inspect authorized non-secret state before asking for a retry.

## 5. Escalation and handoff

| Escalate to | Examples | Supply |
|---|---|---|
| Identity/application owner | Provider conflict, inaccessible MFA, unexpected authorization, repeated login failure | Provider name, sanitized symptom, time, environment, support ticket ID. |
| Application/database owner | Persistent listing errors, stale revisions, missing stored wallet/listing, migration or SQL failure | Sanitized status/path, time, affected test resource identifier through an approved channel, reproduction with test data. |
| Vault/node operator | Node unavailable, wrong network, Vault TLS/token/policy failure | Environment, sanitized service error type and time; never credentials or secret payloads. |
| Security/incident response | Suspected secret disclosure, attempted real-money use, unauthorized access report | Follow the incident process; preserve only approved redacted evidence and do not handle exposed secrets in tickets. |
| Product owner | Checkout, funding, exchange, moderation, account administration, lottery payout, or other unsupported capability | Requested outcome and business context; clearly label the feature unavailable. |

## 6. Verification and release limitations

Run the [QA guide](QA-PLAN.md) against isolated services. The README describes unit/frontend tests and optional SQL, Vault, and Bitcoin Core integrations. Skipped tests are **not** passed tests. A successful test run does not establish that production infrastructure, third-party packages, or real-money operations are secure or ready for release.

Before any real-world deployment, the owners must separately design and validate operational controls, account recovery, monitoring, privacy, moderation, payments and payouts, independently reviewed draw procedures, applicable jurisdictional and age controls, and required authorizations. These controls are not provided by the preview.
