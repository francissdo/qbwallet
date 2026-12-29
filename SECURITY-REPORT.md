# Security review

## Finding addressed

| # | Severity | File | Lines | Vulnerability | Confidence |
|---|----------|------|-------|---------------|------------|
| 1 | 🟡 MEDIUM | `src/QBWallet.Infrastructure/Cryptography/VaultTransitKeyProtector.cs`, `src/QBWallet.Infrastructure/Cryptography/VaultTransitCryptoProvider.cs` | 16-23, 18-24 | Vault connections previously accepted remote plaintext HTTP, potentially exposing the token and request contents. | 9/10 |

Both Vault clients now require HTTPS, reject credentials in URLs, and do not follow redirects. An explicit HTTP exception exists only for loopback IPs in the Development environment. Configured unsafe addresses are rejected at API startup. Never use the development exception for real secrets: other processes on the same host may be able to observe local traffic.

## Outstanding risks and limitations

- **Vault credentials and deployment:** The application accepts a configured Vault token but does not acquire or renew it through a workload identity. A specific identity provider and deployment environment are needed to implement and test automated issuance and renewal. Until then, provide a least-privilege, short-lived token through a secret manager and arrange rotation through the deployment. Real Vault TLS certificates, Vault policies, network access, and any past token exposure cannot be verified or corrected from this workspace.
- **Dependency advisories:** This review did not query external vulnerability databases or audit third-party packages against current advisories. A trusted advisory source and an approved process for disclosing the dependency inventory are needed; package safety is not established by this report.
- **Live integration:** The optional SQL Server, Vault, and Bitcoin Core integration tests were unavailable in this run. Local Vault protocol stubs were tested, but a real Vault deployment and its TLS configuration were not. Run the optional tests against isolated services before release.
- **Production readiness:** This project is a regtest wallet and marketplace preview, not a production financial service. Buyer delivery, checkout, payment, exchange execution, content moderation, and production storage controls are absent. Uploaded files are private and unscanned. These require product design, infrastructure, and operational controls before they can safely be exposed to buyers or used for real assets.

## Scope

This is a point-in-time application security review, not proof that the project is free of vulnerabilities. External penetration testing, production configuration, infrastructure, and third-party services were not assessed.
