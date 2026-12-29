# QBWallet: Executive Summary

Status as of December 2026: **test-only preview**. QBWallet does not handle real money, crypto, goods, or wagers.

## Summary

QBWallet is being built as one account for a digital wallet, a seller marketplace, and, subject to licensing, prize games. The goal is to let people hold crypto, open a store, and buy and sell in one place instead of moving between separate services.

Today the project is a working foundation: secure sign-in, encrypted test-wallet creation and recovery, store and inventory management, a shopping cart, and a lottery simulation. Money movement is deliberately not built yet. It depends on further engineering, independent security review, and legal authorization.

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
| Accounts | Google or Facebook sign-in with mandatory authenticator-app verification | Password login, refresh sessions, admin console |
| Wallet | Create and recover a regtest wallet with a 24-word phrase, stored encrypted | Balances, receiving, sending, real Bitcoin |
| Marketplace | One store per user, priced listings, inventory, browsing, session cart, one private file per listing | Checkout, payment, orders, delivery to buyers, moderation, file scanning |
| Conversion | BTC/USD calculator with a manually entered rate | Live rates, exchange execution, other currencies |
| Lottery | Browser-only simulation with valueless practice credits | Ticket sales, shared draws, prizes |

"Regtest" is Bitcoin's private test mode: its coins have no value and it is not connected to the public network.

## Technology

- **Backend:** .NET 11 API in four layers (domain, application, infrastructure, web), with SQL Server.
- **Frontend:** React and TypeScript.
- **Bitcoin:** the NBitcoin library, with an optional Bitcoin Core regtest node for status.
- **Security:** multi-factor authentication for wallet and marketplace access; envelope encryption with keys protected by HashiCorp Vault; versioned encryption that can be upgraded without changing wallet keys.
- **Testing:** 51 backend tests pass and 4 are skipped because they need live SQL Server, Vault, or Bitcoin services. 14 frontend tests pass.

See the [architecture diagrams](diagrams), [user manual](USER-MANUAL.md), [admin manual](ADMIN-MANUAL.md), and [QA plan](QA-PLAN.md).

## Company currency

The app does **not** have its own blockchain or coin. It uses Bitcoin's standard technology in test mode. A company currency remains an option to evaluate, with three broad routes: accept existing currencies only, issue a token on an established chain, or operate a separate Bitcoin-derived chain. The last carries the highest engineering, security, and regulatory burden.

## Proposed business model

None of these is implemented or priced.

1. Marketplace commission on completed sales.
2. Optional paid seller subscriptions.
3. Spread or fee on currency conversion, through a licensed partner.
4. Lottery or sweepstakes margin, only where licensed.

## Roadmap

Phases are ordered by dependency. Each starts only when the previous exit condition is met; dates will be set once funding and team are known.

| Phase | Work | Exit condition |
|---|---|---|
| 1. Testable wallet | Balances, receiving, sending on regtest; live integration tests | End-to-end tests pass against real services |
| 2. Testable commerce | Checkout, orders, delivery, moderation, admin tools | A complete test purchase works |
| 3. Readiness | Legal opinions, licensing plan, penetration test, production operations | Written approval to handle real value |
| 4. Limited pilot | Invited sellers and buyers, one jurisdiction | Pilot meets agreed usage and safety targets |
| 5. Expansion | Exchange partner, company currency, prize games where lawful | Separate approval for each |

## Key risks

- **Regulation:** custody, money transmission, exchange, token issuance, and gambling may each need licences. Some activities may not be permitted in some places.
- **Security:** holding customer keys makes the service a target. External penetration testing has not been done.
- **Dependencies:** third-party package advisories have not been audited, and live Vault deployment is untested. See the [security report](../SECURITY-REPORT.md).
- **Market:** established marketplaces and wallets are strong competitors, and demand has not been validated.
- **Platform:** the project currently targets .NET 11; confirm its support policy before production.

## Current position and next steps

The project has no users, revenue, or licences to report. The next steps are to interview prospective sellers, obtain an initial legal assessment, finish phase 1, and set a budget and team plan.
