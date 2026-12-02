# Operational requirements · 45 · Household authentication for multiple services

## How the repository deploys today

A push to `develop` runs `.github/workflows/testing.yml`: tests, image publication to GHCR and
deployment to the homelab through a restricted SSH command. The server runs a root-owned copy of
`compose.testing.yml` and reads `/etc/happymeal/runtime.env`; both change only by hand
(`install.sh`). The deployment backs up the database, migrates, starts the API, requires
`http://127.0.0.1:8091/health` and then starts the web container. See
[the deployment guide](../../../../Happymeal-BE/deploy/README.md).

## Requirements

| # | Requirement | Applies to | Who | When | How to check |
| --- | --- | --- | --- | --- | --- |
| 1 | Add `JWT_PRIVATE_KEY` (private key that signs session tokens) to `/etc/happymeal/runtime.env`. Keep `JWT_SIGNING_KEY`. Generating it needs `openssl` where it is generated | Homelab | Administrator (owner) | Before merging the final PR into `develop` | `grep -c '^JWT_PRIVATE_KEY=' /etc/happymeal/runtime.env` prints `1` |
| 2 | Reinstall `compose.testing.yml` with `install.sh`, from the story branch, with no other deployment in between | Homelab | Administrator (owner) | After item 1, before merging into `develop` | `install.sh` ends with `Installed.`; `grep -c JWT_PRIVATE_KEY /etc/happymeal/compose.testing.yml` is not `0` |
| 3 | Keep a session open in the web application before the release | Browser of a member | Owner | Before merging into `develop` | After the deployment the member keeps using the application without signing in |
| 4 | Database migration that adds the household and assigns members and recipes | Homelab database | CI deployment | During deployment | `state/migration.log` ends with `Done.`; the earlier recipes are listed |
| 5 | A pre-migration backup exists | Homelab | CI deployment | After merge | `ls /var/backups/happymeal` shows a dump of the deployed commit |
| 6 | Key documents answer inside the server and not outside | Homelab | Owner | After merge | `curl http://127.0.0.1:8091/.well-known/jwks.json` returns a key; the public address does not return it |
| 7 | Remove `JWT_SIGNING_KEY` from `runtime.env` | Homelab | Administrator (owner) | After the release is verified | The line is gone and the next deployment is healthy |
| 8 | Local `.env` files need `JWT_PRIVATE_KEY` | Developer machines | Developer | When updating | `docker compose config` succeeds |

## Impact on the current deployment

| Behavior that changes | Effect on the existing deployment | Mitigation |
| --- | --- | --- |
| The API does not start without the private key | Merging first leaves the deployment in `needs-recovery` | Items 1 and 2 before the merge |
| HS256 tokens stop being accepted | One `401` per open session; the frontend renews it with the refresh token | None needed; checked with item 3 |
| New household columns | The previous image cannot write against the migrated schema | Pre-migration backup; reviewed recovery |

## Recovery

A failed migration or API verification leaves
`/var/lib/happymeal-deploy/state/needs-recovery`, which blocks later deployments until an
administrator reviews the schema and removes it. Follow the recovery section of
[the deployment guide](../../../../Happymeal-BE/deploy/README.md).
