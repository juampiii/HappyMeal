# Operational requirements · 60 · Improve failure handling in the RabbitMQ consumer

## How the repository deploys today

Merging into `develop` publishes the images and the server of `testing` pulls and deploys them
([ADR 0005](../../../adr/0005-pull-based-homelab-deployment.md), `Happymeal-BE/deploy/README.md`).
The result is reported as a GitHub deployment of the `testing` environment.

## Requirements

No new settings, secrets, installed files, migrations, queues, exchanges, ports or jobs.

| # | Requirement | Applies to | Who | When | How to check |
| --- | --- | --- | --- | --- | --- |
| 1 | MenuPlanning consumes its queues again | `testing` | User | After merge | In the RabbitMQ panel (SSH tunnel, `messaging.md`), `menuplanning.recipe-published` and `menuplanning.recipe-hidden` have at least 1 consumer |

## Impact on the current deployment

| Behavior that changes | Effect on the existing deployment | Mitigation |
| --- | --- | --- |
| A message without the `type` property goes to `.failed` | None expected: the publisher of the project always sets it | Accepted in the plan |
| An unreachable database (a wrong password included) makes the consumer wait with no limit | Messages build up in *Ready*, one warning in the log | Accepted in the plan; documented in `messaging.md` |

Messages already in `.failed` are not touched.

## Recovery

A failed deployment is handled as for any release; see `Happymeal-BE/deploy/README.md`.
