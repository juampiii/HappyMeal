# 54 · Simplify the homelab deployment pipeline

**Issue:** [#54](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/54) · the story, its acceptance criteria and its confirmed decisions are in the work item
**Plan date:** 2026-12-10
**Plan status:** Agreed (2026-12-10, in conversation with the owner)
**Story status:** Partial (delivered and running on `testing` since 2026-12-11; two checks wait for the next merges)
**Last review:** 2026-12-11
**Origin:** Plan made before the work

## 1. Objective

Every merge to `develop` already reaches the homelab by itself, but the way it gets there has
grown to about 5,000 lines under `Happymeal-BE/deploy`. GitHub Actions opens an SSH connection
into the server through a public port, a Bash script orchestrates each service by hand, the
Compose file and the secrets are copies that the owner updates on the server before certain
merges, and a wrong order leaves the API down. We want the server to fetch and apply each new
version by itself, with the Compose file and the secrets travelling with the version, so that a
new service or secret needs no manual step on the server and SSH is no longer exposed to the
internet.

After this story the owner merges and, a few minutes later, sees in GitHub which commit is
deployed to `testing`; healthchecks.io emails them when a deployment fails or the server stops
checking. Logging into the server, only possible from the home network, is left for the rare
manual tasks: retrying a failed commit, restoring a copy, rotating the PostgreSQL password. The
application keeps running in the homelab: no cloud, Kubernetes or Terraform, no VPN, and no change
to the scheduled backups of story #49, to Duck DNS or to the HTTPS setup of the web container.

## 2. Context

- `.github/workflows/testing.yml` runs `test`, then `publish` (`publish-images.sh` pushes six
  images tagged `sha-<commit>` to GHCR, with the label `org.opencontainers.image.revision`), then
  `deploy`, which connects over SSH as `happymeal-deploy` and runs `deploy <sha> <run>`. Commits
  that only change documentation (`paths-ignore`) build and deploy nothing.
- On the server, `happymeal-ssh-dispatch`, a `sudoers` entry and an `sshd` drop-in limit that
  account to `/usr/local/sbin/happymeal-deploy`. Reaching it needs a router forward of an external
  port to 22, the firewall drop-ins `20-public-ssh.conf` and `41-public-ssh.conf`, and the secrets
  `HOMELAB_SSH_KEY`, `HOMELAB_KNOWN_HOSTS` plus the variables `HOMELAB_HOST`, `HOMELAB_SSH_PORT`
  and `HOMELAB_DEPLOY_ENABLED` in GitHub.
- `happymeal-deploy` takes a lock, rejects stale run numbers, pulls, stops the API, dumps the
  `happymeal` database into `/var/backups/happymeal` (keeping three), migrates, starts the API and
  then each "optional" service (web, recognizer, RabbitMQ, menu planning, including the creation
  of its database) with its own health wait. A failure after migrating leaves `needs-recovery`,
  which blocks every later deployment until root removes it.
- `/etc/happymeal/compose.testing.yml` and `/etc/happymeal/runtime.env` are root-owned copies:
  `install.sh` replaces the first, the owner edits the second by hand.
- The Compose file only uses named volumes; it mounts no host path. The project name is
  `happymeal`, so its volumes are `happymeal_happymeal-postgres-data` and so on.
- `Happymeal-BE/docker-compose.prod.yml` is referenced by nothing and lacks `web`, `recognizer`
  and `rabbitmq`. `Happymeal-BE/docker-compose.yml` is the local development file.
- The scheduled backups of story #49 take the same lock,
  `/var/lib/happymeal-deploy/state/lock`, and write under `/var/backups/happymeal/scheduled/`.
  They do not read `runtime.env`.
- `.workflow/project.json` tells `verify-release` to follow the `deploy` job of `testing.yml`.
- Bitwarden Secrets Manager has a free plan for organizations with 3 projects, 3 machine accounts
  and unlimited secrets
  ([plans](https://bitwarden.com/help/secrets-manager-plans)); this story needs one of each.

### Impact on what is already deployed

- **Merging the story changes how deployments arrive.** The final pull request removes the SSH
  `deploy` job. The new deployer is installed and tested on the server before that merge (step
  6), so the merge itself is the first deployment of the new kind (step 7) and there is no window
  without automatic deployments.
- **The first deployment recreates every container** under the same project name and volume
  names, so the data, certificates and RabbitMQ state are kept. The API is briefly down, as in
  every deployment today.
- **`runtime.env` stops being read** once the deployer uses Bitwarden. It is deleted only after
  a successful deployment (step 8), so it remains a fallback until then.
- **Scheduled backups keep working.** The lock path does not change and the deployer does not
  touch `/var/backups/happymeal/scheduled/`.
- **`verify-release` must follow the GitHub deployment status instead of the job** (step 4).

## 3. Starting decisions

| Decision | Reason | Alternative considered |
| --- | --- | --- |
| The server checks for new versions with a systemd timer every 5 minutes | No inbound port and no server credential in GitHub; the SSH machinery disappears | A self-hosted Actions runner in the homelab: keeps the result in Actions, but the repository is public and the runner needs Docker, which is root-equivalent |
| CI moves a `develop` tag on every image after all images of a commit are published; the server deploys the commit behind `happymeal-api:develop` (read from `org.opencontainers.image.revision`) | Images exist only after `test` passes, the tag only moves when the set is complete, and the latest merge wins. Documentation-only commits move nothing | Reading `develop` from git and walking back to the last commit with images: more logic on the server |
| The Compose file comes from the repository at the deployed commit | A new service or setting needs no reinstall | Publishing it to GHCR as an OCI artifact: same trust, one more piece. Keeping a root-installed copy: keeps the manual step the story removes |
| The deployment script itself stays root-installed, not taken from the repository | It enforces the rules on the Compose file; taken from a merge, those rules could be removed by the same merge. It changes rarely | Taking it from the repository: a merge could disable its own checks |
| The deployer rejects a Compose file with host-path or Docker-socket mounts, `privileged`, `network_mode: host`, `pid: host`, `cap_add` or `devices` | The current file needs none of them; anything merged still runs only inside containers | An allow list of host paths: more to maintain for nothing that is used today |
| Secrets come from Bitwarden Secrets Manager through a read-only machine account; its token is the only secret stored on the server | Adding a secret means adding it to Bitwarden and merging | Bitwarden Password Manager (`bw`): unattended unlock needs the master password. Keeping `runtime.env`: keeps a manual step |
| Each deployment writes the secrets to a root-only file under `/run` and deletes it at the end | Nothing persistent on disk besides the token | Passing them through `bws run`: also valid, but the agreed approach keeps one explicit, testable file |
| The server pulls from GHCR authenticated, with a classic token of the owner limited to `read:packages`, valid one year and stored in Bitwarden; the login lives in a temporary Docker configuration under `/run`, deleted after each run | A new image works even while its package is still private, so publishing a service needs no visit to the package settings. Fine-grained tokens do not cover GHCR | Keeping every package public: each new package is born private and must be changed by hand, as happened with `happymeal-web` |
| The deployer keeps a fingerprint (SHA-256) of the downloaded secrets and deploys again when it changes, even if the commit is the same. A failure is marked for the pair commit and fingerprint, so changing a secret again retries | Rotating a value in Bitwarden reaches the containers within minutes without a merge | Deploying only when the commit changes: a rotated secret would wait for the next merge |
| Results go to a GitHub deployment status on `testing` and to a healthchecks.io check | GitHub shows what is deployed and `verify-release` can follow it; healthchecks.io also notices a server that stops checking | Only one of them: either nothing visible in GitHub, or no alert when the timer dies |
| The GitHub status uses a fine-grained token of the owner, limited to this repository with *Deployments* read and write, valid one year, stored in Bitwarden. Failing to report to GitHub does not fail the deployment; healthchecks.io reports it | Smallest permission that can publish the status | A GitHub App: more setup for one repository |
| One healthchecks.io check for deployments, period 5 minutes, grace 30 minutes; its URL lives in a local configuration file | It must work even when Bitwarden does not answer. The backup checks of #49 do not change | Keeping the URL in Bitwarden: a Bitwarden outage could not be reported |
| Failure policy: failures before anything is stopped are retried at the next check; failures after stopping the API mark the commit as failed, which is not retried automatically, while a newer commit is still deployed; the pre-migration copy of a failed deployment is moved out of the three-copy rotation; `happymeal-deploy retry` retries on purpose | Avoids a dump every 5 minutes rotating away the good copy, and fixing forward does not need anyone on the server | Today's `needs-recovery`, which blocks every deployment until root intervenes |
| Every service must become healthy (`docker compose up --wait`); there are no optional services; no automatic rollback | Compose does the ordering and health waits that the script does by hand today. Migrations are forward-only, as today | Keeping optional services: keeps the per-service orchestration |
| Before migrating, the deployer stops the API and the menu service and dumps both databases | Today only `happymeal` is copied, although the menu service also migrates its own database | Copying only `happymeal`: a broken menu migration would have no copy |
| Delete `docker-compose.prod.yml`; keep one deployment Compose file, `Happymeal-BE/deploy/compose.testing.yml`, and the local development file | The deleted file is unused and out of date; keeping the name avoids churn in documents | Renaming it: no benefit |
| Administration only from the home network | Least exposure; the new model rarely needs a login | Adding Tailscale or WireGuard now: a new network piece in a story about simplifying |
| A new ADR (0004) and the wiki `Operations` page are written at closure with `draft-docs` | The change replaces a deployment model, which is a durable decision | Only the guide in the repository |

### Pending doubts

| Doubt | How it will be resolved | Step that depends on it |
| --- | --- | --- |
| Does the Docker Compose version on the server accept one-shot services (migrations) with `up --wait` and `depends_on: service_completed_successfully`? | Check the version and try it in CI and on the server. If it does not, the deployer runs the one-shot services with `compose run` before `up --wait`; the steps, files and criteria stay the same | 1, 6 |

## 4. Overview of the steps

| Step | What we will do | Expected outcome |
| --- | --- | --- |
| 1 · Make the deployment Compose start with `up --wait` and delete `docker-compose.prod.yml` | Migrations and database creation as one-shot services, health checks on every service | `docker compose up --wait` brings the whole application up healthy from an empty project in CI |
| 2 · Move a `develop` tag in GHCR after publishing and drop the SSH deploy job | Tag step at the end of `publish`, `deploy` job removed | After a merge, every image has `develop` pointing to the merged commit; no job connects to the server |
| 3 · Write the pull deployer for the homelab server | Root-installed script, systemd timer, installer and tests in CI | In CI, the deployer deploys a new tag or changed secrets, ignores an unchanged state, pulls with the GHCR login, rejects unsafe Compose files and applies the failure policy |
| 4 · Report each deployment to GitHub and healthchecks.io | Deployment status on `testing`, healthchecks.io pings, `verify-release` configuration | A test deployment produces a success or failure status in GitHub and the matching ping |
| 5 · Remove the SSH pieces from the repository and rewrite the deployment guide | Delete dispatch, sudoers and SSH tests; short guide with installation, operations and recovery | The repository holds only the new deployer, and the guide explains it without the SSH history |
| 6 · Prepare Bitwarden, GitHub and healthchecks.io and install the deployer on the server | Owner creates the accounts, secrets and token; installation from the story branch | The deployer runs on the server every 5 minutes and reports "nothing to deploy" before the merge |
| 7 · Merge the story and verify the first pull deployment | Final pull request into `develop`, follow the deployment | The merged commit runs on the server, GitHub shows it as deployed and the application answers |
| 8 · Retire public SSH and the old deployment pieces from the server, router and GitHub | Owner removes the router forward, drop-ins, account, `runtime.env` and GitHub secrets | A scan of the public address shows no SSH, and a later merge still deploys |

```mermaid
flowchart TD
    P1["1. Make the deployment Compose start with up --wait"] --> P3["3. Write the pull deployer for the homelab server"]
    P2["2. Move a develop tag in GHCR and drop the SSH deploy job"] --> P6["6. Prepare Bitwarden, GitHub and healthchecks.io and install the deployer"]
    P3 --> P4["4. Report each deployment to GitHub and healthchecks.io"]
    P4 --> P5["5. Remove the SSH pieces and rewrite the deployment guide"]
    P5 --> P6
    P6 --> P7["7. Merge the story and verify the first pull deployment"]
    P7 --> P8["8. Retire public SSH and the old deployment pieces"]
```

## 5. Description of the steps

### Step 1 · Make the deployment Compose start with `up --wait` and delete `docker-compose.prod.yml`

**What we want to achieve**

Move the ordering and health waits that `happymeal-deploy` does by hand into Compose, so a new
service is a Compose change and nothing else.

**What we will do**

- In `Happymeal-BE/deploy/compose.testing.yml`, keep the project and volume names. Make
  `migrate`, `menuplanning-db` (database and user creation, as in the deleted file) and
  `menuplanning-migrate` one-shot services, and make `api` and `menuplanning` depend on them with
  `service_completed_successfully`.
- Give every long-running service a health check that `--wait` can use. The menu service image
  has no shell tools today, so it needs a way to report health (for example a small check binary
  or endpoint probe in the image); the choice is made inside this step.
- Keep every secret as `${NAME:?message}`, so a missing one fails `docker compose config`.
- Delete `Happymeal-BE/docker-compose.prod.yml` and its mention in the deployment guide.
- Add a CI check that starts the whole Compose file with locally built images and `up --wait`,
  and stops it.

**What you need to understand**

`docker compose up --wait` returns only when every service is running and healthy, or fails if
one does not get there. `depends_on` with `service_completed_successfully` makes Compose run a
one-shot container (such as a migration) to the end before starting the services that need it.

**How we will check it is done**

- In CI, `up --wait` from an empty project ends with every service healthy and both migrations
  completed.
- With a migration made to fail, `up --wait` fails and the API is not started.

**Result this step leaves**

The updated `compose.testing.yml`, the CI check, and no `docker-compose.prod.yml`.

### Step 2 · Move a `develop` tag in GHCR after publishing and drop the SSH deploy job

**What we want to achieve**

Give the server one stable name that always points to the latest complete, tested set of images.

**What we will do**

- At the end of the `publish` job, after every image of the commit exists, point the `develop`
  tag of each of the six images to `sha-<commit>` (`docker buildx imagetools create`), API last.
- Remove the `deploy` job, its `testing` environment use and the `workflow_dispatch` input that
  only served it.

**What you need to understand**

A tag in a registry is a movable name for an image digest. Moving it does not rebuild anything.
The server reads the API tag; it is moved last, so when the server sees it, the other five are
already in place.

**How we will check it is done**

- The workflow is valid and, in the run of the final merge (step 7), every image has `develop`
  on the merged commit.
- No job of the workflow uses SSH or the `HOMELAB_*` secrets.

**Result this step leaves**

The updated `.github/workflows/testing.yml`.

### Step 3 · Write the pull deployer for the homelab server

**What we want to achieve**

A script on the server that, every 5 minutes, deploys the commit behind the `develop` tag when it
is new, safely and without anyone logging in.

**What we will do**

- Rewrite `Happymeal-BE/deploy/happymeal-deploy`, installed by root, with these phases:
  1. Take the existing lock, download the secrets with `bws` into a root-only file under `/run`,
     log in to GHCR with the `read:packages` token in a temporary Docker configuration, and read
     the commit behind `happymeal-api:develop`. Compute the fingerprint of the secrets. If the
     commit and the fingerprint are the deployed ones, or that pair is marked as failed, stop
     there.
  2. Before stopping anything: fetch that commit of the public repository into a root-only
     checkout, check its Compose file against the rejected settings, run
     `docker compose config` and pull the images. Any failure here, or in phase 1, changes
     nothing and is retried at the next check.
  3. Stop the API and the menu service, dump `happymeal` and `menuplanning` and check the dumps,
     keeping the last three pre-migration copies as today.
  4. Run `docker compose up -d --wait --remove-orphans` with the commit's Compose file and record
     the commit and the fingerprint as deployed.
  5. On a failure in phases 3 or 4, mark the pair as failed and move its copy out of the
     rotation.
  6. Always delete the secrets file and the temporary Docker configuration.
- Keep only the fingerprint in the state directory, never the values.
- Add `happymeal-deploy retry` to clear the failed mark of the current pair and deploy at once,
  and `happymeal-deploy status` to show the deployed and failed commits.
- Add `happymeal-deploy.service` and `happymeal-deploy.timer`, every 5 minutes, and a much smaller
  `install.sh` that installs the script, the units, `/etc/happymeal/deploy.conf` (Bitwarden
  project id, healthchecks.io URL) and the token file, and checks that `bws`, `git` and Docker
  Compose are present.
- Rewrite `test-deploy.sh` with stubs for the registry, `git`, `bws` and Docker, and a real
  temporary PostgreSQL for the dumps, as today.

**What you need to understand**

A *machine account* in Bitwarden Secrets Manager is an identity for a program, with an access
token that only reads the projects it is given. `bws secret list <project> --output env` prints
the secrets as `NAME=value` lines, which Compose reads as an environment file.

**How we will check it is done**

The CI tests show that:

- an unchanged tag does nothing and a new tag is deployed;
- a Compose file with a host mount, the Docker socket, `privileged` or host networking is rejected
  before anything is stopped;
- a Bitwarden or registry failure stops nothing and the next check retries;
- a failed migration or unhealthy service marks the commit as failed, keeps its copy outside the
  rotation, is not retried by the next check, and a newer commit is still deployed;
- `retry` deploys a failed commit again;
- a changed secret with the same commit is deployed, and an unchanged one is not;
- after a failure, changing a secret again retries the same commit;
- images are pulled with the GHCR login, and a wrong token is a failure before stopping anything;
- neither the secrets file nor the Docker login remains after a run.

**Result this step leaves**

Script, units, installer and tests under `Happymeal-BE/deploy/`, run in CI.

### Step 4 · Report each deployment to GitHub and healthchecks.io

**What we want to achieve**

The owner sees what is deployed and hears about failures and silences without logging in.

**What we will do**

- When a deployment starts, create a GitHub deployment for the commit on the `testing`
  environment and set it to `in_progress`; at the end set `success` or `failure`, with a short
  reason and no secret or log content.
- Ping the healthchecks.io check on every run: success when there was nothing to do or the
  deployment worked, failure otherwise, and failure when GitHub could not be updated.
- Change `.workflow/project.json` so `verify-release` follows the deployment status of
  `testing` instead of the `deploy` job, and update the skill if its code needs it.

**What you need to understand**

A GitHub *deployment* is a record that a commit was sent to an environment, with a series of
statuses. It appears on the repository's Environments page and on the commit.

**How we will check it is done**

- In CI, a stubbed successful and failed deployment send the expected GitHub requests and pings.
- After step 7, the commit appears as deployed to `testing` in GitHub.

**Result this step leaves**

Reporting in `happymeal-deploy`, and the updated `.workflow/project.json`.

### Step 5 · Remove the SSH pieces from the repository and rewrite the deployment guide

**What we want to achieve**

Leave only what the new model needs, and a guide that can be read in minutes.

**What we will do**

- Delete `happymeal-ssh-dispatch`, `happymeal-deploy.sudoers`, `test-install.sh` and their CI
  steps, and the SSH checks of the installer tests.
- Rewrite `Happymeal-BE/deploy/README.md`: what runs where, installation, the Bitwarden secrets
  and their names, adding a service or a secret, rotating a secret (it is applied within minutes),
  renewing the two GitHub tokens before they expire, reading the status, retrying, restoring a
  pre-migration copy, and the recovery steps that remain manual (for example rotating
  `POSTGRES_PASSWORD`, which needs an `ALTER ROLE` before the new value is set in Bitwarden,
  because the automatic redeployment would otherwise start the API with a password the database
  does not know). Dated history of earlier stories stays in their story documents.
- Update the documents that describe the old flow (`messaging.md`, `backups.md`, the architecture
  skill reference, `docs/learning`) only where they would become wrong.

**How we will check it is done**

- No file in the repository refers to `happymeal-ssh-dispatch`, `HOMELAB_SSH_KEY` or
  `docker-compose.prod.yml`.
- The guide covers installation, adding a secret, status, retry and restoration.

**Result this step leaves**

A smaller `Happymeal-BE/deploy/` and a short deployment guide.

### Step 6 · Prepare Bitwarden, GitHub and healthchecks.io and install the deployer on the server

**What we want to achieve**

Have the new deployer running on the server before the merge, so the merge is its first
deployment.

**What we will do**

The owner, with exact instructions from the guide:

- In Bitwarden, creates (or reuses) the free organization with Secrets Manager, the project
  `happymeal-homelab` with every variable that `runtime.env` holds today, and a read-only machine
  account for it. No value is copied into the chat or the repository.
- In GitHub, creates the fine-grained token for deployments and the classic `read:packages`
  token for GHCR, and stores both in that project.
- In healthchecks.io, creates the deployment check (5 minutes, 30 minutes of grace).
- On the server, from the home network: installs `bws`, runs `install.sh` from the story branch,
  writes the machine account token, and enables the timer.

Before enabling the timer, the owner sets `HOMELAB_DEPLOY_ENABLED` to `false` so the old job
cannot run during the transition.

**How we will check it is done**

- `happymeal-deploy status` and the journal show the timer running, with nothing to deploy or the
  current commit, since the `develop` tag does not exist yet.
- The healthchecks.io check receives pings every 5 minutes.
- A dry check of the secrets (`docker compose config` with the Bitwarden file) passes on the
  server.

**If something fails**

The old containers keep running untouched: this step only installs and reads.

**Result this step leaves**

The deployer and timer installed, and the accounts and secrets created.

### Step 7 · Merge the story and verify the first pull deployment

**What we want to achieve**

Prove the whole flow with the merge itself.

**What we will do**

- The owner merges the final pull request into `develop`.
- Follow the run: tests, publication and the `develop` tag; then, within about 5 minutes, the
  deployment on the server, with `verify-release`.

**How we will check it is done**

- GitHub shows the merged commit as deployed to `testing` with `success`.
- `https://<domain>/` answers 200 and `/api/recipes` answers 401, as `verify-release` checks.
- On the server, every container is healthy, the data that existed before is present, and a
  pre-migration copy of both databases exists.

**If something fails**

A failure before stopping anything is retried by itself. After that, the commit is marked as
failed, its copy is kept, and the fix is a new commit or `happymeal-deploy retry` from the home
network. `runtime.env` and the old script are still on the server until step 8.

**Result this step leaves**

The first deployment of the new kind, recorded in GitHub.

### Step 8 · Retire public SSH and the old deployment pieces from the server, router and GitHub

**What we want to achieve**

Remove what is no longer used, starting with the exposure of SSH.

**What we will do**

The owner, with exact instructions from the guide:

- Removes the router forward to port 22 and the drop-ins `20-public-ssh.conf` and
  `41-public-ssh.conf`, and restarts the firewall.
- Removes the `happymeal-deploy` account, its `sudoers` and `sshd` drop-ins,
  `/usr/local/sbin/happymeal-ssh-dispatch`, the old `/etc/happymeal/compose.testing.yml` and
  `/etc/happymeal/runtime.env`, and `/home/<user>/happymeal/.env` if nothing else uses it.
- In GitHub, deletes `HOMELAB_SSH_KEY`, `HOMELAB_KNOWN_HOSTS`, `HOMELAB_HOST`,
  `HOMELAB_SSH_PORT` and `HOMELAB_DEPLOY_ENABLED`.

**How we will check it is done**

- From outside the home (mobile data), the former SSH port does not answer; from the home network
  the administrator can still log in.
- A later merge (for example the closing documentation of this story, if it touches code, or the
  next story) deploys by itself.

**Result this step leaves**

A server with no public SSH and no leftovers of the old deployment.

## 6. Closing of the story

### Final result

Delivered on 2026-12-11. The homelab now fetches and applies each version by itself. A systemd timer
runs the root-installed `happymeal-deploy` every 5 minutes; it reads the commit behind the
`develop` tag of `happymeal-api` in GHCR, takes the Compose file from that commit and the secrets from
Bitwarden Secrets Manager, copies both databases, and runs `docker compose up -d --wait`. Each
deployment is reported as a GitHub deployment status on `testing` and as a healthchecks.io ping.
The SSH deployment is gone: the repository, the server, the router and GitHub no longer hold any
piece of it.

The first pull deployment of commit `7e453a0` (merge of [#89](https://github.com/juampiii/HappyMeal/pull/89))
succeeded at 2026-12-11 12:29 UTC, after one failed attempt (see Validation done). The story is
marked **partial** because two things of the criteria have not been seen yet: a later merge
deploying by itself, and a documentation-only merge deploying nothing (the pull request that holds
this closing is that second case).

Pull requests: [#85](https://github.com/juampiii/HappyMeal/pull/85) (plan),
[#87](https://github.com/juampiii/HappyMeal/pull/87) (`be`, health probe of both APIs),
[#88](https://github.com/juampiii/HappyMeal/pull/88) (`iac`),
[#89](https://github.com/juampiii/HappyMeal/pull/89) (story into `develop`) and
[ai-tools#25](https://github.com/juampiii/ai-tools/pull/25) (`verify-release` follows the deployment status).

### Changes from the original plan

The 43 decisions taken during the work, with how to undo each, are in
[implementation/decisions.md](implementation/decisions.md).

| Plan step | Planned | Done | Reason |
| --- | --- | --- | --- |
| 3 | A failure after stopping marks the commit as failed | Same, but when the stop or a dump fails before `up`, the previous containers are started again | Nothing changed in the databases before `up` (decision 28) |
| 4 | Update `.workflow/project.json` and the `verify-release` skill if its code needs it | `project.example.json` in this repository; the verifier changed in ai-tools#25; the owner's local `project.json` changed on 2026-12-11 | The verifier lives in another repository (decision 3) |
| 5 | No file refers to the SSH deployment | Same, except `docs/stories`, the accepted ADRs 0001 to 0003, the section "Retiring the SSH deployment" of the guide and the installer's reminder about `HOMELAB_DEPLOY_ENABLED` | The section guided step 8 and the reminder guided step 6; both can go now (follow-up below) |
| 6 | Runs before the merge report "nothing to deploy" | They stop at "cannot pull ...:develop" and ping a failure, because the `develop` tag does not exist before the first publish | Found while implementing; the manual run was still a valid check of Bitwarden, the token and the registry login |
| 6 | The Bitwarden organization on the default cloud | `deploy.conf` accepts an optional `BWS_SERVER_URL` (`https://vault.bitwarden.eu` or `https://vault.bitwarden.com`), asked by `install.sh` and passed to `bws` as `--server-url` | The owner's organization is on the EU cloud and `bws` defaults to bitwarden.com (decision 43) |
| Closure | New ADR 0004 | New ADR 0005 | 0004 was taken by the menu planning service (story 38) |

### Validation done

**Verified** (seen by the orchestrator):

- Before the merge, in local Docker the way CI runs: `test-compose.sh` (every service healthy with
  `up --wait`; with a failing migration the API never starts), `test-deploy.sh` (36 groups),
  `test-publish.sh` (20 repeated runs without failures), `test-install.sh`, the backup tests, `actionlint`
  and the backend integration tests. After decision 43, `test-deploy.sh` and `test-install.sh` again.
- Merge of #89 into `develop` on 2026-12-11 at 11:43 UTC (commit `7e453a0`): the `testing` workflow
  passed `test` (about 8 minutes, inside the 20-minute limit) and `publish`, and moved the `develop` tag.
- On the server, the first run failed after stopping the API (11:58 UTC) because the
  `JWT_PRIVATE_KEY` stored in Bitwarden was not an EC P-256 key (60 characters, not the 184 of the
  real one). The failure policy worked as designed: GitHub got a `failure` status, the commit was marked
  failed and not retried, and the pre-migration copy was kept in `failed/`. The owner replaced the
  secret; the changed fingerprint made the deployer deploy the same commit again, and GitHub shows
  `success` at 12:29 UTC ("Deployed with every service healthy"). `happymeal-deploy status` lists the
  deployed pair and its copy.
- After the deployment `/` answers 200 and `/api/recipes` answers 401.
- GitHub: the secrets and variables of the SSH deployment were deleted (the command output was seen);
  the environment `testing` is kept.

**Reported by the owner:** the installation of `bws`, `install.sh`, the dry check and the manual run on
the server; the router forward turned off and the firewall drop-ins removed; a login from the home
network after that; the former SSH port closed from mobile data; removal of the deployment account,
`sudoers`, `sshd` drop-in, dispatch script, `compose.testing.yml`, `runtime.env` and the flat SSH-era
dumps and state files.

**Not verified:**

- A later code merge deploying by itself, and a documentation-only merge deploying nothing.
- That healthchecks.io sends its failure email and its silence alert (the deployer pings; the alert was
  not provoked).
- Whether the router forward was deleted or only turned off, and whether the owner's local SSH key
  for Actions and the PowerShell profile variables were removed.
- `rabbitmqctl change_password` with the value on stdin and `docker exec happymeal-api-1 ... resend-recipes`
  (documented, never tried on the server).

### Pending work and limitations

- **Outage of the first deployment.** On `testing` the API was down from about 11:57 to 12:29 UTC
  because of the wrong `JWT_PRIVATE_KEY`. The data was safe (copy taken before migrating). The dry check
  of the secrets in the guide does not validate the format of that key, and an empty project
  downloads a single line break that the deployer reports with a less clear message. Follow-up item
  below.
- **SSH-era leftovers.** The section "Retiring the SSH deployment" and its references in
  `Happymeal-BE/deploy/README.md`, the reminder of `install.sh` about `HOMELAB_DEPLOY_ENABLED` and its
  assertion in `test-install.sh` are now obsolete. Follow-up item below.
- **Token renewal.** `GHCR_READ_TOKEN` and `GITHUB_DEPLOYMENTS_TOKEN` were created for one year
  (about 2027-12-10); nothing alerts before they expire, and the deployer then cannot pull or report. The
  guide explains the renewal. The owner noted the dates: not confirmed.
- **Accepted limits** (decisions 23, 24, 36): a future Compose change can be refused until the
  root-installed script is updated; a tool removed from the server later is reported only by the
  healthchecks.io silence alert; ADRs 0001 to 0003 keep their SSH-era mentions.
- **Verification of the next merges.** The owner should watch the next code merge reach `testing` without
  a login, and that this documentation pull request, when merged, deploys nothing.

Follow-up items: [#55](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/55) (SSH-era leftovers
in the guide and installer) and [#56](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/56) (dry check
of the secrets), both under the epic 33.

## 7. Final technical reference

**Files** (all under `Happymeal-BE/deploy` unless stated; the guide is
[Happymeal-BE/deploy/README.md](../../../Happymeal-BE/deploy/README.md)):

| File | Purpose |
| --- | --- |
| `compose.testing.yml` | The single deployment Compose: one-shot migration services, health checks on every service, started with `up --wait`. |
| `happymeal-deploy` | The root-installed deployer: checks, prepares, stops the writers, copies both databases, deploys, reports; also `retry` and `status`. |
| `happymeal-deploy.service`, `happymeal-deploy.timer` | Run the deployer every 5 minutes (30 s random delay, 90-minute limit). |
| `install.sh` | Installs the script and the units and writes the settings; it does not enable the timer. |
| `publish-images.sh`, `.github/workflows/testing.yml` | Publish the six images and move the `develop` tag; the SSH `deploy` job no longer exists. |
| `test-compose.sh`, `test-deploy.sh`, `test-install.sh`, `test-publish.sh` | Tests that run in the `test` job or in a disposable container. |
| `Happymeal-BE/Shared/Common/Health/HealthProbe.cs`, `Program.cs` and `Dockerfile` of `RecipeBook` and `MenuPlanning` | `--health-probe` mode of both API images (no host is built) and their `HEALTHCHECK`. |
| `.workflow/project.example.json` | `verify.deployment.environment: testing` and `timeoutMinutes: 45`. |

**On the server** (root only): `/usr/local/sbin/happymeal-deploy`, the two units, `/etc/happymeal/deploy.conf`
(`BWS_PROJECT_ID`, optional `BWS_SERVER_URL`, `HEALTHCHECKS_URL`), `/etc/happymeal/bws-token`,
`/var/lib/happymeal-deploy/state` (`deployed`, `failed`, `deployment.log`, lock shared with the backups),
`/var/backups/happymeal/<UTC timestamp>-<commit>/` (last three copies) and `.../failed/` (never deleted automatically).

**Secrets** (names only, project `happymeal-homelab` in Bitwarden Secrets Manager, EU cloud):
`POSTGRES_PASSWORD`, `MENUPLANNING_DB_PASSWORD`, `RABBITMQ_PASSWORD`, `JWT_PRIVATE_KEY`, `GOOGLE_CLIENT_ID`,
`HOUSEHOLD_MEMBER_1`, `HOUSEHOLD_MEMBER_2`, `WEB_HOST`, `GHCR_READ_TOKEN` (classic, `read:packages`, one year)
and `GITHUB_DEPLOYMENTS_TOKEN` (fine-grained, *Deployments* read and write, one year).

**Reporting:** GitHub deployments of the environment `testing` and a healthchecks.io check
(period 5 minutes, grace 30 minutes).

**Documents:** [ADR 0005](../../adr/0005-pull-based-homelab-deployment.md) (decision),
[implementation/operations.md](implementation/operations.md) (operational requirements) and
[implementation/decisions.md](implementation/decisions.md).

## 8. Keywords

deployment, homelab, pull-based deployment, systemd timer, GHCR, Docker Compose, `up --wait`,
Bitwarden Secrets Manager, healthchecks.io, GitHub deployments, SSH, simplification
