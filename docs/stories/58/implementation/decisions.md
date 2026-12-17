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
| 8 | 2026-12-17 | rec-1: telemetry start-up errors are printed to stderr and the service starts without telemetry; it never exits because of telemetry | The contract says the service keeps working whatever happens to the observability stack | Fail the start-up | Return the error from `run_service` in `src/main.rs` | Implementer (rec-1) |
| 9 | 2026-12-17 | rec-1: logs are also exported through the `tracing` bridge, with a fixed INFO level and a console layer, only when telemetry is on. `println!` calls stay | Avoids the env-filter feature and a loop from the exporters own logs | `EnvFilter` and `RUST_LOG` | Change the filter in `src/telemetry.rs` | Implementer (rec-1) |
| 10 | 2026-12-17 | rec-1: OTLP exporters use the blocking `reqwest` client (no TLS, no tonic), so telemetry starts and stops outside the tokio runtime | Keeps the binary small for the 64 MB container; the contract uses plain `http://` | `hyper-client` or an async batch processor | Change the `opentelemetry-otlp` features and the start-up in `main.rs` | Implementer (rec-1) |
| 11 | 2026-12-17 | rec-1: `extract_trace_context` has its own small header reader instead of the `opentelemetry-http` crate | One direct dependency fewer; the result is independent of the current context | Add `opentelemetry-http` | Swap `HeaderReader` for `HeaderExtractor` | Implementer (rec-1) |
| 12 | 2026-12-17 | iac scope widened to `Happymeal-BE/.env.example` and `Happymeal-BE/README.md` | The reviewer found `GRAFANA_ADMIN_PASSWORD` undocumented for the local profile; both files are documentation of the same change | Leave it for the documentation step | Revert the scope | Orchestrator |
| 13 | 2026-12-17 | iac-1: versions Collector 0.167.0, Tempo 2.10.11 (stays on 2.x), Loki 3.7.11, Grafana 13.3.3; the first three are the upstream static binary copied onto `alpine:3.25.1` and run as uid 10001 so `wget` health checks work | Upstream images have no shell or `wget`; Tempo 3.x changed its architecture | Tempo 3.x, upstream images without health checks | Change the `FROM` lines | Implementer (iac-1) |
| 14 | 2026-12-17 | iac-1: in the local Compose file `GRAFANA_ADMIN_PASSWORD` is `${GRAFANA_ADMIN_PASSWORD:-}`; the Grafana entrypoint refuses an empty value and resets the admin password at every start | `:?` would break `docker compose up` without the profile (the whole file is interpolated); the reset keeps a rotated secret effective | `:?`, no reset | Make the variable required and delete the reset block | Implementer (iac-1) |
| 15 | 2026-12-17 | iac-1: batching in the exporters (`sending_queue.batch`); trace-to-logs query `{${__tags}} \| trace_id="${__span.traceId}"` because Loki keeps `trace_id` as structured metadata; `.gitattributes` with LF in `deploy/observability` | `batch` processor is deprecated in 0.167.0; a line filter would find nothing; CRLF would break `entrypoint.sh` | `batch` processor, `filterByTraceID` | Edit the config files | Implementer (iac-1) |
| 16 | 2026-12-17 | Memory limit of Grafana on `testing` provisional 512 MB instead of 256 MB (queued for the owner, see state.json) | Measured 440 MiB at start-up, above the plan limit | 256 MB | Change `mem_limit` in `compose.testing.yml` | Orchestrator (pending the owner) |

## Deviations from the plan

Changes to the agreed plan. The plan itself is not edited. This table is the single
record of deviations: the wrap-up copies it into the closing of the plan, so fill it
as deviations appear.

| Plan step | Planned | Done | Reason |
| --- | --- | --- | --- |
| 1, 2 | Grafana limit 256 MB | 512 MB (provisional, owner to confirm) | Grafana 13.3.3 measured 440 MiB at start-up |
