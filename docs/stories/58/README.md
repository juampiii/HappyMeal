# 58 · Trace a published recipe across services with OpenTelemetry

**Issue:** [#58](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/58) · the story, its acceptance criteria and its confirmed decisions are in [story.en.md](story.en.md) and in the work item
**Plan date:** 2026-12-17
**Plan status:** Agreed (2026-12-17, in conversation with the owner)
**Story status:** Not started
**Last review:** 2026-12-17
**Origin:** Plan made before the work

## 1. Objective

When a recipe is published, the change leaves the API through the outbox, travels over RabbitMQ and is handled in `MenuPlanning`. Nothing shows that path today, and when a request or a message fails the owner has to read container logs one by one and match them by hand. We want the owner to open one trace in Grafana and see the whole path in order, with durations, and to jump from a failed step to the logs of that same trace and back.

The owner (who also runs the homelab) reaches Grafana through an SSH tunnel, as they already do with the RabbitMQ panel. The API, `MenuPlanning` and the recognizer send traces and logs to an OpenTelemetry Collector that stores them in Tempo and Loki. Only the publication of a recipe and the use of the ingredient recognizer are followed in this story, in a way that lets other flows be added later. Metrics, alerts, keeping every failed trace (#59) and any access for other household members are outside it.

## 2. Context

- **What exists.** The outbox (`Shared/Messaging`, table `OutboxMessages` of the recipe book) stores each integration event with its `CorrelationId`. The publisher sends `correlation_id` and `schema-version`, and the consumer of `MenuPlanning` (it has an inbox, no outbox) logs with the correlation id. There is no trace context anywhere. The API calls the recognizer (Rust, axum, 64 MB limit) over HTTP with Refit. Logs go to the console.
- **Where it runs.** The homelab has 2 cores and 8 GB of RAM and already hosts PostgreSQL, the API, `MenuPlanning`, Caddy, the recognizer and RabbitMQ (512 MB). The deployer ([ADR 0005](../../adr/0005-pull-based-homelab-deployment.md)) accepts only named volumes and `tmpfs` as mounts and refuses `configs` that read a file, and `docker compose up --wait` fails a deployment when a service does not become healthy.
- **Rules from the story.** Only the owner can open traces and logs. They never hold credentials, sign-in tokens or personal data of household members. Only a share of the traces is kept, chosen when a request starts. If the tracing tools are down, the household notices nothing.

### Impact on what is already deployed

- **A new secret is required before the merge.** `compose.testing.yml` will require `GRAFANA_ADMIN_PASSWORD`. The owner creates it in Bitwarden before merging into `develop`. If it is missing, the deployer fails while rendering the Compose file, before stopping anything, and retries at the next check, so nothing goes down; the version is simply not deployed. Step 2 covers it in the deployment guide.
- **One migration on the recipe book database.** Step 4 adds an optional column `TraceParent` to `OutboxMessages`. The migrate container applies it before the API starts, and the API that is running keeps working because the column is optional. Rows that already exist have no value and are published without a trace. `MenuPlanning` has no outbox, so its database does not change.
- **Four new containers, about 1.2 GB.** Collector 128 MB, Tempo 384 MB, Loki 384 MB and Grafana 256 MB. They fit in the 8 GB. Step 2 sets the limits and health checks.
- **Four more images in the publication.** CI builds and publishes them with the other six, and the `develop` tag moves only when all of a commit's images exist. A failure building one of them therefore delays the deployment of everything. Step 1 covers it.
- **A failing stack fails the deployment.** The new services have health checks that count like any other. The API, `MenuPlanning` and the recognizer do not depend on them, so they start anyway; the deployment is reported as failed to GitHub and healthchecks.io and a newer commit deploys normally. Step 2 covers it.
- **The services start sending telemetry.** The API, `MenuPlanning` and the recognizer get the Collector address through settings. Without a reachable Collector the exporters drop their data and the services keep working.
- **Unchanged on purpose.** The frontend is not instrumented, so a trace starts at the API request. `resend-recipes` runs without a trace. No change to Caddy, the backups of story #49 or the RabbitMQ contract other than the new header.

## 3. Starting decisions

Decisions 1 to 9 were confirmed by the owner in conversation on 2026-12-17. The last row groups routine choices that the assistant made inside that approach; they can be adjusted later without changing the steps.

| Decision | Reason | Alternative considered |
| --- | --- | --- |
| The configuration of the Collector, Tempo, Loki and Grafana goes inside four small images (`happymeal-…`), built and published by CI like the other six | The deployer refuses file mounts. Images keep the configuration in repository files, versioned by commit, and the local Compose can build the same ones | Inline `configs` in `compose.testing.yml`: no new images, but the Compose grows by about 150 lines, is hard to test locally and may need changes in the deployer |
| Logs travel by OTLP from each service to the Collector, which sends them to Loki. Console logs and `docker logs` stay as they are | Reading Docker's log files needs a host path mount, which the deployer refuses | Scraping Docker log files |
| A new project `Shared/Observability` with one setup call used by the API and `MenuPlanning`. Production packages (approved): `OpenTelemetry.Extensions.Hosting`, `OpenTelemetry.Exporter.OpenTelemetryProtocol`, `OpenTelemetry.Instrumentation.AspNetCore`, `OpenTelemetry.Instrumentation.Http` and `Npgsql.OpenTelemetry` | One place for service name, exporter and sampling, as `Shared/Messaging` does for messaging. All are open source (Apache-2.0) | Repeating the setup in each service |
| The spans for publishing and consuming are written in `Shared/Messaging`, without a RabbitMQ instrumentation package | The library already owns the publisher and the consumer, so it knows where each attempt starts and fails | A package that instruments the RabbitMQ client |
| The message carries a `traceparent` header (W3C) and the outbox stores it in an optional column `TraceParent`. Handling a message is a child span of the publishing span, in the same trace | Needed so the consumer joins the trace of the publisher, also when the message is handled late or retried. Both changes are additive, so the contract of [ADR 0003](../../adr/0003-reliable-messaging.md) holds. Approved by the owner | A span link instead of a child: it would split a late message into a second trace |
| The recognizer is instrumented with the OpenTelemetry SDK for Rust: it reads `traceparent`, creates its own span, records errors and writes logs with `trace_id`. New production crates: the OpenTelemetry SDK, the OTLP exporter and `tracing` | Shows what the recognizer does inside, apart from the network time, as the work item asks | Leaving it alone: the API already records the call as a client span, but the recognizer would be a black box |
| Grafana listens only on `127.0.0.1` of the server and is opened through an SSH tunnel. One administrator, no sign-up, no anonymous access. Its password is the secret `GRAFANA_ADMIN_PASSWORD` in Bitwarden. The Collector, Tempo and Loki publish no port | The story says only the owner can see traces and logs. It is how the RabbitMQ panel is reached | Publishing it through Caddy with Google sign-in: opens the stack to the internet |
| The four new services have health checks that count in `up --wait`, and nothing else depends on them | A broken stack is reported instead of going unnoticed, and the application still starts | No health checks: a failure never blocks a deployment, but nobody learns the observability stopped |
| Sampling is `parentbased_traceidratio` with the ratio in an environment variable. The value on `testing` is 1.0 | Two people and little traffic: keeping everything costs almost nothing, and a lower ratio would make most published recipes lose their trace. Lowering it is a one-variable change | 0.25: shows the sampling effect and the gap that #59 will fill, but three of four publications would have no trace |
| The local `docker-compose.yml` gets an `observability` profile that builds the same four images and does not start by default | The whole path can be tried before the merge, and a failed deployment has no automatic rollback | The stack only on `testing` |
| Routine choices: retention of 7 days for traces and 14 for logs; the memory limits of section 2; data on named volumes with no backup, as RabbitMQ | The data is disposable and the sizes fit the server | None considered |

### Pending doubts

| Doubt | How it will be resolved | Step that depends on it |
| --- | --- | --- |
| Does the 64 MB limit of the recognizer container hold with the OpenTelemetry SDK? | Measure its memory under the tests of the step. If it does not fit, raise `mem_limit` in the two Compose files; no other step changes | 5 |

## 4. Overview of the steps

| Step | What we will do | Expected result |
| --- | --- | --- |
| 1 · Build and publish the four observability images and run them locally | Images of the Collector, Tempo, Loki and Grafana with their configuration inside, added to the CI workflow and to `publish-images.sh`. An `observability` profile in `docker-compose.yml`. Grafana with Tempo and Loki already linked | `docker compose --profile observability up` leaves Grafana open on `127.0.0.1` with both data sources, and CI publishes the four images |
| 2 · Add the stack to the testing Compose file with its secret | The four services in `compose.testing.yml`, with named volumes, health checks, memory limits, Grafana only on `127.0.0.1` and `GRAFANA_ADMIN_PASSWORD` | The Compose file passes the deployer rules and its tests, and the deployment guide says which secret to create before merging |
| 3 · Instrument the API and `MenuPlanning` with a shared OpenTelemetry setup | `Shared/Observability` with traces for requests, database and outgoing calls, logs by OTLP with `trace_id` and `span_id`, and `parentbased_traceidratio` sampling | Locally, a request to the API is a trace in Tempo and its logs are in Loki, with a jump from one to the other in both directions |
| 4 · Carry the trace through the outbox and RabbitMQ | Column `TraceParent` and its migration in the recipe book, header `traceparent`, publishing and consuming spans in `Shared/Messaging`, errors on the spans and a note in ADR 0003 | Locally, publishing a recipe gives one trace: API, publication of the message and its handling in `MenuPlanning`. A message handled late or retried stays in that trace |
| 5 · Instrument the recognizer so its span joins the request trace | OpenTelemetry SDK for Rust: reads `traceparent`, creates its span, records errors and writes logs with `trace_id`. Measures the memory of the container | Locally, a request that recognizes ingredients shows the recognizer span inside its trace, and a failure shows its error |
| 6 · Verify the trace end to end on testing | The five checks of the plan, after the deployment | Published recipe, recognizer failure, late message, stack down and absence of sensitive data, each verified or with its limit stated |

```mermaid
flowchart TD
    P1["1. Four observability images, run locally"] --> P2["2. Stack in the testing Compose file"]
    P1 --> P3["3. API and MenuPlanning instrumented"]
    P3 --> P4["4. Trace through outbox and RabbitMQ"]
    P3 --> P5["5. Recognizer instrumented"]
    P2 --> P6["6. Verify on testing"]
    P4 --> P6
    P5 --> P6
```

Steps 2, 4 and 5 can advance in parallel once their predecessors are done. Step 6 is after the merge into `develop`.

## 5. Description of the steps

### Step 1 · Build and publish the four observability images and run them locally

**What we want to achieve**

Have the whole stack as code in the repository, buildable by CI and runnable on the owner's computer, so everything after it can be tried before any deployment.

**What we will do**

- Create one folder per component under `Happymeal-BE/deploy/observability/` with its Dockerfile and configuration: Collector (receives OTLP traces and logs, sends traces to Tempo and logs to Loki), Tempo (7 days of retention), Loki (14 days) and Grafana (data sources and the links between a trace and its logs provisioned from files).
- Add the four images to `publish-images.sh` and to the checks of the workflow in `.github/workflows/testing.yml`, including the list that moves the `develop` tag.
- Add an `observability` profile to `docker-compose.yml` that builds those images, publishes OTLP and the Grafana port on `127.0.0.1` only, and does not start by default.

**What you need to understand**

- *OTLP* is the protocol OpenTelemetry uses to send traces and logs. The Collector is the single door that receives it, so the services know one address and the storage can change without touching them.
- *Tempo* stores traces and *Loki* stores logs. Grafana reads both. The link from a log to its trace works because every log line carries `trace_id`.

**How we will check it is finished**

- `docker compose --profile observability up` starts the four containers, they become healthy, and Grafana opens on `127.0.0.1` showing the Tempo and Loki data sources as working.
- Sending a test trace and a test log by OTLP to the Collector makes both appear in Grafana, and the trace links to its log.
- The CI checks build the four images, and `publish-images.sh` and its test treat them like the others.

**If something fails**

Check the container logs of the component first. A rejected configuration usually names the offending line. If CI fails only on the new images, nothing is deployed, because the `develop` tag does not move.

**What this step leaves**

`Happymeal-BE/deploy/observability/` (four folders), the changes to `publish-images.sh`, the workflow and `docker-compose.yml`, and four images in GHCR once merged.

### Step 2 · Add the stack to the testing Compose file with its secret

**What we want to achieve**

Make the deployment on the homelab able to run the stack, without anything else depending on it and without opening it to the network.

**What we will do**

- Add `otel-collector`, `tempo`, `loki` and `grafana` to `Happymeal-BE/deploy/compose.testing.yml` with the images of step 1, named volumes, health checks that count in `up --wait`, the memory limits of section 2 and no published port except Grafana on `127.0.0.1`.
- Require `GRAFANA_ADMIN_PASSWORD` in the Compose file and list it in the secrets table of the deployment guide, with the order to follow: create it in Bitwarden before merging.
- Give the API, `MenuPlanning` and the recognizer the Collector address and the sampling ratio of 1.0 through environment variables, without a `depends_on` on the stack.
- Extend the deployment tests so the rules of the deployer (named volumes only, no file configs) are checked against the new services.

**What you need to understand**

- The deployer checks the rendered Compose file against safety rules before it starts anything. The tests of the repository run the same checks, so a service that would be refused is found in CI instead of on the server.
- Not depending on the stack is what lets the household keep working when it is down.

**How we will check it is finished**

- `docker compose config` renders the file and the deployment tests pass, including the rejection rules.
- No new service publishes a port other than Grafana on `127.0.0.1`.
- The deployment guide names `GRAFANA_ADMIN_PASSWORD`, says it must exist before merging into `develop` and what happens if it does not.

**If something fails**

If the deployer refuses a setting, change the service to use only what the rules accept. Do not weaken the rules of the deployer in this story.

**What this step leaves**

Changes to `compose.testing.yml`, its tests and the deployment guide.

### Step 3 · Instrument the API and `MenuPlanning` with a shared OpenTelemetry setup

**What we want to achieve**

Make every request to the two services a trace, and every log line they write carry the trace it belongs to.

**What we will do**

- Create `Shared/Observability` with one setup call: service name, OTLP exporter, `parentbased_traceidratio` sampling read from environment variables, ASP.NET Core, HTTP client and Npgsql instrumentation, and logging through OTLP with `trace_id` and `span_id`. Add the five approved packages.
- Call it from `RecipeBook` and `MenuPlanning`. The call to the recognizer becomes a client span that sends `traceparent`.
- Keep request headers, cookies and query strings out of the spans, and keep sign-in data out of logs and spans. Review what the existing code logs for email addresses, tokens and credentials.
- Add unit and integration tests that read the spans from an in-memory exporter.

**What you need to understand**

- *Head sampling* decides at the start of a request whether the trace is kept, and every service follows that decision (`parentbased`). That is why a failure may have no trace to open while its error is always in the logs.
- *Instrumentation* is code that creates the spans for you, for example one span per HTTP request or per database command.

**How we will check it is finished**

- Locally, with the profile of step 1, a request to the API appears in Tempo with its HTTP and database spans, and its logs appear in Loki with the same `trace_id`.
- From the trace one jumps to its logs, and from a log to its trace.
- With the Collector stopped, the API and `MenuPlanning` answer requests normally.
- Tests show that spans and logs hold no header, cookie, token or email address.

**If something fails**

Check the exporter address first, then that the sampling variable is not set to 0. If spans appear but logs do not, check that logging by OTLP is registered for the service.

**What this step leaves**

`Shared/Observability`, its tests, the setup calls in both services and the five packages in the central package file.

### Step 4 · Carry the trace through the outbox and RabbitMQ

**What we want to achieve**

Make the publication of a recipe one trace from the API to `MenuPlanning`, including the time the message waited in the outbox and in the queue.

**What we will do**

- Add the optional column `TraceParent` to the outbox model of `Shared/Messaging` and a migration in the recipe book. `EfOutbox` stores the context of the current activity when it adds the event.
- Publish with a header `traceparent`. The dispatcher creates its publishing span as a child of the stored context, and the consumer creates its handling span as a child of the header, one span per message with its attempts inside.
- Record errors and failed attempts on the spans, and keep the same trace for a message that is retried or handled late.
- Add a note to [ADR 0003](../../adr/0003-reliable-messaging.md) with the header and the column.
- Add integration tests with the existing RabbitMQ container: one trace from publisher to handler, a retried message in the same trace, a failing handler recorded as an error, and a message without the header handled without a trace.

**What you need to understand**

- The outbox decouples saving the change from publishing it. The trace context therefore has to be stored with the event, because the request that created it has long finished when the dispatcher publishes.
- `traceparent` is a standard header with the trace id, the parent span and whether the trace is sampled. If it says "not sampled", the later spans are not recorded, which is the head-sampling rule across services.

**How we will check it is finished**

- Locally, publishing a recipe shows one trace in Tempo with the API request, the publication and the handling in `MenuPlanning`, with their durations.
- A message handled after `MenuPlanning` was stopped and started again is in the same trace as its publication.
- A handler that fails shows its error on the span and its logs in Loki.
- The migration applies on an existing database and old rows are published without a trace.

**If something fails**

If the consumer starts a new trace, check that the header arrives (RabbitMQ panel, message properties) and that the dispatcher read the column. A trace that never appears may simply be unsampled: check the ratio first.

**What this step leaves**

The migration and the change in `Shared/Messaging`, the tests, the note in ADR 0003 and the spans named in the deployment guide of step 2.

### Step 5 · Instrument the recognizer so its span joins the request trace

**What we want to achieve**

Show the time the recognizer spends inside and any error it returns, in the trace of the request that called it.

**What we will do**

- Add the OpenTelemetry SDK, the OTLP exporter and `tracing` as production crates of `Happymeal-Recognizer`, and start them only when a Collector address is configured.
- Read `traceparent` from each request, create a span for `/recognize` as a child of it, record errors on the span and write logs with `trace_id` and `span_id`.
- Measure the memory of the container under the tests of the step, and raise the limit in both Compose files if 64 MB is not enough.
- Add Rust tests for the context extraction and for the absence of the header.

**What you need to understand**

- The recognizer does not create the trace. It joins the one the API started, through the `traceparent` header that step 3 sends.
- Starting the telemetry only with an address keeps the service as it was when nothing is configured, for example in its own tests.

**How we will check it is finished**

- Locally, recognizing a list of ingredients through the API shows a trace with the API request, the call, the recognizer span inside it and the logs of both, linked.
- A request the recognizer refuses shows its error on the recognizer span.
- The container stays within its memory limit under the tests, or the limit was raised and the reason is recorded.
- `cargo fmt --check`, `cargo clippy` and `cargo test` pass.

**If something fails**

If the recognizer span appears in a separate trace, check that the API sends `traceparent` (step 3) and that the recognizer reads the header with the same name.

**What this step leaves**

Changes in `Happymeal-Recognizer` (code, `Cargo.toml` and `Cargo.lock`), and the memory result recorded in the closing section.

### Step 6 · Verify the trace end to end on testing

**What we want to achieve**

Show that what worked locally also works in the homelab, with real data and the real deployment.

**What we will do**

After the merge into `develop` and the first automatic deployment, the owner and the assistant do these five checks. The owner does what needs their Google session or their access to the server, and the assistant gives the exact commands and reviews what the owner sees:

1. The owner publishes a recipe and, in Grafana through the tunnel, opens its trace: API, publication of the message and handling in `MenuPlanning` as one trace with durations.
2. The recognizer container is stopped and an ingredient is recognized: the trace of that request shows the error and its logs.
3. `menuplanning` is stopped, a recipe is published and `menuplanning` is started again: the late handling appears in the same trace as the publication.
4. The Collector is stopped and recipes and the weekly menu are used as usual: everything works.
5. Logs and traces are searched for email addresses, tokens and credentials: there are none.

**What you need to understand**

- Verification on `testing` is the only place where the deployer, the secrets and the real sign-in take part. It is what the earlier steps cannot show.

**How we will check it is finished**

- Each of the five checks has its result recorded, or its limit if it could not be done. Checks that need the owner's session are reported as owner-reported.

**If something fails**

A trace that does not appear may be a sampling or exporter problem: check the Collector logs and the address the services use. If the deployment itself failed, follow the recovery steps of the deployment guide.

**What this step leaves**

The evidence of the checks in the closing section, and the operating notes that go to the guides when the story is documented.

## 6. Closing of the story

Pending. The original plan is kept in the sections above.

### Final result

[What we achieved and how it is used. Closing date or date of the review of a partial result.]

### Changes with respect to the original plan

| Step | Planned | Done | Reason |
| --- | --- | --- | --- |
| [Identifier] | [Initial plan] | [Actual result] | [What caused the change] |

### Validation performed

- [Check, result and link to the evidence. State what was not verified.]

### Pending work and limitations

- [Pending work, known limitation or future issue; or state that there is none.]

## 7. Final technical reference

Pending. It is completed at the closing: files, settings and secret names (never their values), services, logs and links to the current guides.

## 8. Keywords

OpenTelemetry, tracing, distributed tracing, OTLP, Collector, Tempo, Loki, Grafana, outbox, RabbitMQ, `traceparent`, head sampling, observability, homelab, recognizer.
