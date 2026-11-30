# Operational requirements · 42 · Host the recipe book frontend in a Docker container on the server

## How the repository deploys today

A merge to `develop` runs `testing.yml`: tests, publish of `api` and `migrate` images to
GHCR, then a restricted SSH call that runs `happymeal-deploy`. That script and
`compose.testing.yml` are root-owned copies installed by hand with `install.sh`; Actions
cannot change them. The check that decides success is `http://127.0.0.1:8091/health`.
See `Happymeal-BE/deploy/README.md`.

## Requirements

| # | Requirement | Applies to | Who | When | How to check |
| --- | --- | --- | --- | --- | --- |
| 1 | New setting `WEB_HOST` (public host name) in `/etc/happymeal/runtime.env`; `GOOGLE_CLIENT_ID` is reused | Server | Administrator | Before merge | `compose config` on the server succeeds |
| 2 | Reinstall `compose.testing.yml` and `happymeal-deploy` with `install.sh` (both, together) | Server | Administrator | Before merge | `diff` of installed files with the repository |
| 3 | `ghcr.io/juampiii/happymeal-web` package set to Public after its first publication | GHCR | Owner | After the first publish. The first deploy of that run fails at pull (before stopping anything); make it public and re-run the deploy job | `docker manifest inspect` without login |
| 4 | Nothing else listens on 80/443 on the server | Server | Administrator | Before merge | `ss -ltn` shows no listener |
| 5 | Forward TCP 80 and 443 to 192.168.1.142 | Router | Owner | Before merge | Port reachable from mobile data |
| 6 | Open 80/443 in the server firewall with the persistent pattern of the SSH drop-ins | Server | Administrator | Before merge | `iptables -L HPL_INPUT`, again after restarting Docker |
| 7 | Register `https://homepilab-juampi.duckdns.org` as authorized JavaScript origin; review test users | Google Cloud console | Owner | Before the phone test | Console accepts it |
| 8 | Volumes `happymeal-web-data` (certificates) and `happymeal-web-config` (Caddy config), created by Compose | Server | Compose | At first start | `docker volume ls` |
| 9 | API published only on `127.0.0.1:8091` | Server | Compose | At deploy | API unreachable from another device; `/health` works locally |

Items 4-7 are plan step 4 (owner-run). The repository change only documents them.

## Impact on the current deployment

| Behavior that changes | Effect on the existing deployment | Mitigation |
| --- | --- | --- |
| New script with old Compose (or the reverse) | Old script never starts `web`; new script fails on `compose pull web` before stopping anything | Reinstall both before merging; guide says it |
| `web` image still private | Deploy fails at pull, before the API is stopped | Make the package public after the first publish; rerun with the same commit |
| API port closed to the LAN | Anything using `<server>:8091` from another device stops working | Intended; use `https://<host>/api` |
| `compose config` needs `WEB_HOST` | Deploy fails early with a clear message if the setting is missing | Add it to `runtime.env` before reinstalling |

## Recovery

A web failure after the API is healthy exits with an error but creates no
`needs-recovery`; a rerun with the same commit retries it. API and migration failures keep
the existing rules. See `Happymeal-BE/deploy/README.md`.
