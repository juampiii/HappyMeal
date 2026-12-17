# Decisions · 58 · Trace a published recipe across services with OpenTelemetry

Decisions taken during implementation. Taken alone means the orchestrator decided under
the escalation policy. Add a row before acting on the decision. The decisions of the agreed plan
(`README.md`, section 3) are not repeated here.

| # | Date | Decision | Why | Alternative discarded | How to undo | Taken by |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 2026-12-17 | Three roles in one repository: `iac`, `be` and `rec` (the Rust recognizer is a second `backend` role with its own scope). Mode `parallel` | The scopes do not overlap and the contract is settings plus one standard header | Sequential: iac, be, rec | Merge the role branches in order | User |
| 2 | 2026-12-17 | OTLP over HTTP/protobuf on port 4318 for the three services; no gRPC | Lighter in the 64 MB recognizer and one protocol everywhere. Contract in `contract.md` | gRPC on 4317 | Change the endpoint and protocol variables and the Collector receiver | User |
| 3 | 2026-12-17 | Grafana listens on `127.0.0.1:3300` on the server and `127.0.0.1:3000` in the local profile | 3300 is unlikely to collide with another service of the homelab | 3000 on the server | Change the published port in `compose.testing.yml` | User |
| 4 | 2026-12-17 | Permissions: commits, push, pull requests and local integration tests allowed; cleanup `local-auto` | Outbox and RabbitMQ can only be tested that way | Ask before each integration run | n/a | User |
| 5 | 2026-12-17 | Rust checks of `rec` (`cargo fmt`, `clippy`, `test`, `build`) run in a `rust:1.100.1` container with the worktree mounted. Nothing is installed on the owner's computer | Same compiler as `rust-toolchain.toml` and the Dockerfile; the recognizer README already allows Docker. Easy to undo | Install rustup | Install Rust and run `cargo` directly | Orchestrator |
| 6 | 2026-12-17 | Each worktree gets a local, git-ignored `Happymeal-BE/.env` made from `.env.example` with generated test values (never real secrets, never committed) | `docker compose` refuses to render the file without them, also for the local profile | Ask the owner for real values | Delete the `.env` files | Orchestrator |
| 7 | 2026-12-17 | Image names `happymeal-otel-collector`, `-tempo`, `-loki`, `-grafana`; volumes `happymeal-tempo-data`, `-loki-data`, `-grafana-data` | Same prefix as the other six images, so `iac` and the publication script treat them alike | None | Rename in the Compose files, the scripts and the workflow | Orchestrator |

## Deviations from the plan

Changes to the agreed plan. The plan itself is not edited. This table is the single
record of deviations: the wrap-up copies it into the closing of the plan, so fill it
as deviations appear.

| Plan step | Planned | Done | Reason |
| --- | --- | --- | --- |
| (none yet) | | | |
