# ADR 0005 · Pull-based deployment to the homelab

- **Date:** 2026-12-11
- **Status:** Accepted. Running on `testing` since 2026-12-11.
- **Story:** [54](https://github.com/juampiii/HappyMeal/blob/develop/docs/stories/54/README.md)
- **Builds on:** [ADR 0001](/Technical-decisions/0001-database-backups) (the backups keep working unchanged). It replaces the SSH-based deployment described in the earlier stories (35, 42, 45, 38 and 48) and in the ADRs 0001 to 0003, which keep their original text.
- **Operating guide:** [Happymeal-BE/deploy/README.md](https://github.com/juampiii/HappyMeal/blob/develop/Happymeal-BE/deploy/README.md)

## Context

Every merge to `develop` deployed to the homelab by itself, but through a mechanism that had grown to about 5,000 lines: GitHub Actions opened an SSH connection through a public port into a restricted account, a Bash script orchestrated each service by hand, and the Compose file and the secrets were root-owned copies that the owner edited on the server before certain merges. A wrong order left the API down, each new package had to be made public by hand, and SSH was exposed to the internet. The application stays in the homelab (2 cores, 8 GB RAM); this decision changes how it is deployed, not where.

## Options

| Topic | Chosen | Discarded, and why |
| --- | --- | --- |
| Who starts a deployment | The server, with a systemd timer every 5 minutes | A self-hosted Actions runner in the homelab: the repository is public and the runner needs Docker, which is root-equivalent. Keeping SSH from Actions: keeps the public port and the key in GitHub |
| What marks a version to deploy | CI moves a `develop` tag on every image after all of a commit's images exist; the server deploys the commit behind `happymeal-api:develop` | Reading `develop` from git and walking back to the last commit with images: more logic on the server |
| Where the Compose file comes from | The repository, at the deployed commit | An OCI artifact in GHCR: one more piece with the same trust. A root-installed copy: keeps the manual step |
| The deployer itself | Root-installed; it rejects Compose files with host-path or Docker-socket mounts, `privileged`, host networking or PID, `cap_add`, `devices` and more | Taking it from the repository: a merge could disable its own checks |
| Secrets | Bitwarden Secrets Manager through a read-only machine account, downloaded at each deployment into a root-only file under `/run` that is deleted afterwards. The cloud is bitwarden.com by default or the EU one (`BWS_SERVER_URL`) | Bitwarden Password Manager (`bw`): unattended unlock needs the master password. Keeping `runtime.env`: keeps a manual step |
| Registry access | A classic token limited to `read:packages`, stored in Bitwarden, so new packages can stay private | Public packages: each new package is born private |
| Reporting | A GitHub deployment status on `testing` and a healthchecks.io check (period 5 minutes, grace 30 minutes) | Only one of them: nothing visible in GitHub, or no alert when the timer dies |
| Failures | Before stopping anything: retried at the next check. After stopping the API: the commit and secrets fingerprint are marked failed and not retried, a newer commit or a changed secret still deploys, the pre-migration copy is kept apart, and `happymeal-deploy retry` retries on purpose | Today's `needs-recovery`, which blocks every deployment until root intervenes |
| Rollback | None: every service must become healthy (`up --wait`); migrations are forward-only and a copy is restored by hand | Automatic rollback: not possible after a migration |
| Administration | Only from the home network | A VPN now: a new network piece in a story about simplifying |

## Decision

The homelab fetches and applies each version by itself. `happymeal-deploy`, installed by root, runs from a timer, reads the commit behind the `develop` tag, takes the Compose file from that commit and the secrets from Bitwarden, stops the API and the menu service, dumps both databases and runs `docker compose up -d --wait`. It deploys again when the fingerprint of the secrets changes, even with the same commit, so rotating a value in Bitwarden needs no merge. A failure is reported to GitHub and healthchecks.io. SSH is no longer exposed: the router forward, the firewall drop-ins, the deployment account, its `sudoers` and `sshd` drop-ins, and the key and host settings in GitHub are removed. This is chosen because it removes the inbound connection, the orchestration script per service and the hand-edited files on the server, and because a new service or secret then needs only a merge and, for a secret, an entry in Bitwarden.

## Status

Accepted on 2026-12-11. It does not supersede another ADR.

## Consequences

- A merge reaches `testing` within about 20 minutes (tests, publishing and the next timer run) without anyone logging into the server.
- Adding a service, a secret or a setting needs no change to a script. A change to the safety rules of the Compose file needs a new root installation of the script.
- The owner depends on Bitwarden and on two tokens that expire after one year (the registry token and the GitHub deployments token). Nothing warns before they expire; the guide explains how to renew them.
- A deployment that fails after the API is stopped leaves the API down until a fix is merged, a secret is changed or the owner runs `happymeal-deploy retry`. The first pull deployment showed it: a wrong `JWT_PRIVATE_KEY` stopped the API for about half an hour on `testing`, with the data safe in the copy taken before migrating.
- A future Compose file may be refused until the root-installed script allows it. A tool removed from the server later is reported only by the healthchecks.io silence alert.

## People involved

Taken by the owner of the project in conversation, on 2026-12-09 and 2026-12-10.

## Links

- [Plan and closing of story 54](https://github.com/juampiii/HappyMeal/blob/develop/docs/stories/54/README.md) and its [decisions](https://github.com/juampiii/HappyMeal/blob/develop/docs/stories/54/implementation/decisions.md)
- Pull requests [#85](https://github.com/juampiii/HappyMeal/pull/85), [#87](https://github.com/juampiii/HappyMeal/pull/87), [#88](https://github.com/juampiii/HappyMeal/pull/88), [#89](https://github.com/juampiii/HappyMeal/pull/89)
