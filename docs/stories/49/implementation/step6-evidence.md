# Step 6 evidence · 49 · Scheduled database backups

Restoration on the owner's PC on 2026-12-03, from Drive, following the guide with method B
(download from the Drive web, decrypt with password and salt only). The owner downloaded,
configured `rclone`, decrypted, restored and ran the migration; the orchestrator started the
API, ran the checks and cleaned up.

| Check | Result | Seen by |
| --- | --- | --- |
| Backup used | `20261203T135735988292834.dump`, 23040 bytes (13:57 UTC) | Orchestrator, in the owner's terminal |
| `pg_restore` into a new `postgres:18-alpine` | Exit code 0 | Orchestrator, in the owner's terminal |
| Migration image of `develop` (`2a38133`) | "No migrations were applied. The database is already up to date." | Orchestrator, in the owner's terminal |
| API image of `develop` (`2a38133`), `GET /health` | `200 Healthy` | Orchestrator |
| `GET /api/recipes` without token | `401` | Orchestrator |
| Rows | 7 recipes (7 visible, latest created 2026-12-01), 2 members, 8 outbox messages | Orchestrator |
| Cleanup | Containers, network, decrypted files, temporary `rclone.conf` and the downloaded zip removed | Orchestrator |

Sign-in was not tried. The real server and database were not touched. The owner has not yet
confirmed that the recipes are the expected ones.

## Seen while restoring

- The migration image prints "Cannot load library libgssapi_krb5.so.2"; it ends correctly.
- The variables of the guide only exist in one PowerShell window: running the API step in a
  new window failed with an empty image tag.
- The decryption command at the end of guide step B was easy to skip.
