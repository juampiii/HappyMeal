# Deploying HappyMeal to the homelab

Every merge into `develop` reaches the `testing` environment in the homelab by itself. The server
checks every 5 minutes which commit `develop` points to and deploys it with the Compose file of that
commit and the secrets of a Bitwarden project. Nothing connects into the server from outside.

## What runs where

```mermaid
flowchart LR
    M[Merge into develop] --> CI["GitHub Actions: test, publish sha-commit images, move the develop tag"]
    CI --> R[(GHCR)]
    T[Server timer, every 5 min] --> D[happymeal-deploy]
    D -- develop tag and images --> R
    D -- secrets --> B[(Bitwarden project)]
    D -- Compose file of the commit --> G[(GitHub repository)]
    D -- "docker compose up --wait" --> S[Containers]
    D -- result --> E[GitHub deployment on testing]
    D -- ping --> H[healthchecks.io]
```

| Piece | Where | What it does |
|---|---|---|
| [`testing.yml`](../../.github/workflows/testing.yml) | GitHub Actions | Tests every pull request. After a merge it publishes six images tagged `sha-<commit>` with [`publish-images.sh`](publish-images.sh) and moves their `develop` tag to that commit, API last and never backwards. Documentation-only merges publish nothing. |
| `happymeal-deploy`, `.service`, `.timer` | Server, installed by root with [`install.sh`](install.sh) | Every 5 minutes: deploys the commit behind `ghcr.io/juampiii/happymeal-api:develop` when the commit or the secrets changed. The script is root-installed, so a merge cannot change its rules. |
| [`compose.testing.yml`](compose.testing.yml) | Repository | The only deployment Compose file. The server reads it from the deployed commit, project name `happymeal`. |
| Bitwarden project `happymeal-homelab` | Bitwarden Secrets Manager | Every secret of the deployment. The server reads it with a read-only machine account. |
| GitHub environment `testing` | GitHub | Shows each deployment (in progress, success, failure) and the commit that runs. |
| healthchecks.io check | healthchecks.io | Emails when a run fails or when the server stops checking for 30 minutes. |
| [`backup/`](backup/) | Server | Daily database backups, with their own installer: see [backups.md](backups.md). |

One run of the deployer, in order:

1. Reads `/etc/happymeal/deploy.conf` and the Bitwarden token, and takes the lock it shares with the
   scheduled backups (waits up to 10 minutes).
2. Downloads the secrets, logs in to GHCR with `GHCR_READ_TOKEN` and reads the commit of the
   `develop` tag. If that commit and the secrets are the ones deployed (or the ones that failed), it
   stops here: *Nothing to deploy*.
3. Fetches the Compose file of the commit, [checks its rules](#rules-for-the-compose-file), and
   pulls every image. Nothing has been stopped yet.
4. Creates a GitHub deployment, stops `api` and `menuplanning`, and copies both databases to
   `/var/backups/happymeal/<UTC timestamp>-<commit>/`.
5. Runs `docker compose up --wait`: creates the menu database if needed, runs both migrations, and
   waits up to 10 minutes until every service is healthy.
6. Records the deployed pair (commit and secrets fingerprint), keeps the last three copies, and
   reports to GitHub and healthchecks.io.

Network pieces that are not in this repository: the router forwards TCP 80 and 443 to the server's
reserved address; the firewall drop-ins `21-public-web.conf` (in
`/etc/systemd/system/homepilab-firewall.service.d/`) and `42-public-web.conf` (in
`/etc/systemd/system/docker.service.d/`) open them; Duck DNS keeps `<domain>` on the public address;
the Google OAuth client lists `https://<domain>` as an authorised JavaScript origin. Apply the firewall
again with `systemctl restart homepilab-firewall.service`.

## Server access and placeholders

`<domain>` is the public name, `<server-address>` the server's address in the home network and
`<user>` the administrator account. The real values are in the owner's password manager. The server
accepts only keys and only from the home network:

```powershell
ssh -o IdentitiesOnly=yes -i "$env:USERPROFILE\.ssh\homepilab-juampi-personal" <user>@<server-address>
```

Then `sudo -i`. Every server command of this guide runs in that root shell.

## Installation

Needs the Bitwarden project, the two GitHub tokens and the healthchecks.io check of the
[owner checklist](#owner-checklist-before-the-first-pull-deployment). On a server that still has the
SSH deployment, first switch off its job ([retirement, part 1](#retiring-the-ssh-deployment)).

**Tools.** Docker with the Compose plugin (it must support `docker compose config --no-env-resolution`),
`git`, `curl`, `jq`, `flock` and `timeout` (Debian packages `util-linux` and `coreutils`), and `bws`:

```bash
apt-get update && apt-get install -y git curl jq unzip
```

For `bws`, download the Linux x86-64 zip of the latest release from
<https://github.com/bitwarden/sdk-sm/releases> (`curl -fLO <asset URL>`), compare its SHA-256 with the
checksum file of the release, and install it:

```bash
sha256sum <zip>
unzip <zip> bws
install -o root -g root -m 755 bws /usr/local/bin/bws
bws --version
```

**Install.** From a fresh clone of the branch to install (`develop`, or a story branch before its
merge):

```bash
rm -rf /root/happymeal-install
git clone --depth 1 --branch develop https://github.com/juampiii/HappyMeal.git /root/happymeal-install
bash /root/happymeal-install/Happymeal-BE/deploy/install.sh
```

`install.sh` checks the tools before changing anything, then asks on the terminal (never as
arguments):

| Question | Answer |
|---|---|
| `/etc/happymeal/deploy.conf exists. Replace it? [y/N]` | Only on a reinstallation. Enter keeps it (it is checked as the deployer reads it). |
| `Bitwarden project id (BWS_PROJECT_ID):` | The project's id, a lower-case UUID. |
| `Bitwarden cloud (BWS_SERVER_URL; empty for bitwarden.com, or https://vault.bitwarden.eu):` | Empty for an organization on bitwarden.com; `https://vault.bitwarden.eu` for one on the EU cloud (its web vault is at `vault.bitwarden.eu`). Nothing else is accepted. |
| `healthchecks.io ping URL of the deployment check (HEALTHCHECKS_URL, not shown):` | The `https://hc-ping.com/...` address, without a trailing slash or query. |
| `/etc/happymeal/bws-token exists. Replace it? [y/N]` | Only on a reinstallation. |
| `Access token of the Bitwarden machine account (not shown):` | The machine account's access token. |

It writes these files and only runs `systemctl daemon-reload`: it does not enable the timer, deploy
or touch any container.

| Path | Owner and mode | Content |
|---|---|---|
| `/etc/happymeal/` | root, `700` | Also holds `backup/` of the scheduled backups. |
| `/etc/happymeal/deploy.conf` | root, `600` | Data, never executed: `BWS_PROJECT_ID=<uuid>`, `HEALTHCHECKS_URL=<url>` and, only for an organization on the EU cloud, `BWS_SERVER_URL=https://vault.bitwarden.eu` (`https://vault.bitwarden.com` is also accepted, and is the default when the line is absent). Blank lines and `#` lines are allowed; any other key stops every run. |
| `/etc/happymeal/bws-token` | root, `600` | The access token on one line. |
| `/usr/local/sbin/happymeal-deploy` | root, `755` | The deployer. |
| `/etc/systemd/system/happymeal-deploy.service` and `.timer` | root, `644` | The service ends a run after 90 minutes (`TimeoutStartSec`) and then gives the script 5 more minutes (`TimeoutStopSec`) to start the stopped writers again; the timer runs at every multiple of 5 minutes, with up to 30 s of random delay. |

The deployer refuses to run when `deploy.conf` or `bws-token` belong to another user or can be read by
others. To change a value later, run `install.sh` again and answer `y` for that file.

**First run by hand, then the timer:**

```bash
happymeal-deploy
happymeal-deploy status
systemctl enable --now happymeal-deploy.timer
```

The run must end with `Nothing to deploy`, `Deployed <commit>` or a clear reason. Before the first
merge that publishes the `develop` tag, it ends with
`Deployment check failed: cannot pull ghcr.io/juampiii/happymeal-api:develop`: Bitwarden and the GHCR
login already worked and nothing was changed. In that case enable the timer just before that merge,
or accept healthchecks.io failure pings until then.

Files the deployer creates by itself: `/run/happymeal-deploy` (700, emptied after every run, where the
secrets of a run live), `/var/lib/happymeal-deploy/state` (700) and `/var/lib/happymeal-deploy/checkout`
(700, recreated for each deployment).

## Secrets in Bitwarden

All secrets live in the Bitwarden Secrets Manager project `happymeal-homelab`. The server can only read
it, through a machine account with read access to that project alone. Never copy a value into the
repository, a chat or an email.

| Name | What it is |
|---|---|
| `POSTGRES_PASSWORD` | Password of the PostgreSQL user `happymeal`. PostgreSQL applies it only to an empty volume: [rotate it with care](#postgres_password). |
| `MENUPLANNING_DB_PASSWORD` | Password of the PostgreSQL user `menuplanning`. The `menuplanning-db` service sets it on every deployment. |
| `RABBITMQ_PASSWORD` | Password of the RabbitMQ user `happymeal`. RabbitMQ applies it only to an empty volume: [rotate it with care](#rabbitmq_password). |
| `JWT_PRIVATE_KEY` | Key that signs the API's access tokens: EC P-256, PKCS#8 DER, base64, one line. Generate one with `openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 \| openssl pkcs8 -topk8 -nocrypt -outform DER \| base64 -w0`. |
| `GOOGLE_CLIENT_ID` | Client id of the Google OAuth web application. |
| `HOUSEHOLD_MEMBER_1`, `HOUSEHOLD_MEMBER_2` | Google emails of the two household members. |
| `WEB_HOST` | Public name of the site, `<domain>`, without `https://` or port. |
| `GHCR_READ_TOKEN` | Required. Classic token of `juampiii` with only `read:packages`, for pulling the images. Used only by the deployer. |
| `GITHUB_DEPLOYMENTS_TOKEN` | Fine-grained token for the GitHub deployment status. Used only by the deployer. Without it the deployment still runs and healthchecks.io gets a failure. |

Rules the deployer enforces on the download (a break stops the run before the registry, and nothing
changes):

- Names start with a letter or `_`, contain only letters, digits and `_`, are unique, and do not start
  with `COMPOSE_`.
- Values are one line, with no double quote, `$`, backslash or line break. Letters and digits are always
  safe. `GITHUB_DEPLOYMENTS_TOKEN` may only have letters, digits and `_`.
- Compose receives every secret except the two tokens, but a container only gets those its service
  names in `compose.testing.yml`. Changing any secret except the two tokens makes the next check deploy
  the same commit again.

## Adding a service or a secret

**A secret.** Add it to the Bitwarden project first, then merge the Compose change that uses it as
`${NAME:?message}`. If the merge arrives first, every check fails before stopping anything
(`docker compose config failed`) until the secret exists, and then deploys by itself.

**A service.** Add it to `compose.testing.yml` in a pull request, following the
[rules](#rules-for-the-compose-file):

- An image of this repository uses `ghcr.io/juampiii/happymeal-<name>:${HAPPYMEAL_TAG:?Commit tag required}`;
  the deployer sets the tag. Add it to `publish-images.sh` and to the `develop` tag loop of
  `testing.yml` (the API stays last). A new GHCR package is private, which is fine: the server pulls
  with a token.
- A third-party image is pinned to a version.
- A long-running service has a health check (in the image or in Compose), because `up --wait` treats
  a service without one as ready as soon as it runs. A one-shot service has `restart: 'no'` and
  whatever needs it waits with `condition: service_completed_successfully`.
- Every service must become healthy: one that does not fails the deployment.

Only a root reinstallation (`install.sh` from `develop`) changes what the deployer does. That is needed
when a new service writes to a database (the deployer stops `api` and `menuplanning` before copying),
when there is a new database to copy before migrating (today `happymeal` and `menuplanning`), or when
the Compose file needs something the rules refuse. A new database also goes into the scheduled backups:
[backups.md](backups.md#añadir-una-base-de-datos).

## Rotating a secret

Change the value in Bitwarden. Within about 5 minutes the deployer sees new secrets and deploys the
same commit again, with the usual brief stop of the API and a new pre-migration copy. `GHCR_READ_TOKEN`
and `GITHUB_DEPLOYMENTS_TOKEN` are the exception the other way: they are used from the next run and
deploy nothing. To apply a change at once instead of waiting: `systemctl start happymeal-deploy.service`.

Changing `JWT_PRIVATE_KEY` does not sign anyone out: the web app renews the session with its refresh
token, which does not depend on the key. The menu service, which checks sessions with the API's public
key, is stopped and started by that deployment, so it does not keep the old key.

### `POSTGRES_PASSWORD`

PostgreSQL keeps the password it had: the variable only applies when the data volume is created. If the
new value reached Bitwarden first, the next deployment would stop the API and then fail, because the
migrations and the API would log in with a password the database does not know. So the database comes
first, and the two steps go one right after the other (between them, new connections of the running API
fail):

1. Generate the new password in Bitwarden's generator (20 or more letters and digits) **without saving
   it in the secret yet**.
2. On the server, as root, change it in PostgreSQL. The value is pasted at the prompt and reaches
   PostgreSQL through standard input, never as an argument:

   ```bash
   (
   set -euo pipefail
   IFS= read -r -s -p 'New POSTGRES_PASSWORD: ' password; echo
   [[ $password =~ ^[A-Za-z0-9]{20,}$ ]] || { echo 'Use 20 or more letters and digits'; exit 1; }
   printf "ALTER ROLE happymeal PASSWORD '%s';\n" "$password" |
     docker exec -i happymeal-postgres psql -U happymeal -d postgres -v ON_ERROR_STOP=1 -q
   echo 'Changed the password of happymeal in PostgreSQL'
   )
   ```

3. Save the same value as `POSTGRES_PASSWORD` in Bitwarden.
4. Deploy now and check: `systemctl start happymeal-deploy.service`, then `happymeal-deploy status`.

Inside the container `psql` connects through the local socket, which needs no password, so step 2
works whatever the old value was. If the order was wrong and a deployment already failed, do step 2
with the value that is in Bitwarden and run `happymeal-deploy retry`.

### `RABBITMQ_PASSWORD`

Same reason and order: RabbitMQ only creates its user from the variable on an empty volume.

1. Generate the new password in Bitwarden's generator without saving it yet.
2. On the server, as root:

   ```bash
   (
   set -euo pipefail
   IFS= read -r -s -p 'New RABBITMQ_PASSWORD: ' password; echo
   [[ $password =~ ^[A-Za-z0-9]{20,}$ ]] || { echo 'Use 20 or more letters and digits'; exit 1; }
   printf '%s\n' "$password" |
     docker exec -i happymeal-rabbitmq-1 su-exec rabbitmq rabbitmqctl change_password happymeal
   )
   ```

3. Save it as `RABBITMQ_PASSWORD` in Bitwarden, then `systemctl start happymeal-deploy.service`.

A wrong order does not fail the deployment: the services start, but cannot reach RabbitMQ, and
publications wait in the outbox. Doing step 2 with the value in Bitwarden fixes it
([messaging.md](messaging.md)).

## Renewing the GitHub tokens

Both tokens are valid for one year. Keep a calendar reminder two weeks before each expiry date.

| Token | How to create it (GitHub → Settings → Developer settings → Personal access tokens) | When it expires |
|---|---|---|
| `GHCR_READ_TOKEN` | **Tokens (classic)**, account `juampiii`, scope `read:packages` only, expiration in one year. | Every run fails before stopping anything (`login to ghcr.io failed`). |
| `GITHUB_DEPLOYMENTS_TOKEN` | **Fine-grained tokens**, resource owner `juampiii`, only the repository `juampiii/HappyMeal`, repository permission **Deployments: Read and write**, expiration in one year. | Deployments still run; healthchecks.io reports `GitHub could not be updated`. |

To renew one: create the new token, replace the value of the secret in Bitwarden (no deployment
follows), wait for the next deployment or check, and then delete the old token in GitHub. The Bitwarden
machine account's access token is renewed the same way if it has an expiry date: create a new one in
Bitwarden, run `install.sh` again and replace only `bws-token`, then revoke the old one.

## Reading the status

| Where | What it shows |
|---|---|
| `happymeal-deploy status` (root) | The deployed and the failed commit, each with the first 12 characters of its secrets fingerprint, the copies kept and the copies of failed deployments. Needs neither Bitwarden nor the network. |
| `journalctl -u happymeal-deploy -n 50` | Every run: `Nothing to deploy: ...`, `Deploying <commit>`, `Deployed <commit>`, or the reason of a failure. |
| `systemctl list-timers happymeal-deploy.timer` | When the next check runs. |
| `/var/lib/happymeal-deploy/state/deployment.log` (root only) | The Compose commands of the last deployment and their output, with secret values replaced by `***`. |
| GitHub → repository → **Environments** → `testing` (or <https://github.com/juampiii/HappyMeal/deployments/testing>) | Each deployment with its commit and its state; a failure carries the reason. |
| healthchecks.io | Every run pings: success, or failure with the reason. One email when it turns down (a failure, or 30 minutes without a ping) and one when it recovers. |

After a deployment, on the server:

```bash
docker compose -p happymeal ps -a            # every service healthy; the three one-shot services exited (0)
curl --fail http://127.0.0.1:8091/health; echo
curl --fail http://127.0.0.1:8093/health; echo
curl -s -o /dev/null -w '%{http_code}\n' https://<domain>/api/recipes    # 401
```

The API (8091), the menu service (8093) and the RabbitMQ panel (15672) listen only on the server's
loopback. The public name may not answer from inside the home network if the router does not support
hairpin NAT; check it from mobile data.

## Failures and retry

| Where it fails | What has changed | What happens next |
|---|---|---|
| Before stopping anything: settings, lock, Bitwarden, registry, `develop` tag, Compose rules, image pull, PostgreSQL state | Nothing | Retried at every check. No GitHub deployment is created; healthchecks.io gets a failure. |
| Stopping `api` and `menuplanning`, or copying a database | Nothing in the databases | The commit and secrets pair is marked as failed and the previous `api` and `menuplanning` are started again. |
| `up --wait`: migrations, or a service not healthy in 10 minutes | Migrations may have run | The pair is marked as failed. No rollback: migrations only go forward, so part of the application may be down. |

A failed pair is not tried again by itself, so a broken migration is not copied and retried every 5
minutes. The pre-migration copy of that run moves to `/var/backups/happymeal/failed/`, out of the
three-copy rotation, and is never deleted automatically. The next deployment happens when:

- a newer commit reaches `develop` (the usual fix: merge a fix or a revert);
- a secret other than the two GitHub tokens changes (a new fingerprint);
- root runs `happymeal-deploy retry`, after fixing a cause outside the code. It clears the failed mark
  of the current pair and deploys at once in the terminal.

A PostgreSQL container that is stopped while its data volume exists also fails before stopping
anything: start it (`docker start happymeal-postgres`) and the next check continues.

## Restoring a pre-migration copy

For a migration that damaged data, or a deployment that left the databases in a state the next fix
cannot use. Each copy is a folder `<UTC timestamp>-<commit>` with `happymeal.dump` and, once the menu
database exists, `menuplanning.dump`. The `<commit>` is the one being deployed; the data is from just
before it. A folder ending in `.incomplete` is not usable.

1. Stop the checks and choose the copy:

   ```bash
   systemctl disable --now happymeal-deploy.timer
   systemctl is-active happymeal-deploy.service    # inactive or failed; otherwise wait
   happymeal-deploy status
   ```

2. Restore both databases. Each current database is renamed aside, never deleted, and the copy goes
   into a new empty one with its original owner. Set `copy=` to the chosen folder:

   ```bash
   (
   set -euo pipefail
   copy=/var/backups/happymeal/failed/<UTC timestamp>-<commit>
   [[ -d $copy && $copy != *.incomplete ]]
   exec 9>/var/lib/happymeal-deploy/state/lock
   flock -w 600 9
   docker stop happymeal-api-1 happymeal-menuplanning-1 ||
     { echo 'Could not stop api or menuplanning (see the error above); nothing was changed'; exit 1; }
   stamp=$(date -u +%Y%m%d%H%M%S)
   for database in happymeal menuplanning; do
     dump=$copy/$database.dump
     if [ ! -s "$dump" ]; then echo "No copy of $database in $copy: left as it is"; continue; fi
     docker exec happymeal-postgres psql -U happymeal -d postgres -v ON_ERROR_STOP=1 -q \
       -c "ALTER DATABASE $database RENAME TO ${database}_before_restore_$stamp"
     echo "Set aside: ${database}_before_restore_$stamp"
     docker exec happymeal-postgres createdb -U happymeal -O "$database" -T template0 "$database"
     docker exec -i happymeal-postgres pg_restore -U happymeal -d "$database" \
       --exit-on-error --single-transaction < "$dump"
     echo "Restored $database"
   done
   )
   ```

   If it stops before `Set aside`, nothing changed. If it stops after it, the database being restored
   is incomplete: rename it aside as well and rename the `_before_restore_` one back with
   `ALTER DATABASE ... RENAME TO ...` (same `psql` command), then try again.

3. The application stays stopped: the restored data is older than the schema the running images
   expect. Choose what runs on it:
   - a fix or a revert merged into `develop`: enable the timer, and the next check migrates the
     restored data with that commit;
   - the same commit, when the cause was outside the code: enable the timer and run
     `happymeal-deploy retry`. If that commit had been deployed successfully, first
     `rm /var/lib/happymeal-deploy/state/deployed`, so that it is deployed again.

   ```bash
   systemctl enable --now happymeal-deploy.timer
   ```

4. Once the application is checked, drop each database set aside, one by one (**permanent**). List them
   with `docker exec happymeal-postgres psql -U happymeal -d postgres -tAc 'SELECT datname FROM pg_database'`
   and put the exact name in the first line:

   ```bash
   name=happymeal_before_restore_YYYYMMDDHHMMSS
   [[ $name =~ ^(happymeal|menuplanning)_before_restore_[0-9]{14}$ ]] &&
     docker exec happymeal-postgres dropdb -U happymeal "$name" && echo "Dropped $name" ||
     echo 'Nothing was dropped'
   ```

   Remove a copy in `failed/` by hand when it is no longer needed.

These copies stay on the server. To recover from Google Drive, or after losing the server, see
[backups.md](backups.md).

## Rules for the Compose file

The deployer refuses a commit whose `compose.testing.yml` could reach the host. The refusal happens
before anything is stopped, so the running version stays and no GitHub deployment is created; the
reason is in the journal and in the healthchecks.io failure. The check repeats every 5 minutes until a
newer commit fixes the file.

The raw file must:

- contain only printable ASCII, tabs and line feeds;
- not contain the words `include` or `extends`, in any case, **comments included**;
- not contain `!` (YAML tags such as `!reset`);
- not contain `\x`, `\u` or `\U` escapes, or a line that ends in a backslash.

In the configuration that Compose renders (every profile), no service may have: a mount other than a
named volume or `tmpfs` (no host path), a mount of the Docker socket, `privileged`, `cap_add`, `devices`,
`device_cgroup_rules`, `gpus`, device reservations under `deploy`, `network_mode`, `pid` or `ipc` set to
`host` or `container:...`, `uts`, `userns_mode` or `cgroup` set to `host`, any `security_opt` except
`no-new-privileges`, `volumes_from`, `env_file`, `label_file`, `build`, `provider`, or privileged
`post_start`/`pre_stop` hooks. At the top level: no `host` or external network, no volume with
`driver_opts`, and no secret or config read from a file.

Changing a rule means changing `happymeal-deploy` and reinstalling it as root.

## Tests

The CI `test` job runs these from the repository root, with Docker, in disposable containers; the same
commands work locally in Bash (Git Bash on Windows). They never contact the server, GHCR, GitHub,
Bitwarden or healthchecks.io (they only pull public base images and distribution packages).

Deployer and `publish-images.sh`:

```bash
bash -n Happymeal-BE/deploy/install.sh
bash -n Happymeal-BE/deploy/happymeal-deploy
docker run --rm --entrypoint sh -e HAPPYMEAL_DEPLOY_TEST=1 \
  --mount "type=bind,source=$PWD/Happymeal-BE/deploy,target=/source,readonly" \
  postgres:18-alpine -c \
  'apk add --no-cache bash util-linux coreutils findutils jq >/dev/null && bash /source/test-deploy.sh && bash /source/test-publish.sh'
```

Installer and systemd units:

```bash
bash -n Happymeal-BE/deploy/test-install.sh
docker run --rm --entrypoint bash -e HAPPYMEAL_DEPLOY_TEST=1 \
  --mount "type=bind,source=$PWD/Happymeal-BE/deploy,target=/source,readonly" \
  debian:trixie-slim -c \
  'apt-get update -qq && DEBIAN_FRONTEND=noninteractive apt-get install -y -qq systemd strace >/dev/null && bash /source/test-install.sh'
```

Scheduled backups and their installer:

```bash
bash -n Happymeal-BE/deploy/backup/happymeal-backup
bash -n Happymeal-BE/deploy/backup/install.sh
bash -n Happymeal-BE/deploy/backup/test-backup.sh
bash -n Happymeal-BE/deploy/backup/test-install.sh
docker run --rm --entrypoint bash -e HAPPYMEAL_BACKUP_TEST=1 \
  --mount "type=bind,source=$PWD/Happymeal-BE/deploy/backup,target=/source,readonly" \
  postgres:18-trixie -c \
  'apt-get update -qq && DEBIAN_FRONTEND=noninteractive apt-get install -y -qq rclone curl >/dev/null && bash /source/test-backup.sh'
docker run --rm --entrypoint bash -e HAPPYMEAL_BACKUP_TEST=1 \
  --mount "type=bind,source=$PWD/Happymeal-BE/deploy/backup,target=/source,readonly" \
  debian:trixie-slim -c \
  'apt-get update -qq && DEBIAN_FRONTEND=noninteractive apt-get install -y -qq systemd >/dev/null && bash /source/test-install.sh'
```

The deployment Compose itself (`up --wait` from an empty project, and a failed migration that keeps the
API from starting) is checked by `bash Happymeal-BE/deploy/test-compose.sh ci`, which builds the images
that are missing and removes its project at the end. CI first tags its web and recognizer smoke-test
images as `ghcr.io/juampiii/happymeal-web:ci` and `ghcr.io/juampiii/happymeal-recognizer:ci`. Never run
it on the server.

## Owner checklist before the first pull deployment

Story 54, step 6. Nothing here stops or changes the running application.

1. **Bitwarden.** In an organization with Secrets Manager (the free plan is enough) on the
   **bitwarden.com** or the **EU** cloud (`vault.bitwarden.eu`). Without a `BWS_SERVER_URL` line in
   `deploy.conf`, `bws` uses bitwarden.com and does not find an EU organization; the installer asks
   for the cloud:
   - create the project `happymeal-homelab` and add the secrets of [the table](#secrets-in-bitwarden).
     On a server that runs the SSH deployment, take the values from it as in
     [retirement, part 1](#retiring-the-ssh-deployment);
   - create a machine account (for example `happymeal-homelab-deployer`) with **read** access to that
     project only, and an access token for it.
2. **GitHub tokens.** Create `GHCR_READ_TOKEN` and `GITHUB_DEPLOYMENTS_TOKEN` as described in
   [Renewing the GitHub tokens](#renewing-the-github-tokens), store them in the project and note both
   expiry dates.
3. **healthchecks.io.** Create a check `happymeal-deploy` with a simple schedule: **Period 5 minutes**,
   **Grace Time 30 minutes**. Check that email notifications are on for it and copy its ping URL (a
   secret).
4. **Switch off the old job:** [retirement, part 1](#retiring-the-ssh-deployment), second point.
5. **Server.** Install the tools and the deployer from the story branch
   (`--branch feature/54-simplify-homelab-deployment`), as in [Installation](#installation), and run it
   once by hand: it ends at `cannot pull ...:develop`, which already proves Bitwarden, the token and
   the registry login. Enable the timer just before merging, or accept failure pings until then: until
   the merge publishes `:develop`, every run stops at the pull.
6. **Dry check of the secrets**, as root, against the Compose file of the installed checkout. It
   downloads the secrets as the deployer does (token through the environment, an empty HOME, no
   `BWS_*` settings) into a root-only folder under `/run`, which it always deletes. It applies the
   deployer's line rules, leaves out the two GitHub tokens as the deployer does (Compose does not use
   them), and renders the file with a dummy image tag. It prints no value:

   ```bash
   (
   set -euo pipefail
   umask 077
   unset "${!BWS_@}"
   dir=$(mktemp -d /run/happymeal-dry-check.XXXXXX)
   trap 'rm -rf -- "$dir"' EXIT
   mkdir "$dir/home"
   token=''
   IFS= read -r token < /etc/happymeal/bws-token || [[ -n $token ]]
   project=$(sed -n 's/^BWS_PROJECT_ID=//p' /etc/happymeal/deploy.conf)
   cloud=$(sed -n 's/^BWS_SERVER_URL=//p' /etc/happymeal/deploy.conf)
   server=()
   [[ -z $cloud ]] || server=(--server-url "$cloud")
   # bws may repeat the token in its errors, so they are never printed.
   BWS_ACCESS_TOKEN=$token HOME=$dir/home timeout 120 \
     bws "${server[@]}" secret list "$project" --output env > "$dir/bitwarden.env" 2> "$dir/bws.err" ||
     { echo "bws failed (exit $?); its messages are not shown, as they may hold the token"; exit 1; }
   unset token
   bad=$(grep -nvE '^[A-Za-z_][A-Za-z0-9_]*="[^"$\\]*"$' "$dir/bitwarden.env" | cut -d: -f1 | tr '\n' ' ' || true)
   [[ -z $bad ]] || { echo "Lines of the download that the deployer would refuse: $bad"; exit 1; }
   grep -vE '^(GHCR_READ_TOKEN|GITHUB_DEPLOYMENTS_TOKEN)=' "$dir/bitwarden.env" > "$dir/secrets.env" || true
   env -i PATH="$PATH" HOME="$dir/home" HAPPYMEAL_TAG=dry-check docker compose --project-name happymeal \
     --env-file "$dir/secrets.env" -f /root/happymeal-install/Happymeal-BE/deploy/compose.testing.yml \
     config --quiet
   echo 'Dry check passed'
   )
   ```

   Success prints only `Dry check passed`. A missing or misnamed secret fails with
   `required variable <NAME> is missing a value`; a value with a quote, `$` or backslash fails with
   the line numbers to fix in Bitwarden. Fix the project and run it again. (The deployer also refuses
   repeated names and names starting with `COMPOSE_`.)
7. **Check the timer**, once enabled: `journalctl -u happymeal-deploy` shows a run every 5 minutes and
   healthchecks.io receives the pings. Until the merge creates the `develop` tag, the runs end at
   `cannot pull ...:develop`.

## Retiring the SSH deployment

Story 54, step 8. Part 1 comes before the installation; the rest after the first successful pull
deployment (`happymeal-deploy status` shows it, and GitHub shows it as deployed).

**1. Before installing: carry the secrets over and switch off the old job.**

- The Bitwarden values of all but the two tokens are the ones of `/etc/happymeal/runtime.env`: see
  them on the server as root and paste each one into Bitwarden, without surrounding quotes. This
  lists the names and flags a value with quotes, `$` or a backslash (remove surrounding quotes;
  otherwise choose a new value, for the two passwords [as in a rotation](#rotating-a-secret)),
  without printing any value:

  ```bash
  while IFS= read -r line; do
    [[ $line =~ ^[[:space:]]*(#|$) ]] && continue
    name=${line%%=*}; value=${line#*=}
    [[ $value == *[\"\$\\]* ]] && echo "$name: has a quote, \$ or backslash" || echo "$name"
  done < /etc/happymeal/runtime.env
  ```

- GitHub → Settings → Secrets and variables → Actions → Variables: set the repository variable
  `HOMELAB_DEPLOY_ENABLED` to `false`. Installing replaces the script the old SSH job calls; the switch
  stops that job from reaching it. The installer repeats this reminder; after this retirement it no
  longer applies.

**2. Public SSH.** Keep an SSH session open from the home network while doing this.

- In the router, delete the forward of the external SSH port to port 22 of the server.
- On the server, as root:

  ```bash
  rm /etc/systemd/system/homepilab-firewall.service.d/20-public-ssh.conf
  rm /etc/systemd/system/docker.service.d/41-public-ssh.conf
  systemctl daemon-reload
  systemctl restart homepilab-firewall.service
  iptables -L HPL_INPUT -n --line-numbers
  ```

- From a second window in the home network, log in again before closing the first one. From mobile
  data, `Test-NetConnection <domain> -Port <former SSH port>` must report `TcpTestSucceeded : False`.

Keep `/etc/ssh/sshd_config.d/50-global-key-only.conf` (keys only for every account).

**3. The deployment account and the old files**, as root:

```bash
rm /etc/sudoers.d/happymeal-deploy && visudo -c
rm /etc/ssh/sshd_config.d/00-happymeal-deploy.conf && sshd -t && systemctl reload ssh
userdel happymeal-deploy
rm -rf /var/lib/happymeal-deploy/.ssh
rm /usr/local/sbin/happymeal-ssh-dispatch
rm /etc/happymeal/compose.testing.yml /etc/happymeal/runtime.env
```

Never `userdel -r`: the account's home is `/var/lib/happymeal-deploy`, which holds the state of the
new deployer. Delete `/home/<user>/happymeal/.env` too if nothing else uses it.

**4. Old copies and state files.** Once `happymeal-deploy status` lists a copy of its own:

```bash
find /var/backups/happymeal -maxdepth 1 -type f -name '*.dump' -print -delete
cd /var/lib/happymeal-deploy/state &&
  rm -f current current.tmp latest-run latest-run.tmp needs-recovery migration.log menuplanning-migration.log
ls -l /var/lib/happymeal-deploy/state    # lock, deployed, deployment.log, backup-upload.lock and, maybe, failed
```

The first command removes only the flat SSH-era dumps; the folders of the new copies, `failed/` and
`scheduled/` stay.

**5. GitHub.** In Settings → Environments → `testing`, delete the secrets `HOMELAB_SSH_KEY` and
`HOMELAB_KNOWN_HOSTS` and the variables `HOMELAB_HOST` and `HOMELAB_SSH_PORT`. In Settings → Secrets and
variables → Actions → Variables, delete `HOMELAB_DEPLOY_ENABLED`. **Keep the environment `testing`**:
the deployer reports there (its protection rules do not apply to deployments created through the
API). On the owner's computer, delete the Actions key `$env:USERPROFILE\.ssh\happymeal-actions-testing`
(and `.pub`), and the PowerShell profile variables `HOMELAB_USER`, `HOMELAB_LAN_IP` and `HOMELAB_HOST`
if nothing else uses them.

**6. Check.** The former SSH port does not answer from mobile data, the administrator still logs in from
the home network, and the next merge deploys by itself.
