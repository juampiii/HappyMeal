# Operational requirements · 37 · Enter ingredients as free text

## How the repository deploys today

A merge into `develop` runs `.github/workflows/testing.yml`: tests, publication of the API,
migration and web images to GHCR with the commit tag, and a restricted SSH command that runs
`/usr/local/sbin/happymeal-deploy` on the homelab. The deployment backs up the database,
migrates, checks the API `/health` and then the web container health. Compose and the scripts
reach the server only when an administrator runs `Happymeal-BE/deploy/install.sh`. Guide:
`Happymeal-BE/deploy/README.md`.

## Requirements

| # | Requirement | Applies to | Who | When | How to check |
| --- | --- | --- | --- | --- | --- |
| 1 | Reinstall `compose.testing.yml` and `happymeal-deploy` with `install.sh`, from a checkout of the story branch that has the `iac` work merged | Homelab | Administrator | Before the final merge | The script ends with "Installed." and `/etc/happymeal/compose.testing.yml` has a `recognizer` service |
| 2 | Make the GHCR package `happymeal-recognizer` public after its first publication, then rerun the workflow of the same commit | GitHub | Owner | After the final merge | The rerun ends healthy |
| 3 | One additive migration: nullable ingredient remark column, applied by the existing migration job | Database | CI / deployment | At deployment | Deployment healthy; existing recipes unchanged |
| 4 | No new required setting or secret. `Recognizer:BaseUrl` defaults to `http://recognizer:8080` | API | - | - | The API starts with an unchanged `runtime.env` |
| 5 | Recognizer container without published ports, memory limit 64 MB | Homelab | CI / deployment | At deployment | `docker ps` shows it healthy with no ports |

## Impact on the current deployment

| Behavior that changes | Effect on the existing deployment | Mitigation |
| --- | --- | --- |
| A fourth image and container | Before item 1, deployments work as before and no recognizer runs | Free-text recognition answers "unavailable"; the rest works |
| The recognizer cannot be pulled or is unhealthy | The workflow ends red; API and web stay deployed; no manual recovery | The deployment script handles the recognizer after the API, without blocking it |
| Recipes may use `diente` or `lata` | An older API image cannot read such a recipe | Recovery documented in the deployment guide |
| A fourth image is built in the publish job | A failed recognizer build or publication fails the job, and nothing is deployed, as for the other images | CI builds and health-checks the image in the test job first |

Run `install.sh` (item 1) just before the final merge: from then on, a deployment of a commit
without a published recognizer image ends red with "recognizer image could not be pulled",
although API and web stay deployed.

## Recovery

A failed recognizer leaves no `needs-recovery` state: fix the cause (item 1 or 2) and rerun the
same commit. Other failures follow `Happymeal-BE/deploy/README.md`.
