# QBWallet: Owner Review

December 2026. An internal, candid review from three seats: investor, CEO and IT director. Targets below are proposals, not results. The project has no users or revenue.

## Verdict

The security foundation is solid for a preview, but the business is not yet proven. Lead with the **marketplace**: it is the only part with a near-term path to revenue. Treat the wallet as a later payment option, and do not build the company's plan around lottery, exchange or a new coin.

## As an investor, I would want to see

| What | Why | Today |
|---|---|---|
| Named team and roles | Early investment is mostly a bet on people | Blank in the pitch deck |
| One narrow first customer group | "Everyone who sells anything" cannot be marketed to | Not chosen |
| 15–20 seller interviews and at least 5 written letters of intent | Evidence of demand | None |
| A working purchase from listing to fulfilment | Proof the team can ship | Test mode, no payment (added in this review) |
| Unit economics | Shows whether the model can work | See below |
| A specific raise, use of funds and milestones | Needed to price the round | Illustrative budget only |
| Written legal opinion on the chosen scope | Unlicensed custody or gambling can end the company | Not obtained |
| Company formed, IP assigned, cap table | Required before anyone can invest | Drafts only |

### Unit economics to test

These are arithmetic on assumptions, not a forecast.

- The illustrative 12-month budget is $560,510.
- At a 5% commission, commission alone covers it only at about **$11.2 million** of sales a year.
- If the platform also pays card processing of roughly 3%, about 2% remains and the figure is about **$28 million**.

So: decide who pays processing fees, test whether sellers accept 5–10%, add subscription revenue, and spend far less than the full budget until demand is shown.

## As CEO, revenue features in priority order

| Order | Feature | Revenue | Depends on |
|---|---|---|---|
| 1 | Checkout with commission and seller sales report | Commission | **Built in test mode** |
| 2 | Card payments and seller payouts through a licensed provider (for example, Stripe Connect), so QBWallet never holds customer money | Turns commission into cash | Company, provider approval, terms of service |
| 3 | Product photos, search and categories | More completed sales | File storage and scanning |
| 4 | Shipping details, order emails, refunds and disputes | Trust, repeat buyers | Item 2 |
| 5 | Digital-product delivery after confirmed payment | High-margin catalogue | Item 2, malware scanning |
| 6 | Paid seller plans (more listings, analytics, branded store) | Recurring revenue | Active sellers |
| 7 | Reviews and featured listings | Trust; promotion fees | Order volume |
| 8 | Crypto payment through a licensed processor | Differentiation | Legal opinion |

**Before outside users:** test orders reduce real stock without payment, so anyone signed in could tie up a seller's inventory. That is acceptable only in testing; payment (item 2) closes it.

**Defer:** custody, exchange execution, our own coin, and paid lottery or sweepstakes. Each adds licensing, security and reputational risk before the core business earns anything. Prize games could also cause payment providers to refuse the whole business. The pooled lottery now built runs on valueless practice credits, with a configurable commission on winnings. Keep it that way: charging real money and taking a share of prizes would make QBWallet the lottery's operator, whatever the disclaimer says. Show it as a demonstration, or leave it out of investor material.

## As IT director, I would want to see

| Need | Today |
|---|---|
| Automated build and tests on every change | Added: `.github/workflows/ci.yml` (runs once pushed to GitHub) |
| Dependency update alerts | Added: `.github/dependabot.yml`; enable Dependabot alerts in repository settings |
| Reproducible UI installs | Added: `frontend/package-lock.json` |
| Health checks for monitoring | Added: `/health/live` and `/health/ready` |
| Protection against authenticator-code guessing | Fixed: repeated bad codes now lock the account temporarily |
| Admin console with roles and audit log | Added: one full-access admin role; finer-grained staff roles still missing |
| Account recovery when the authenticator is lost | Administrator reset only; no self-service recovery codes |
| Application logging and outage alerts | Added: database log with local fallback, **Admin > Logs**, email on database or Vault outage. See [Logging](LOGGING.md) |
| Central monitoring across servers, backups with a tested restore | Missing |
| Highly available Vault and database | Missing; a Vault outage takes the whole app offline |
| Hosted test environment and controlled releases | Missing |
| Terms of service, privacy policy, data retention and deletion | Missing from the legal drafts |
| Moderation, prohibited-item rules and file scanning | Missing |
| Independent penetration test | Not done |

## Next 90 days

| Weeks | Work | Done when |
|---|---|---|
| 1–3 | Pick a niche; interview sellers; engage a lawyer; form the company | 15+ interviews, written scope opinion |
| 3–6 | Host a test environment; terms and privacy drafts | Pilot sellers can list without developer help |
| 6–10 | Payment provider integration in its sandbox; order emails; refunds | Sandbox purchase and payout pass end to end |
| 10–13 | Invite 5–10 sellers; fix what they report; security test | Go or no-go decision for live payments |

Stop and rethink if fewer than 5 sellers commit to trying it.

## Decisions only the founder can make

1. Which niche and country first?
2. Who is on the team, and how is equity split and vested?
3. Commission rate, and who pays processing fees?
4. How much to raise, on what terms, after legal advice?
5. Whether to drop prize games from the company plan (recommended).
