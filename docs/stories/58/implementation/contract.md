# Contract between roles · 58 · Trace a published recipe across services with OpenTelemetry

Approved by the owner at intake (2026-12-17). Roles: `iac` (stack and Compose), `be` (C# services and
`Shared`) and `rec` (Rust recognizer). It is not an HTTP API: it is the settings, names and headers the
three roles must agree on so that they can work in parallel.

## Transport

- OTLP over HTTP/protobuf. Every service sends traces and logs to `http://otel-collector:4318`.
- Variables, the same in `compose.testing.yml` and in the `observability` profile of `docker-compose.yml`:

| Variable | Value |
| --- | --- |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | `http://otel-collector:4318` |
| `OTEL_EXPORTER_OTLP_PROTOCOL` | `http/protobuf` |
| `OTEL_TRACES_SAMPLER` | `parentbased_traceidratio` |
| `OTEL_TRACES_SAMPLER_ARG` | `1.0` on `testing` (a variable, so it can be lowered) |
| `OTEL_SERVICE_NAME` | `happymeal-recipebook`, `happymeal-menuplanning` or `happymeal-recognizer` |

- Local profile exception (decision 21): in `Happymeal-BE/docker-compose.yml` the endpoint is `${OTEL_EXPORTER_OTLP_ENDPOINT:-}`, empty by default, so a plain `docker compose up` exports nothing; the owner sets `http://otel-collector:4318` in `.env` to see traces. `compose.testing.yml` always sets it.
- A service registers no exporter when `OTEL_EXPORTER_OTLP_ENDPOINT` is not set (`dotnet run`, unit tests
  and `cargo test` behave as before). If the Collector is down, exporters drop their data and the service
  keeps working. Nothing depends on the stack (`depends_on`).
- `iac` sets the variables for the three services; `be` and `rec` only read them. No role hard-codes an address.

## Trace context

- W3C header `traceparent` (and `tracestate` when present) on the HTTP call from the API to the recognizer
  and as an AMQP header `traceparent` on every integration message. The `schema-version` and
  `correlation_id` headers do not change ([ADR 0003](../../../adr/0003-reliable-messaging.md)).
- Head sampling: `parentbased_traceidratio`. A `traceparent` that says "not sampled" is respected by all roles.
- A message without `traceparent` (rows that existed before the migration, `resend-recipes`) is published and
  handled without a trace and without an error.
- The recipe book outbox stores the context in an optional column `TraceParent` of `OutboxMessages` (`be` owns
  it). Handling a message is a child span of the publishing span, also when it is late or retried.

## Logs

- Services keep writing to the console. They also send logs by OTLP, with the trace context in the native
  `TraceId` and `SpanId` fields of the log record and `service.name` as a resource attribute.
- Loki receives them through its OTLP endpoint, which keeps `trace_id` and `span_id` as structured metadata.
  `iac` provisions the Grafana links in both directions (trace to logs by `service.name` and `trace_id`; log to
  trace by `trace_id`).

## Content rules (all roles)

- No request or response headers, cookies, query strings, bodies, tokens, credentials or email addresses in
  spans, span events or logs. Allowed: route templates, status codes, message types, ids that are not personal.
- Errors go on the span with status `Error` and the exception type and message; the message must not carry
  personal data.

## Names `iac` creates and other roles may rely on

| Thing | Name |
| --- | --- |
| Compose services | `otel-collector`, `tempo`, `loki`, `grafana` |
| Images | `ghcr.io/juampiii/happymeal-otel-collector`, `-tempo`, `-loki`, `-grafana` (tag `sha-<commit>`, then `develop`) |
| Named volumes | `happymeal-tempo-data`, `happymeal-loki-data`, `happymeal-grafana-data` |
| Grafana, local profile | `127.0.0.1:3000` |
| Grafana, `testing` | `127.0.0.1:3300` (owner decision, 2026-12-17) |
| OTLP, local profile | `127.0.0.1:4318` (for `dotnet run` and `cargo run` on the owner's computer) |
| Local profile | `observability` (does not start by default) |
| Secret | `GRAFANA_ADMIN_PASSWORD` |
