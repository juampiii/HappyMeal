# Technical decisions

## Initial management decisions — 2026-11-25

| Topic | Decision |
|---|---|
| Organization | Reuse juampidev |
| Project | HappyMeal, private |
| Initial access | Existing owner only |
| Process | Agile: Features, User Stories, Tasks and Bugs |
| Planning | Continuous Kanban, no sprint planning |
| Board | To do → In progress → In review → Done |
| Bugs | Managed alongside requirements |
| New work | Azure Boards |
| Existing GitHub issues | No migration |
| Source control and CI/CD | GitHub and GitHub Actions |
| Wiki | Start from scratch, in English |
| Service areas | Add when service boundaries are defined |
| Paid services | Require explicit owner confirmation |

## Future decision template

Record the date, context, decision, alternatives, consequences and related work items. Add a separate page when a decision needs more detail.

## Architecture decision records

- [ADR 0001 · Scheduled database backups](/Technical-decisions/0001-database-backups)
- [ADR 0002 · Ingredient recognizer service](/Technical-decisions/0002-ingredient-recognizer)
- [ADR 0003 · Reliable messaging over RabbitMQ](/Technical-decisions/0003-reliable-messaging)
- [ADR 0004 · MenuPlanning as a separate service](/Technical-decisions/0004-menu-planning-service)
- [ADR 0005 · Pull-based deployment to the homelab](/Technical-decisions/0005-pull-based-homelab-deployment)
