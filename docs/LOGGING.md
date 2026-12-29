# Logging, alerts and Vault availability

## What happens when something fails

| Situation | Application | Logging | Alerts |
| --- | --- | --- | --- |
| Normal | Online | Entries are written to the `LogEntries` table about once a second. | None |
| Database unavailable | Stays up; anything needing data returns errors. | Entries are appended to files on the server, then copied to the database and deleted once it returns. | Email when it goes offline (after two failed checks) and when it returns |
| Vault unavailable or not configured | **Offline.** Every request except `/health/*` gets `503` with `"offline": true`, and the UI shows an offline page that reconnects by itself. | Only the outage itself matters; no guarantee is made for other entries. | Email, if the mail settings had already been read |

`/health/live` reports only that the process runs. `/health/ready` also requires Vault and the database, so point load balancers at it.

## What is logged

- Errors and warnings from the framework, and application events at the chosen level.
- Every request that changes something, with status and duration. Reads are logged when they fail or are slow, or when **Log read requests too** is on. Query strings are not recorded.
- Sign-ins, registrations, rejected authenticator codes and suspended accounts.

Passwords, secrets, bearer tokens, JWTs and Vault tokens matching common patterns are masked. This is a safety net: do not write secrets to the log.

Administrator *changes* are also kept in the separate audit log, which is not purged.

## Where to find it

**Admin > Logs** shows the status, the entries (filter by level; search by text, path, trace ID or user ID) and the settings. The screen needs the database. During a database outage read the files directly: `App_Data\logspool` under the API's folder (one JSON entry per line), or set `Logging__Spool__Directory` to another folder. Give only the API identity access to it, and keep it on persistent storage.

## Settings

Saved as one JSON document in Vault (KV version 2, `secret/qbwallet/logging`), because it holds the mail password. Each save creates a new version and is recorded in the audit log without the password. Servers re-read it every 10 seconds, so logging never calls Vault per entry.

| Setting | Default |
| --- | --- |
| Application / framework log level | Information / Warning |
| Log read requests; slow request threshold | Off; 3000 ms |
| Keep entries | 30 days |
| Local backlog limit (oldest files are dropped beyond it) | 200 MB |
| Database check | every 15 seconds |
| Email alerts; include administrators; other recipients | On; on; none |
| Mail server, port, security | none; 587; StartTls |

**No email is sent until you enter a mail server and From address.** Use **Send test email** afterwards. `None` security is accepted only for a mail server on the same machine.

Environment settings:

| Variable | Purpose | Default |
| --- | --- | --- |
| `Vault__KvMountPoint` | KV version 2 mount | `secret` |
| `Vault__ConfigPath` | Folder for the settings document | `qbwallet` |
| `Vault__CheckSeconds` | How often Vault is checked and settings refreshed | `10` |
| `Logging__Spool__Directory` | Backlog folder | `App_Data\logspool` |

The API's Vault policy needs, in addition to its Transit permissions:

```hcl
path "secret/data/qbwallet/logging" {
  capabilities = ["create", "read", "update"]
}
```

## Limits to know

- Entries still in memory (about one second's worth) are lost if the process crashes.
- Beyond 20,000 queued entries, or the backlog limit, entries are dropped; the Status panel counts them.
- Administrator addresses are remembered while the database works. If the API **starts** during a database outage, only the "other recipients" are emailed, so add at least one.
- With several API servers, each sends its own alerts and replays its own files.
- After the database returns, the app can take up to about a minute to reconnect because SQL Client backs off after repeated failures.
- An email that fails is tried three times, then recorded in the log.

## Local Vault and remote Vault

`start-debug.bat` runs a **development** Vault on your machine when `Vault__Address` is not set (`start-vault-dev.ps1`). It keeps its data in `%LOCALAPPDATA%\QBWallet\vault`, including the unseal key and root token in plain text. Never use it for real secrets. Deleting that folder makes existing test wallets unreadable.

For shared or production use, do **not** copy secrets between a local and a remote Vault with custom code: the two can disagree, secrets end up in more places, and Transit keys cannot be safely copied this way. Availability and load are better handled by Vault itself:

1. Run a three or five node cluster with integrated (Raft) storage behind one address, with auto-unseal. Standby nodes forward requests to the active node, so this gives availability rather than extra read capacity.
2. If you need read capacity or a second region, use Vault Enterprise performance or disaster-recovery replication.
3. Use Vault Agent next to the API to obtain and renew its token; the application does not renew tokens itself.

The current load is small: wallet operations use Transit, and each API server reads one settings document every 10 seconds. Measure before adding caches.
