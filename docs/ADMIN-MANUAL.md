# QBWallet support and administration manual

This manual is for authorized support and operations staff working with the current **test-only preview**. It describes existing behavior and safe escalation, not a production operating procedure. See the [user manual](USER-MANUAL.md), [QA guide](QA-PLAN.md), [setup instructions](../README.md), and [security report](../SECURITY-REPORT.md).

## 1. Scope and authority

QBWallet has a built-in **admin console** (section 2) with one role, administrator, which has full access. There is no read-only support role, impersonation, user deletion, account linking, recovery codes, content moderation queue, payment ledger, exchange, or payout control. Do not promise these capabilities, and use the console rather than direct database edits.

The app supports external Google/Facebook sign-in, authenticator MFA, regtest-only wallet creation/recovery, owner-managed preview listings and private files, a session cart, test orders without payment, a manual estimate, and pooled lotteries on valueless practice credits. There is no real-funds functionality. See the user manual for exact steps and limitations.

**Never request or accept a user's recovery phrase, authenticator secret or setup URI, one-time code, password, access token, Vault credential, private listing file, or unredacted screenshot containing them.** Do not ask a user to send real funds or enter a real recovery phrase. Follow internal incident and privacy procedures if a secret is disclosed.

## 2. Admin console

### Become an administrator

1. Sign in to the app once, so the account exists.
2. On the server, from the repository root, run `grant-admin.bat you@example.com` (the account's user ID also works). For a deployed API, run `dotnet QBWallet.WebApi.dll grant-admin you@example.com` with the same database configuration.
3. Reload the app and sign in. An **Admin** link appears in the menu.

The first administrator can only be created this way; nobody can make themselves one from the website. Later administrators can be added from the **Users** tab. Keep the number small and keep at least two, because you cannot suspend yourself, remove your own role, reset your own authenticator, or adjust your own credits.

Every change asks for a reason (5 to 500 characters) and is recorded with the time, administrator and details in **Audit log**. Verify the requester first (section 3) and put the ticket number in the reason. Do not put secrets in a reason.

### Tabs

| Tab | What you can do |
|---|---|
| Overview | Counts of accounts, wallets, stores, orders and open lotteries; test sales and commission totals. Cancelled orders are excluded. |
| Users | Search by email, username or user ID. See sign-in provider, MFA and lockout state, public wallet addresses and activity counts. Correct username, email or phone; suspend or restore; unlock; reset the authenticator; add or remove the admin role; add or remove practice credits. |
| Settings | Application name, theme (midnight, ocean, violet, light), accent colour, announcement, turn marketplace or lottery off, close new registrations, commission rates and lottery limits. **Preview theme** shows a theme on your screen only, until you save or discard. |
| Orders | The 50 newest orders. Correct a status between Placed and Fulfilled, or cancel either, which returns the stock. Cancelled is final. |
| Catalog | Search by product or store name (50 newest matches). Correct or remove a product and correct its store's name and description. A store with no products cannot be reached here. |
| Lotteries | The 50 newest pools. Cancel an open pool and refund every ticket. Seeds, tickets and results cannot be edited. |
| Audit log | All administrative changes, newest first. |
| Logs | Database and Vault status, application log entries (filter and search), logging settings, outage alert recipients, mail server and a test email. See [Logging](LOGGING.md). |

### What changes do

- **Suspend** blocks sign-in and every signed-in request immediately. The account's data, listings and lottery tickets stay; remove listings separately if needed. Accounts cannot be deleted.
- **Reset authenticator** makes the user enrol again at next sign-in. Confirm identity carefully: this is how an account takeover would be attempted. It does not end a session already signed in (up to 15 minutes), so suspend first if the account may be compromised.
- **Email correction** changes the stored address and marks it unconfirmed. It does not change which Google or Facebook identity signs in.
- **Turning a feature off** stops new stores, listings, orders, lotteries and ticket purchases. People can still view their history, and cancellations still work.
- **Closing registrations** blocks new accounts only; existing users sign in as usual.
- **Commission changes** apply to new orders and new lotteries. Existing ones keep their rate.
- The announcement and theme reach other users when they next load the app. The announcement is shown only after sign-in.

The console never shows recovery phrases, private keys or authenticator secrets, and cannot move wallet funds.

## 3. First-response workflow

1. Verify the requester through your organization's approved support process without collecting secrets. Confirm the affected environment is a test environment and establish permission before inspecting any account information.
2. Record the page, action, approximate time and time zone, sanitized error message, browser/device, reproducibility, and a support ticket identifier. If an HTTP status is available, record the status and endpoint path only; omit request/response bodies, authorization headers, cookies, URL fragments, and query values that may contain secrets.
3. Check whether the request is for an unavailable feature. Explain the limitation rather than presenting a workaround that involves real assets.
4. Reproduce with separate test identities and harmless data in an isolated environment. Do not impersonate users or use their credentials, and change their data only as a verified, ticketed correction in the admin console.
5. Escalate with sanitized evidence to the service owner. For a suspected security or secret-exposure incident, follow the incident process immediately.
6. Confirm the outcome with the requester. Do not claim a wallet, balance, order, file, payment, or drawing was recovered unless its actual state was independently verified.

Customer data may be sensitive even in test environments. Apply least-privilege access, retention, and approved redaction rules. The audit log covers administrator changes only, not what was viewed; **Logs** records requests that change something, sign-ins and errors. Use the organization's ticketing for the support history.

## 4. Triage guide

| Symptom | Current behavior or likely area | Safe next action |
|---|---|---|
| Can't sign in / provider callback fails | Check provider configuration, callback URLs, consent, API and frontend origins, and availability. External sign-in is the only registration method. | Ask which provider was used, not for credentials. Escalate provider/configuration errors. |
| Existing-email conflict | A new external identity whose email matches an existing account can be rejected. There is no self-service account linking. | Ask the user to retry the provider originally used. Escalate account-linking requests; do not merge records manually. |
| Invalid authenticator code / returned to sign-in | The API returns 401 for an invalid code, and the frontend clears its in-memory token on a 401. Repeated invalid codes (default 5) lock the account for a short period (default 5 minutes) and return 429. | Check device clock and current code without asking to see it; sign in again if required. Wait out the lockout, or after verifying identity use **Users > Unlock sign-in**. |
| Lost authenticator | No recovery codes. An administrator can reset the enrolment. | User may restore their authenticator provider's own backup. Otherwise verify identity, then use **Users > Reset authenticator**. |
| "Your account is suspended" | An administrator suspended it. | Check **Audit log** for the reason; restore only with the right approval. |
| "New registrations are closed" or a feature is paused | Turned off in **Settings**. | Confirm it is intended. |
| Refresh or new tab asks for sign-in | Tokens are stored in browser memory and there is no refresh-token flow. | Sign in and complete MFA again. The marketplace cart is also ephemeral. Lottery tickets and credits are saved. |
| Session expires | The pending MFA token lasts 5 minutes and the completed-MFA token 15 minutes; validation permits a small clock skew. No automatic refresh exists. | Sign in again. Avoid promising that idle time alone is the expiry trigger. |
| Wallet creation/recovery disabled | The frontend disables these actions when node status cannot be loaded. A valid regtest connection is needed; Vault and database are also required to create/recover. | Check the node status and services in the isolated environment. Do not ask for a phrase. |
| Wallet operation fails | API, SQL, Vault, node, configuration, or rate limit may be involved. The UI presents a general error for several failures. | Record sanitized status/time and check service logs and dependencies. Search **Admin > Logs** for the path or trace ID. A 503 is commonly a node problem; a Vault outage takes the whole app offline instead. |
| Invalid or duplicate recovery | Invalid phrase returns 400; the same derived regtest address already registered to the account returns 409. | Ask the user to check their **test** phrase privately and verify whether that wallet is already listed. Never request the phrase. |
| Missing phrase | The interface displays it once at creation and does not provide a redisplay function. | Do not promise recovery. If appropriate, have the user create a new test wallet under the approved test procedure. |
| Missing balance, deposit, send, or transaction | Balance indexing, in-app funding, signing, broadcast, and automatic transaction indexing are absent. | Explain the limitation. Existing history is only stored records and is not node-verified. |
| Store creation says it already exists | One store per account; conflicting creation returns 409. | Have the user re-open Marketplace after signing in again if necessary. Store edit is available to administrators in **Catalog**; deleting or reassigning a store is not implemented. |
| Listing edit or file operation says it changed | Product revisions detect stale changes; updates and attachment changes can return 409. | Refresh inventory, review the latest state, and retry once. Do not overwrite or delete data manually. |
| Upload failed | Empty or over-2,000,000-byte files, invalid filenames, stale revisions, service errors, or rate limiting can cause failure. Only owners can manage files. | Confirm size and ownership without requesting the file. Wait after rate limiting, refresh inventory, then retry with a harmless test file. |
| Cart disappears or stock/price differs | Cart is page-local, is not reserved, and may reflect a previously loaded product. | Explain it resets on leaving/refreshing. Refresh the storefront and rebuild the test cart. Check **My purchases** to see whether an order was placed. |
| Test order rejected | 409 for a changed price, short stock, removed listing or duplicate submission; 400 for ordering from one's own store; 429 after 10 checkouts per minute. | Have the user remove the item, refresh the storefront and add it again. |
| Order cannot be cancelled or fulfilled | Only a **Placed** order can change. Buyers can cancel their own; only the seller can fulfil. | Refresh the page and check the status. After verifying the problem, correct it in **Orders**. Cancelled is final. |
| Payment, refund, exchange, prize, or delivery requested | Orders are test records; no payment exists. The conversion is only a manual estimate and lottery credits are valueless. | Explain that no money or crypto can be charged, refunded, exchanged, awarded, or delivered. Escalate claims of external real-money requests as appropriate. |
| Disputed lottery result or credit balance | Tickets, prizes and commission are stored. Winners are derived from the published seed. | Ask the user to use **Verify draw**. Check their tickets with the query below. Escalate a mismatch as a security incident. |
| Lottery will not draw | It draws only when every ticket is sold. | The creator can cancel it for a full refund; after the expiry period any ticket holder can. |
| Lottery request rejected | 400: disclaimer not accepted or invalid setup. 409: sold out, per-player limit, too few credits, five open lotteries, or a simultaneous change. 429: over 20 lottery actions a minute. | Refresh the page and check tickets before retrying. |
| "QBWallet is offline" | The API cannot use Vault (`503` with `"offline": true`). Administrators are emailed if mail is configured. | Escalate to the Vault operator at once. Check that Vault is running and unsealed and that the token is valid. The app recovers by itself. |
| Database offline alert | Users see errors; log entries are saved in the API's `App_Data\logspool` folder. | Escalate to the database operator. Do not delete the folder; it is copied to the database and emptied on recovery. |
| Finding what happened to a user | **Admin > Logs**, set **Show** to **Everything** and search the user ID, trace ID or path. | Share only sanitized entries. |

### Commission and lottery settings

Change rates and limits in **Admin > Settings**; changes apply to the next request and are recorded in the audit log. The queries below are read-only checks for the designated database operator.

```sql
-- Current rates: RateBasisPoints 500 = 5%; FlatFee is cents (sales) or credits (lottery)
SELECT * FROM CommissionRates;
SELECT * FROM LotterySettings;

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

For authorized debugging only: `400` generally indicates invalid request data; `401` missing/invalid authentication or an invalid MFA code; `403` an authenticated token missing the required MFA policy or admin role, a suspended account, or closed registration; `404` a missing or non-owned resource; `409` a duplicate or stale update; `413` an oversized request; `429` rate limiting; and `503` an unavailable/unconfigured regtest node, or the whole app being offline without Vault. These are not exhaustive diagnoses. Do not log bearer tokens or secret-bearing payloads while collecting evidence.

The `mfa` fixed-window policy allows five requests per minute per account in a process and is used by MFA verification and regtest wallet create/recover. The separate upload policy allows five uploads per minute, and checkout ten, and lottery actions twenty, per account in a process. These are not a shared, distributed production rate limiter. Wait for a new window; avoid repeated retries.

For monitoring, `GET /health/live` checks the API process and `GET /health/ready` also checks Vault and the database (503 if either is unreachable).

## 5. Environment and service operations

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
- **Vault:** The whole app is offline without it (see [Logging and Vault](LOGGING.md)). Check the configured address, trusted TLS certificate, token lifecycle, transit mount/key, scoped encrypt/decrypt permissions and read/write access to the logging settings without revealing the token. Remote HTTP is rejected; the explicit HTTP loopback exception is for isolated Development only. Vault client redirects are disabled. The application does not acquire or renew Vault tokens automatically.
- **Bitcoin Core:** Check `Bitcoin:Regtest:Enabled`, loopback HTTP RPC URL, credentials, process availability, and that the node reports `regtest`. The status endpoint requires completed MFA and can return 503. Do not switch to a real-money network.
- **OAuth and frontend:** Check exact origin/callback registrations, identity provider availability, and browser network errors. Do not capture callback fragments, bearer tokens, or provider credentials. The frontend removes the pending-token fragment after reading it.

Do not run schema resets, delete wallets/files/users, rotate secrets, change identity records, or restart shared services without the relevant owner's approval and an environment-specific procedure. A failure during a write may leave the user uncertain whether it succeeded; inspect authorized non-secret state before asking for a retry.

## 6. Escalation and handoff

| Escalate to | Examples | Supply |
|---|---|---|
| Identity/application owner | Provider conflict, inaccessible MFA, unexpected authorization, repeated login failure | Provider name, sanitized symptom, time, environment, support ticket ID. |
| Application/database owner | Persistent listing errors, stale revisions, missing stored wallet/listing, migration or SQL failure | Sanitized status/path, time, affected test resource identifier through an approved channel, reproduction with test data. |
| Vault/node operator | Node unavailable, wrong network, Vault TLS/token/policy failure | Environment, sanitized service error type and time; never credentials or secret payloads. |
| Security/incident response | Suspected secret disclosure, attempted real-money use, unauthorized access report | Follow the incident process; preserve only approved redacted evidence and do not handle exposed secrets in tickets. |
| Product owner | Checkout, funding, exchange, moderation, account deletion or linking, lottery payout, or other unsupported capability | Requested outcome and business context; clearly label the feature unavailable. |

## 7. Verification and release limitations

Run the [QA guide](QA-PLAN.md) against isolated services. The README describes unit/frontend tests and optional SQL, Vault, and Bitcoin Core integrations. Skipped tests are **not** passed tests. A successful test run does not establish that production infrastructure, third-party packages, or real-money operations are secure or ready for release.

Before any real-world deployment, the owners must separately design and validate operational controls, account recovery, monitoring, privacy, moderation, payments and payouts, independently reviewed draw procedures, applicable jurisdictional and age controls, and required authorizations. These controls are not provided by the preview.
