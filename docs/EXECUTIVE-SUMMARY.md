# QBWallet: Executive Summary

Status as of December 2026: **test-only preview**. QBWallet does not handle real money, crypto, goods, or wagers.

## Summary

QBWallet is being built as a marketplace for small sellers, with a digital wallet as a later payment option. The goal is to let people open a store, sell, and in time pay with crypto in one place instead of moving between separate services.

Today the project is a working foundation: secure sign-in, encrypted test-wallet creation and recovery, store and inventory management, a shopping cart with test-mode ordering and commission tracking, and pooled lotteries on valueless practice credits. It also has the tools to run it: an admin console, and application logging with outage alerts. Money movement is deliberately not built yet. It depends on further engineering, independent security review, and legal authorization.

## The problem we aim to solve

These are hypotheses to validate with customers, not research findings.

- Small sellers who want to accept crypto have to combine a store, a wallet, and a conversion service.
- Wallet setup and recovery are intimidating for non-specialists.
- Buyers and sellers move funds and data between several accounts.

## Who it is for

- **Sellers:** individuals and small businesses that want a simple store.
- **Buyers:** people who want to spend crypto on goods.
- **The company:** an internal platform that could later support a company-branded currency.

## What works today

| Area | Available in the preview | Not yet available |
|---|---|---|
| Accounts | Google or Facebook sign-in with mandatory authenticator-app verification | Password login, refresh sessions, account deletion |
| Administration | Admin console: user support (suspend, unlock, authenticator reset), corrections to orders, listings and lotteries, commissions, theme and feature switches, audit log | Finer-grained staff roles, moderation queue |
| Logging and availability | Application log in the database with a local fallback and automatic replay, email alerts, settings kept in Vault, offline mode when Vault is unavailable | Central monitoring, tested backups, high-availability deployment |
| Wallet | Create and recover a regtest wallet with a 24-word phrase, stored encrypted | Balances, receiving, sending, real Bitcoin |
| Marketplace | One store per user, priced listings, inventory, browsing, session cart, test orders with platform commission, seller sales report, one private file per listing | Payment, shipping, refunds, delivery to buyers, moderation, file scanning |
| Conversion | BTC/USD calculator with a manually entered rate | Live rates, exchange execution, other currencies |
| Lottery | Player-funded pools on valueless practice credits, configurable prize splits, verifiable draw, commission on winnings | Real money or crypto, licences, independent draw audit |

"Regtest" is Bitcoin's private test mode: its coins have no value and it is not connected to the public network.

## Technology

- **Backend:** .NET 11 API in four layers (domain, application, infrastructure, web), with SQL Server.
- **Frontend:** React and TypeScript.
- **Bitcoin:** the NBitcoin library, with an optional Bitcoin Core regtest node for status.
- **Security:** multi-factor authentication for wallet and marketplace access; envelope encryption with keys protected by HashiCorp Vault; versioned encryption that can be upgraded without changing wallet keys.
- **Operations:** structured application log, health checks, and email alerts for database and Vault outages. Vault is mandatory: without it the app goes offline rather than run without its keys.
- **Testing:** 71 backend tests pass and 5 are skipped unless live SQL Server, Vault, or Bitcoin services are configured. 21 frontend tests pass. Database and Vault outages were also rehearsed locally with a development Vault and a stand-in mail server.

See the [owner review](OWNER-REVIEW.md), [architecture diagrams](diagrams), [user manual](USER-MANUAL.md), [admin manual](ADMIN-MANUAL.md), [logging guide](LOGGING.md), and [QA plan](QA-PLAN.md).

## Company currency

The app does **not** have its own blockchain or coin. It uses Bitcoin's standard technology in test mode. A company currency remains an option to evaluate, with three broad routes: accept existing currencies only, issue a token on an established chain, or operate a separate Bitcoin-derived chain. The last carries the highest engineering, security, and regulatory burden.

## Proposed business model

Only the first has a test-mode implementation (a 5% fee is recorded, but nothing is collected). The first is the priority.

1. Marketplace commission on completed sales.
2. Optional paid seller subscriptions.
3. Spread or fee on currency conversion, through a licensed partner.

Lottery or sweepstakes is not part of the revenue plan: it would need licences and could put payment-provider access at risk.

## Roadmap

Phases are ordered by dependency. Each starts only when the previous exit condition is met; dates will be set once funding and team are known.

| Phase | Work | Exit condition |
|---|---|---|
| 1. Demand and readiness | Seller interviews, niche, company formation, legal opinion | Sellers commit to a pilot; scope approved in writing |
| 2. Sellable marketplace | Moderation, terms and privacy, hosting, payment provider sandbox | A sandbox purchase, payout and refund work |
| 3. Limited pilot | Live card payments through a licensed provider, invited sellers, one country | Pilot meets agreed usage and safety targets |
| 4. Wallet and crypto payment | Balances, receiving, sending on test networks; licensed crypto processor | Security test and legal approval |
| 5. Expansion | Exchange partner or company currency, only if demand and law support them | Separate approval for each |

## Key risks

- **Regulation:** custody, money transmission, exchange, token issuance, and gambling may each need licences. Some activities may not be permitted in some places.
- **Security:** holding customer keys makes the service a target. External penetration testing has not been done.
- **Availability:** the app depends on Vault and SQL Server. A Vault outage takes it offline, so production needs a highly available Vault.
- **Privacy:** logs and the audit trail hold user identifiers and activity; retention and access rules are still to be written.
- **Dependencies:** third-party package advisories have not been audited, and a production Vault deployment is untested. See the [security report](../SECURITY-REPORT.md), which predates the admin console and logging.
- **Market:** established marketplaces and wallets are strong competitors, and demand has not been validated.
- **Platform:** the project currently targets .NET 11; confirm its support policy before production.

## Current position and next steps

The project has no users, revenue, or licences to report. The next steps are to interview prospective sellers, choose a first niche, obtain an initial legal assessment, and set a budget and team plan.
