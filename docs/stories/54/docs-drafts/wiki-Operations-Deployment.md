# Deployment

How to check, retry and maintain the automatic deployment of HappyMeal to the homelab. Use this page when a deployment fails, when the healthchecks.io alert arrives, or when a token is about to expire. How the flow works is in [Deployments](/Deployments).

## Day to day

- Nothing to do after a merge: within about 20 minutes GitHub shows the commit as deployed to `testing`, and `/` and `/api/recipes` answer (200 and 401 when not signed in).
- Administration only works from the home network. Log in to the server with your key and use `sudo -i`.
- `happymeal-deploy status` shows the deployed commit with the fingerprint of its secrets, a failed pair if there is one, and the copies of the databases.
- `journalctl -u happymeal-deploy` shows each check. "Nothing to deploy" is the normal result between merges.

## When a deployment fails

- **Before anything is stopped** (Bitwarden, registry or Compose check): the running version keeps working and the next check retries by itself. The reason is in the journal.
- **After the API is stopped**: the API stays down, GitHub shows a `failure` status and the commit is not retried. The copy taken before migrating is kept in `/var/backups/happymeal/failed/`. Read `/var/lib/happymeal-deploy/state/deployment.log` as root, fix the cause, and then: change a secret in Bitwarden, merge a newer commit, or run `happymeal-deploy retry`.
- Never delete the copy of a failed deployment until the application is healthy again.
- Restoring a copy and the exact steps are in the [guide](https://github.com/juampiii/HappyMeal/blob/develop/Happymeal-BE/deploy/README.md).

## Secrets and tokens

- Secrets live in the Bitwarden Secrets Manager project `happymeal-homelab` (EU cloud). Adding or changing one needs no merge: the server deploys again within minutes when their fingerprint changes. Values must be one line with no double quote, `$` or backslash; `JWT_PRIVATE_KEY` must be an EC P-256 key in PKCS#8 DER, base64.
- Two tokens in that project expire after one year: `GHCR_READ_TOKEN` (pulls the images) and `GITHUB_DEPLOYMENTS_TOKEN` (reports to GitHub). Nothing warns before they expire; renew them as the guide describes and write the new dates down.
- Exceptions to "change it in Bitwarden": `POSTGRES_PASSWORD` and `RABBITMQ_PASSWORD` are applied only to an empty volume. Follow the rotation steps in the guide.

## Alerts

healthchecks.io emails when a deployment fails and when the server stops checking for more than 30 minutes (check period 5 minutes).

## More

- [ADR 0005](/Technical-decisions/0005-pull-based-homelab-deployment)
- [Guide in the repository](https://github.com/juampiii/HappyMeal/blob/develop/Happymeal-BE/deploy/README.md)
- [Backups](/Backups)
