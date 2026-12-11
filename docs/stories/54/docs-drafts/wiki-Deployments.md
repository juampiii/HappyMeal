# Deployments

CI/CD runs in [GitHub Actions](https://github.com/juampiii/HappyMeal/actions). A merge to `develop` deploys to the homelab (`testing`) by itself, and the server is the one that fetches the new version.

## How a version reaches the server

1. The `testing` workflow runs the tests, publishes the six images as `sha-<commit>` to GHCR and, when every image exists, moves the `develop` tag of each one to that commit.
2. A timer on the server checks every 5 minutes. It reads the commit behind `happymeal-api:develop`, takes the Compose file of that commit and the secrets from Bitwarden Secrets Manager, copies both databases, and starts every service with `docker compose up --wait`.
3. The result appears as a deployment of the environment `testing` in GitHub and as a ping to healthchecks.io, which emails when a deployment fails or the server stops checking.

Documentation-only commits publish no images and move no tag, so nothing is deployed.

## Where to read more

- How to operate it, retry a failed deployment, restore a copy and renew tokens: [Operations / Deployment](/Operations/Deployment).
- Why it works this way: [ADR 0005](/Technical-decisions/0005-pull-based-homelab-deployment).
- The installation and recovery guide, in the repository: [Happymeal-BE/deploy/README.md](https://github.com/juampiii/HappyMeal/blob/develop/Happymeal-BE/deploy/README.md).

Keep deployment scripts and workflow definitions in GitHub. Do not provision Azure infrastructure or enable paid services without explicit owner confirmation.
