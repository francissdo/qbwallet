# QBWallet QA execution guide

## 1. Purpose and release boundary

This guide is for a human or AI tester validating the current application, including normal, boundary, failure, and multi-user cases. It is a structured regression plan, not a guarantee that every possible failure or vulnerability has been found.

**Current release boundary:** this is a regtest wallet and marketplace/lottery preview. no real crypto, real recovery phrase, real payment, real purchase, customer delivery, live exchange, or real lottery ticket/prize is supported. Use isolated test services and synthetic data only. Do not send real funds, use production identities, upload private or unsafe content, or copy secrets into evidence.

Features explicitly unavailable must remain unavailable; confirming that a control is disabled is a **pass** for the current preview, but is **not** a pass for a future real-money requirement. Section 10 lists those requirements as blocked.

Related documents: [user manual](USER-MANUAL.md), [admin/support manual](ADMIN-MANUAL.md), and [setup and test commands](../README.md).

## 2. Execution rules

1. Record the tested commit/build, test environment, deployment/configuration identifiers (no secret values), browser/device and version, date/time, tester, and enabled integrations.
2. Use **Pass**, **Fail**, **Blocked**, or **Not applicable** for every case. A skipped automated test or unavailable dependency is **Blocked**, not Pass. Record the missing dependency and owner.
3. Execute cases with fresh isolated data where specified; avoid assuming test order except where a case references a named fixture. Do not alter another user's or a shared database's records.
4. Capture sanitized evidence: case ID, steps, expected/actual result, timestamp, browser, and redacted error/status. Never capture recovery phrases, MFA secrets or codes, tokens, cookies, passwords, private files, Vault credentials, or OAuth callback fragments. Disable or sanitize recordings, screenshots, traces, request bodies, and logs when secrets are on screen.
5. A human must perform any external-provider login or native approval unless explicitly authorized; an AI tester must not bypass authentication, access controls, CAPTCHA, consent, or user approval. Simulated identities, responses, and clocks are allowed only in an explicitly isolated automated test harness and must be labeled as mocks.
6. Destructive cases (delete, replacement, recovery, rate-limit, concurrency, and failure injection) require disposable accounts, listings, files, and services. Never restart shared services, change shared configuration, or reset databases without the owner's approval.
7. Tests involving live SQL, Vault, node, or OAuth are separate from mocked tests. Record which were actually exercised; do not infer live integration success from mocks.

Suggested priorities: **P0** = safety/authentication/critical workflow; **P1** = core function/data integrity; **P2** = usability/boundaries. Escalate unexpected exposure of real funds or secrets immediately.

## 3. Environment and fixtures

- An approved isolated environment containing the built frontend, API, a **dedicated migrated test SQL Server database**, test Vault Transit key, and local Bitcoin Core configured for **regtest**. Configure them as in the [README](../README.md); never use a real wallet or a production database.
- Two separate disposable external-provider identities, **Seller A** and **Buyer B**, each enrolled in MFA. For first-login tests, also have an unused disposable provider identity. For provider-conflict testing, arrange approved test identities that provide the same email claim if the identity provider allows it.
- On a developer's own machine, `devdata reload` gives a repeatable data set and `devdata login` signs in as a mock user (see [Seed data, mock data and reset](../README.md#seed-data-mock-data-and-reset)). This does not replace the external-provider sign-in cases.
- A disposable valid test recovery phrase created during this run and held only in an approved test-secret store; never paste it into the result record. Use a second account only for the cross-account recovery test.
- Harmless files sized 1 byte, exactly 2,000,000 bytes, and 2,000,001 bytes, plus an empty file. Create them in an approved test workspace; do not use executable or sensitive content.
- A listing priced `12.50` with stock `2`, another with stock `0`, and, for quantity-limit testing, one with stock at least `100`. For pagination, use at least 51 disposable products; do not create them in a shared environment without permission.
- At least one desktop browser and one narrow mobile viewport (including 320 CSS pixels); use supported browsers/devices agreed by the project owner. Test keyboard and screen-reader access where practical.
- For API-only cases, use the test user's properly issued token in a secured client or existing test harness. Never record the token. Do not fabricate an authentication token for a live or shared deployment.

### Automated baseline

From the repository root, with dependencies already restored and the appropriate SDK/Node versions installed:

```powershell
dotnet test .\QBWallet.sln --no-restore
Set-Location .\frontend
npm test
npm run build
```

Record pass/fail/skip counts and exit codes. The backend defaults to in-memory/mocked services for many cases. Optional SQL, Vault, and Bitcoin Core tests are enabled by the `QBWALLET_TEST_*` variables described in the README and require dedicated isolated services; set those variables only in the approved test process. When changing the Vault endpoint policy, test both a valid HTTPS setup and any explicitly enabled Development-only loopback HTTP setup in an isolated environment.

## 4. Authentication, navigation, and sessions

| ID | Priority | Steps | Expected result |
|---|---|---|---|
| AUTH-01 | P0 | Open `/wallet`, `/marketplace`, and `/lottery` in a fresh signed-out browser. | Each redirects to sign-in; protected content is not usable. |
| AUTH-02 | P0 | Select each supported provider on the login screen and cancel or complete its consent flow using a disposable identity. | The provider is invoked; cancellation/failure does not grant wallet access. Successful sign-in reaches MFA. |
| AUTH-03 | P1 | Complete provider sign-in with a never-used test identity, then complete MFA. Sign out and repeat with the same identity. | An account is created on first successful provider callback; later sign-in uses the linked account, not a second account. |
| AUTH-04 | P1 | If supported by the test providers, sign in with a different provider identity returning an email already associated with the first account. | Callback reports a conflict and advises using the linked provider; it does not silently link the new identity. |
| AUTH-05 | P0 | For a new test account, enroll the displayed authenticator secret privately and enter its current six-digit code. | MFA completes and Wallet opens. Secret/URI is not requested in a support flow. |
| AUTH-06 | P1 | Sign in again with an already enrolled identity. | The app asks for the existing authenticator code rather than offering a new enrollment secret. |
| AUTH-07 | P0 | Enter an invalid test code; then attempt a fresh sign-in and a valid code. | Invalid code is rejected (API 401); the frontend clears its token and may return to sign-in. A later valid flow works. |
| AUTH-08 | P1 | In an isolated account, exceed five requests in one fixed minute to the MFA verification/wallet-create/recover policy; repeat after the next window. | Excess request receives 429; after the window a valid request can proceed. Count a successful MFA verification in the same policy. |
| AUTH-09 | P0 | In a test API client, request `/api/wallet`, `/api/bitcoin/node`, and `/api/marketplace/products` with no token, then with a valid MFA-pending token. | No token receives 401; an authenticated pending token receives 403 for MFA-protected endpoints. |
| AUTH-10 | P1 | Sign in, navigate between Wallet, Marketplace, and Lottery, then select **Sign out**. | Navigation and current-page indicator work; sign-out clears this browser's session and returns to login. No server-side token-revocation feature is claimed. |
| AUTH-11 | P1 | With a completed session, refresh the page or open a fresh tab. | In-memory session is lost and sign-in is required again; a page-local cart is not restored; lottery tickets and credits are. |
| AUTH-12 | P1 | Let an MFA-pending token and a completed-MFA token expire in an isolated test session. | Subsequent protected API requests are rejected and the user must sign in again. Nominal lifetimes are 5 and 15 minutes respectively, with validation clock skew. |
| AUTH-13 | P2 | After an OAuth callback, inspect the displayed URL without recording the fragment. | The pending-token fragment is removed from the visible URL. Do not capture the token in evidence. |

## 5. Wallet and regtest node

| ID | Priority | Steps | Expected result |
|---|---|---|---|
| WAL-01 | P1 | With the isolated regtest node available, open Wallet. | Node status shows `regtest`, block/header counts, and best-block hash; create/recover controls are enabled. |
| WAL-02 | P0 | In an isolated configuration, disable the node or use a node reporting a different network. Reload Wallet. | API status is unavailable (503 for these node conditions); UI displays an unavailable message and disables create/recover. No mainnet wallet is created. |
| WAL-03 | P0 | Select **Create regtest**, confirm creation, and privately retain the generated test phrase for subsequent cases. | One 24-word English phrase is displayed once; a `bitcoin-regtest` wallet/address appears. No real-money network or transfer is involved. |
| WAL-04 | P1 | Attempt to close the creation dialog before confirming the phrase is saved; cancel the browser confirmation, then confirm. | Cancel keeps the dialog open; confirming closes it. The app does not show the phrase again. |
| WAL-05 | P0 | Recover the test phrase on Buyer B's separate disposable account. | Recovery succeeds and derives the same regtest public address. This is not a transfer and no transaction is created. |
| WAL-06 | P1 | Recover the same test phrase again on the same account. Try a malformed or invalid-checksum test phrase separately. | Duplicate returns 409 and is not added twice; invalid phrase returns 400 and no wallet is added. Do not include either phrase in evidence. |
| WAL-07 | P0 | Using A's test wallet identifier, request its transaction history as B. | The API returns 404; B does not receive A's history. Each account's wallet list is scoped to that account. |
| WAL-08 | P1 | Open **Receive** before and after creating a test wallet; open **Send**. | Receive shows either the create/recover instruction or regtest addresses and warning. Send explains the functionality is unavailable and cannot submit a transaction. |
| WAL-09 | P1 | View total balance and transaction history with no wallet and with a wallet. If authorized, use a harmless pre-existing test transaction record. | Balance is a dash; history shows the selected wallet's stored records only, newest first, or an empty state. It is not described as live/node-verified. |
| WAL-10 | P1 | Select a test wallet and a supported protection algorithm; confirm **Upgrade protection**. | Success updates algorithm/key version by one and leaves the public address unchanged. Canceling confirmation makes no change. |
| WAL-11 | P1 | In an isolated harness, request an unsupported algorithm and a non-owned wallet. Using dedicated SQL Server, attempt a stale concurrent update. | API rejects the unsupported algorithm (400), returns 404 for a non-owned wallet, and returns 409 for a detected concurrency conflict; no silent overwrite. |
| WAL-12 | P1 | In an isolated environment, make Vault or the database unavailable during a wallet operation, then restore it. | Failure is surfaced, not shown as success. Verify authorized non-secret state before retrying; successful operation resumes once dependencies are restored. |
| WAL-13 | P1 | Review normal wallet-list and transaction responses using disposable data. | Recovery phrases and encrypted wallet material are not returned by the normal listing/history responses. Do not record secret values. |

## 6. Marketplace, inventory, and cart

| ID | Priority | Steps | Expected result |
|---|---|---|---|
| MKT-01 | P1 | As Seller A without a store, create one with a nonblank name and optional description. Reopen Marketplace after signing in again. | Store persists. The account has one store; a second creation attempt through the API returns 409. |
| MKT-02 | P1 | With a fresh account for each successful store creation, test store name blank/whitespace, 100 and 101 characters, and description 2,000 and 2,001 characters using UI and, where needed, the API. | Valid boundaries succeed; invalid input is rejected or prevented by the UI. No duplicate/partial store is created. |
| MKT-03 | P1 | Add `12.50` stock `2`, `0.01` stock `0`, and `9999999.99` stock `1000000` test listings. | Listings persist with exact USD prices and whole-number stocks; zero-stock **Add to cart** is disabled. |
| MKT-04 | P1 | Try blank name, name over 120 characters, description over 4,000, zero/negative/over-maximum price, over two decimals, negative/fractional/over-maximum stock. | UI prevents or reports invalid input; direct API validation rejects out-of-range data. No invalid listing is stored. |
| MKT-05 | P1 | Edit a listing's name, price, description, and stock, save, then open a second edit and cancel. | Saved changes appear in the storefront/inventory; canceling does not save the second edit. |
| MKT-06 | P1 | With two independently authenticated sessions as A, load the same listing in both. Save a change in session one, then attempt the stale save/delete in session two. | Stale write returns 409 and UI reports conflict; refresh and review before retrying. The first update is not silently overwritten. |
| MKT-07 | P0 | As B, attempt to edit/delete A's listing or manage its attachment through the API. | Non-owner operations return 404; no data is changed or private file returned. B can browse A's listing after MFA. |
| MKT-08 | P1 | Browse a static catalog of 51 test listings and move next/previous; repeat for seller inventory. | At most 50 per page; navigation reaches the remaining item without duplicates for an unchanged dataset. Previous/next are disabled at boundaries. |
| MKT-09 | P2 | In the API, use catalog `skip=-1` and `skip=1000001`. | Both return 400; valid offsets are accepted. |
| MKT-10 | P1 | Add the stock-2, `$12.50` product three times; reduce, then remove it. | Quantity never exceeds 2; total at quantity 2 is `$25.00`, then `$12.50` at quantity 1; removal empties it. |
| MKT-11 | P1 | Add a product with stock above 99 repeatedly. | Quantity does not exceed 99; estimate is quantity times the loaded price. |
| MKT-12 | P1 | Add a product to a cart, change its stock or price in another authorized session, and return to the cart. | Cart is an estimate based on loaded product data, not a reservation or live stock guarantee. No stock is reduced. |
| MKT-13 | P0 | As B, add A's listings to the cart and select **Place test order (no payment)**. | One order per store appears in B's purchases and A's sales; stock drops; the cart empties. No payment, receipt, or delivery is created. |
| MKT-17 | P1 | Order, then check A's sales summary for a `$25.00` order at the default fee. | Gross `$25.00`, platform fee `$1.25`, net `$23.75`. |
| MKT-18 | P0 | Change the price or reduce stock in A's session, then have B order the stale cart. Also try ordering from one's own store. | Order is rejected with a message; no order or stock change. |
| MKT-19 | P0 | Submit the same API order request (same `requestId`) twice. | The original order is returned; stock drops only once. |
| MKT-20 | P0 | As B cancel a placed order; as A fulfil another; try to change a closed order, and as a third user change either. | Cancel returns stock and leaves sales totals; fulfil shows **Fulfilled**; closed orders return 409; other users get 404. B cannot fulfil. |
| AUTH-14 | P0 | In an isolated account, enter five invalid authenticator codes (respecting the rate limit), then a valid one. | The account is temporarily locked and returns 429; a valid code works after the lockout expires. |
| OPS-01 | P1 | Request `/health/live` and `/health/ready` with Vault and the database available, then with the database unavailable. | Both return 200; with the database down, live stays 200 and ready returns 503. |
| MKT-14 | P1 | Add a cart item, leave Marketplace and return, then repeat with a page refresh. | The cart is empty on return/refresh; a refresh may also require sign-in. Persistent listings remain. |
| MKT-15 | P1 | Confirm and cancel removal of separate disposable listings. | Cancel keeps the listing; confirm removes it and its private file. Other listings remain. |
| MKT-16 | P2 | At 320 CSS pixels and desktop size, browse a listing with a 120-character unbroken test name and a long store name; tab through controls. | Text wraps, controls remain usable, focus is visible, and the page has no unintended horizontal overflow. |

### Private listing files

| ID | Priority | Steps | Expected result |
|---|---|---|---|
| FILE-01 | P1 | As A, upload the 1-byte harmless file, download it, then replace it with a different harmless file. | Owner can download the corresponding bytes; only the latest file is retained for that listing. |
| FILE-02 | P1 | Upload files of 0, 2,000,000, and 2,000,001 bytes. | Empty and oversized files are rejected; exactly 2,000,000 bytes is accepted, subject to service availability. Oversized HTTP requests may return 400 or 413. |
| FILE-03 | P0 | As B, view the catalog and try A's owner-only attachment endpoint. | Public catalog omits the private filename; B cannot download/replace/remove the attachment. No buyer delivery is available. |
| FILE-04 | P1 | In an isolated API test, try an invalid/too-long filename and use stale product revisions for upload/removal. | Invalid filename is rejected; stale revision returns 409 without silently replacing or deleting the current file. |
| FILE-05 | P1 | In a fresh rate-limit window, make five valid owner upload requests, updating the revision after each, then a sixth. | Sixth request returns 429; upload can resume after the next window. |
| FILE-06 | P1 | Remove the private file and confirm; try download afterward. | Removal succeeds for the owner and download returns 404. Removing the product also removes its file. |

## 7. Manual conversion estimate

| ID | Priority | Steps | Expected result |
|---|---|---|---|
| EST-01 | P1 | Enter `1` BTC and `50000` USD/BTC. | Estimate is `$50,000.00 USD`. It is labeled manual, not a quote or trade. |
| EST-02 | P1 | Enter `0.00000001` BTC and `500000` USD/BTC. | Estimate is `$0.01 USD`, rounded to the nearest cent. |
| EST-03 | P1 | Enter `21000000` BTC at a positive valid rate, then `21000001`; try more than eight BTC decimals, a zero/negative rate, more than two rate decimals, and a rate over `999999999.99`. | The boundary amount is accepted; invalid inputs show a validation message once both fields are filled and do not display a valid estimate. |
| EST-04 | P1 | Change either input, clear one, and navigate away/back. | Display updates or disappears as appropriate; no wallet balance, order, exchange, or server transaction is created. |

## 8. Pooled lottery (practice credits)

Use two or more test users and default settings unless stated.

| ID | Priority | Steps | Expected result |
|---|---|---|---|
| LOT-01 | P0 | Open Lottery without ticking the disclaimer. | Disclaimer and current commission are shown; 1,000 credits; **Buy** and **Create lottery** are disabled. API calls without the current `disclaimerVersion` return 400. |
| LOT-02 | P1 | A creates a pool: price 100, 4 tickets, limit 2, prizes 75/25. | It appears for all users with pool 400, a seed hash and no seed. |
| LOT-03 | P0 | A buys 2 tickets, then B buys 2. | It draws once. Winners get 300 and 100, less 5% (15 and 5). Balances total 1,980. Seed is revealed. |
| LOT-04 | P0 | Select **Verify draw** on a drawn pool. | Reports that seed and winning tickets match. |
| LOT-05 | P0 | With one ticket left, two users buy it at the same moment. | One succeeds; the other gets 409. One draw and one set of prizes. |
| LOT-06 | P0 | Send the same purchase request (same `requestId`) twice. | Charged once. |
| LOT-07 | P1 | Exceed the per-player limit, remaining tickets, or credit balance. | 409 with a message; no charge. |
| LOT-08 | P1 | Try custom prizes not totalling 100, more prizes than tickets, over 10 places, a pool over `MaxPool`, and a sixth open lottery. | Rejected; nothing is created. |
| LOT-09 | P0 | Creator cancels an open pool; a ticket holder tries before expiry; try to cancel a drawn pool. | Creator cancel refunds every ticket. The other two return 409. |
| LOT-10 | P1 | In a test database, set `ExpiryDays = 1` and age a pool; a ticket holder cancels. | Refunds every ticket. |
| LOT-11 | P0 | Set `LotteryWinnings` to 1000 basis points after creating one pool, then create another. Draw both. | First takes the old rate; second takes 10%. The page showed each rate before purchase. |
| LOT-12 | P1 | Set `MarketplaceSale` to 750 basis points with `FlatFee` 30; place a `$25.00` order. | Fee `$2.18`, net `$22.82`; sales area shows `7.5% + $0.30`. Earlier orders are unchanged. |
| LOT-13 | P0 | Inspect lottery API responses as another user. | No other user's ID is exposed, and no seed for an open pool. |

### Admin console

Grant one test account the role with `grant-admin.bat <email>`; keep a second, ordinary account.

| ID | Priority | Steps | Expected result |
|---|---|---|---|
| ADM-01 | P0 | As an ordinary user, open `/admin` and call `/api/admin/overview`. | No Admin link; redirected to Wallet; API returns 403. |
| ADM-02 | P0 | Grant the role, then remove it from a second admin while that browser is open. | Access appears after sign-in; API access stops on the next request after removal. |
| ADM-03 | P1 | Try to suspend, demote, reset MFA or adjust credits on your own account. | 409 for each. |
| ADM-04 | P1 | Submit a change with no reason, then with one; cancel another dialog. | Nothing changes without a reason or on cancel; the saved change appears in Audit log. |
| ADM-05 | P0 | Suspend a signed-in user, then restore. | Next request returns 403 and sign-in is refused; restore returns access. |
| ADM-06 | P0 | Reset a user's authenticator. | The user enrols a new secret at next sign-in; no secret is shown to the admin. |
| ADM-07 | P1 | Correct a profile; try another account's email. | Saved and logged; duplicate is rejected. |
| ADM-08 | P1 | Add and remove credits; try to go below zero. | Balance changes; negative result is rejected. |
| ADM-09 | P1 | Change name, theme, accent and announcement; reload as another user. Try each theme on every page. | Changes apply; text stays readable. |
| ADM-10 | P1 | Turn marketplace, lottery and registrations off in turn. | New activity or new accounts are refused; existing history and cancellations work. |
| ADM-11 | P1 | Save settings from two admin windows. | The second, stale save is rejected. |
| ADM-12 | P1 | Change commission and lottery limits. | Applies to new orders and pools only. |
| ADM-13 | P0 | Cancel an order as admin; try to reopen it. Cancel an open pool. | Stock returns once and reopening is refused; every ticket is refunded. |
| ADM-14 | P1 | Correct and remove a product; correct its store. | Saved and logged; past orders remain. |

### Logging, alerts and Vault availability

Use an isolated environment with a test mail server and at least one administrator. See [Logging](LOGGING.md).

| ID | Priority | Steps | Expected result |
|---|---|---|---|
| LOG-01 | P1 | In **Admin > Logs**, save a mail server, password and recipient, then **Send test email**. Reload the tab. | The email arrives; the password is not shown; the audit log records the change without it. |
| LOG-02 | P1 | Change the mail server without retyping the password; save with a public server and security `None`; save from two windows. | All three are rejected (the last as a conflict). |
| LOG-03 | P1 | Perform a change, then search Logs for its path. Try each level filter and Newer/Older. | The request appears with its status; filters and paging work. |
| LOG-04 | P0 | Make the database unavailable, use the app, then restore it (allow up to a minute). | One offline email and one recovery email; files appear in `App_Data\logspool` and are gone after recovery; each entry is in Logs once. |
| LOG-05 | P0 | Restart the API while the database is down, then restore the database. | The saved files are still copied and removed. |
| LOG-06 | P0 | Stop or seal Vault with the app open, then restore it. | Within about 20 seconds requests return 503 and the offline page shows; `/health/live` stays 200, `/health/ready` is 503; the page reconnects by itself. |
| LOG-07 | P0 | Start the API with Vault stopped or not configured. | The API runs but stays offline until Vault is reachable (or is configured and restarted). |
| LOG-08 | P0 | Fail a sign-in and a request carrying a test token or password in an error path; inspect Logs and the backlog files. | No password, token or secret appears. |
| LOG-09 | P1 | As an ordinary user, call `/api/admin/logs` and `/api/admin/logs/settings`. | 403. |

## 9. Cross-cutting, accessibility, and resilience

| ID | Priority | Steps | Expected result |
|---|---|---|---|
| GEN-01 | P1 | Navigate every page with keyboard only, including forms, links, disabled controls, and dialog close/confirmation. | Controls are reachable in a logical order, labels identify fields, focus is visible, and disabled actions cannot be activated. Record any accessibility defect rather than assuming compliance. |
| GEN-02 | P2 | Check desktop, narrow mobile, zoom, long text, and a supported screen reader. | Content remains readable, labels and errors are announced where implemented, and no content is clipped or unintentionally horizontally scrolls. |
| GEN-03 | P1 | In an isolated environment, interrupt API/network during listing load, save, and node status; restore it. | Loading ends with a visible error; no success is claimed on failure. Before retrying a write, check whether it completed. |
| GEN-04 | P1 | Exercise two users in separate browser contexts and verify their wallet lists, stores, and owner-only attachment actions. | Data and modifications are scoped to the authenticated owner; catalog visibility remains available to other MFA users as designed. |
| GEN-05 | P1 | Inspect HTTP response headers for an authorized test request without recording credentials. | Responses include `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, and `Cache-Control: no-store`; non-Development HTTPS responses also enable HSTS. |
| GEN-06 | P1 | With approved isolated configuration, test incorrect frontend origin, callback configuration, missing service settings, and unavailable services. | Failure is visible or startup fails explicitly; no unrelated real service is contacted. Restore configuration afterward. |
| GEN-07 | P2 | Open an unknown frontend route while signed out, MFA-pending, and MFA-complete. | Redirects respectively to login, MFA, or Wallet. |
| GEN-08 | P1 | After a user signs out, re-enter and check persistent test stores/listings and lotteries versus the page-local cart. | Stored data persists; page-local state resets. Sign-out alone is not represented as server-side token revocation. |

## 10. Requirements currently blocked, not failed-preview functionality

Mark each item **Blocked / not implemented** for a real-product acceptance run, with the product owner and prerequisite tracked:

| Requirement | Why it is blocked |
|---|---|
| Real wallet balance, deposits, funding, sends, or crypto payments | Regtest-only wallet; no balance indexer, in-app deposit, transaction construction, signing, or broadcast. |
| Real payment, refund, receipt, shipping, or delivery | Orders are test records that reduce stock and record a fee; no payment or buyer-delivery system. |
| Live crypto quotes, crypto-to-crypto conversion, or exchange settlement | Only a manually entered BTC/USD estimate exists. |
| Sweepstakes, real-money gambling, or crypto prizes | Pooled lottery uses valueless practice credits only. Licensing, funding, settlement and independent draw review are absent. |
| Account linking, recovery codes, account deletion, moderation queue, or support impersonation | No corresponding UI, API workflow, or approved administrative process exists. |
| Production acceptance, security certification, or legal authorization | Requires separately designed controls, operational validation, independent review, and applicable approvals. Passing this guide is insufficient. |

## 11. Result and defect template

```text
Run/build:
Environment and enabled integrations:
Tester, date/time, browser/device:
Case ID and priority:
Status: Pass / Fail / Blocked / Not applicable
Prerequisites and sanitized test-data identifier:
Steps actually performed:
Expected:
Actual and sanitized status/error:
Evidence location (redacted; no secrets):
Dependency/owner if blocked:
Defect or follow-up reference:
```

Summarize totals by status, identify all skipped integrations and blocked real-product requirements, and list open defects with owners before handoff. Do not mark the entire product production-ready solely because preview tests pass.
