# Decisions · 42 · Host the recipe book frontend in a Docker container on the server

| # | Date | Decision | Why | Alternative discarded | How to undo | Taken by |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 2026-11-30 | Feature branch `feature/42-host-frontend-docker` from `origin/develop` (plan already merged there via PR #36); one PR to `develop` for steps 1-3 | Single repository holds frontend and deploy files; user confirmed scope | Two PRs | Split the branch | User |
| 2 | 2026-11-30 | Mode `sequential`, no API contract file | The only interface is the existing `/api` path forwarding; no new endpoint | Parallel | n/a | Orchestrator |
| 3 | 2026-11-30 | Run Docker verification locally (Docker Desktop started by the user) | User choice | CI only | n/a | User |
| 4 | 2026-11-30 | Steps 4 and 5 are owner-run; only documented in the deploy guide | Plan decision | Automate | n/a | User |
| 5 | 2026-11-30 | New deploy-guide text follows the language of the existing guide (Spanish) | Guide is Spanish; keeps it consistent | English | Translate | Orchestrator |
| 6 | 2026-11-30 | New runtime setting is named `WEB_HOST` | Matches existing upper-case `runtime.env` names | Other name | Rename in Compose, guide | Orchestrator |
| 7 | 2026-11-30 | S1 images pinned by tag: node:24.16.0-alpine, caddy:2.11.4-alpine; container runs as root; `/healthz` also answered publicly; health listener on 127.0.0.1:8081; empty WEB_HOST becomes :80 in entrypoint | Simplest; Caddy needs 80/443 and /data; reviewer found only minor notes | Digest pin, non-root | Edit Dockerfile/Caddyfile | Orchestrator |
| 8 | 2026-11-30 | S2 minor review notes accepted unfixed: second container check without its own readiness wait, weak `/health` assertion, `/recipes/abc` not compared byte-for-byte, smoke image not removed | Minor, no rule backs them; test passed locally | Fix now | Edit `docker/smoke-test.sh` | Orchestrator |
| 9 | 2026-11-30 | S4 adds a second volume `happymeal-web-config` (`/config`) next to `happymeal-web-data`; no explicit compose healthcheck (image HEALTHCHECK); web check in the guide uses `docker inspect happymeal-web-1` | Config survives container recreation; compose commands need HAPPYMEAL_TAG | Only /data | Edit compose and guide | Orchestrator |
| 10 | 2026-11-30 | `docker-compose.prod.yml` (local compose) left unchanged: no `web` service | Plan said "if it applies"; the server uses `compose.testing.yml` | Add a local web service | Add service | Orchestrator |
| 11 | 2026-11-30 | Playwright e2e, .NET suites and Debian installer test are left to the pull request CI | No application or backend code changed; user allowed local Docker only for image checks | Run locally | n/a | Orchestrator |

## Deviations from the plan

| Plan step | Planned | Done | Reason |
| --- | --- | --- | --- |
