# Decisions · 54 · Simplify the homelab deployment pipeline

Decisions taken during implementation. Taken alone means the orchestrator decided under
the escalation policy. Add a row before acting on the decision.

| # | Date | Decision | Why | Alternative discarded | How to undo | Taken by |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 2026-12-10 | Two roles in the one repository: `be` (health probe in both APIs and their Dockerfiles) and `iac` (Compose, workflow, deployer, installer, guide), in `sequential` mode, `be` first | `up --wait` needs a health check in the API images before the Compose check can pass; the rest is infrastructure | One `iac` role that also edits C# code | Merge both role branches; nothing depends on the split | User (confirmed manifest) |
| 2 | 2026-12-10 | API and menu service images report health with a `--health-probe` mode of their own assembly (GET `127.0.0.1:8080/health`, exit 0/1, no host built) declared as `HEALTHCHECK` in the Dockerfile | No shell tools in the images and no new package; same pattern as the recognizer (`happymeal-recognizer healthcheck`) | A shared probe project; installing curl in the image | Remove the `HEALTHCHECK` lines and the argument handling | User |
| 3 | 2026-12-10 | The verifier change that lets `verify-release` follow a GitHub deployment status is done in a separate session and pull request in `ai-tools`; this story only updates `.workflow/project.example.json` (and the owner's local `project.json`) | The verifier lives in another repository; it is needed before step 7 | Checking step 7 by hand; a third role in this run | Keep `verify.job` mode in the local configuration | User |
| 4 | 2026-12-10 | Container tests, the `compose up --wait` check and backend integration tests run locally with Docker Desktop | User allowed it | Leaving them to the pull request CI | — | User |
| 5 | 2026-12-10 | Plan step 3 is split into two substeps (3a: everything before stopping anything; 3b: stop, back up, deploy, failure policy, retry and status) plus a separate substep for the units and installer | Each can be reviewed in one pass | One substep for the whole step 3 | — | Orchestrator |
| 6 | 2026-12-10 | The two GitHub tokens are stored in the Bitwarden project as `GHCR_READ_TOKEN` and `GITHUB_DEPLOYMENTS_TOKEN`; the other secrets keep the names they have in `runtime.env` today | Same names as today means no Compose change; the two token names say what they are for. Compose only reads the variables it references, so the tokens never reach a container | Separate Bitwarden project for the tokens (uses a second of the three free projects) | Rename in Bitwarden and in `happymeal-deploy` | Orchestrator |
| 7 | 2026-12-10 | `test-install.sh` at the root of `deploy/` is rewritten as the test of the new installer and units (iac-4) instead of only deleted; its SSH checks go away | Plan step 3 asks for an installer that checks its tools, and step 5 removes "the SSH checks of the installer tests" | Deleting it and leaving the new installer untested | — | Orchestrator |
| 8 | 2026-12-10 | Worktrees under `C:/Repos/HappyMeal-worktrees/` (`54-be`, `54-iac`, `54-story`), branches `feature/54-simplify-homelab-deployment-be` and `-iac` | Skill default, same folder as the existing `54-plan` worktree | — | `git worktree remove` | Orchestrator |

## Deviations from the plan

Changes to the agreed plan. The plan itself is not edited. This table is the single
record of deviations: the wrap-up copies it into the closing of the plan, so fill it
as deviations appear.

| Plan step | Planned | Done | Reason |
| --- | --- | --- | --- |
| 4 | Update `.workflow/project.json` and the `verify-release` skill if its code needs it | `project.example.json` here; the verifier and skill change in a separate `ai-tools` pull request | The verifier is in another repository (decision 3) |
