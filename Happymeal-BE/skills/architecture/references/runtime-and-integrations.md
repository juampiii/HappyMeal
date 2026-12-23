# Runtime and Integrations

## API Startup

`RecipeBook/src/API/Program.cs`:

```text
WebApplication.CreateBuilder
  -> AddApiServices             controllers, ProblemDetails, OpenAPI, ICurrentUser (HttpCurrentUser)
  -> AddApplicationServices     command/query handlers, ISender, domain event handlers
  -> AddInfrastructure          DbContext + AuditableInterceptor, repositories, UnitOfWork, outbox dispatcher, message publisher, health checks
  -> Build
  -> resend-recipes argument: RecipeResender, then exit (nothing below runs)
  -> MigrateAsync (Development only)
  -> UseApiServices             correlation log scope, exception handler, status code pages, OpenAPI + Scalar (Development), HTTPS redirect (non-Development), /health, controllers
  -> Run
```

There is no Aspire, no ServiceDefaults and no MigrationService. Logging is the default ASP.NET Core logging, with scopes included in the console (`Logging:Console:IncludeScopes`). Authentication is JWT bearer. The API signs access tokens with ES256 using `Authentication:Jwt:PrivateKey` (EC P-256, PKCS#8 DER, base64) and accepts no other algorithm; outside the `Testing` environment it does not start without a valid key. The anonymous `/.well-known/openid-configuration` and `/.well-known/jwks.json` publish the public key, so other services can check sessions without being able to create them. Caddy forwards only `/api/*`, so they are not public.

## Local Development

1. Copy `.env.example` to `.env` and set `POSTGRES_PASSWORD`, `HAPPYMEAL_TAG` and the access settings, including `JWT_PRIVATE_KEY` (see the [backend README](../../../README.md#access-settings)).
2. `docker compose up -d --build` starts PostgreSQL 18, runs the one-shot `migrate` service, then starts the API at `http://localhost:8080`. PostgreSQL is also published on `localhost:5432` (container `happymeal-postgres`, database `happymeal`, named volume `happymeal-postgres-data`).
3. To use the local SDK instead, start only `docker compose up -d postgres`, set `ConnectionStrings__Happymeal` for `Host=localhost` with the password from `.env`, and run `dotnet run --project RecipeBook/src/API`. The .NET process does not load `.env`. In Development it applies pending migrations at startup.
4. Scalar UI: `/scalar/v1`. OpenAPI document: `/openapi/v1.json`. Both are Development-only. Health: `/health` (includes a DbContext check). The container uses Production by default; check `/health` and `/api/recipes` there.

Compose reads the database password from `.env`; the password in `appsettings.Development.json` is only a local fallback and may differ. `appsettings.json` keeps the connection string empty. Other environments must provide `ConnectionStrings__Happymeal`. Startup fails fast when it is missing.

`deploy/compose.testing.yml` is the only deployment file. The server's pull deployer runs it with project name `happymeal`, the GHCR images of one commit (`HAPPYMEAL_TAG=sha-<commit>`) and the secrets of a Bitwarden project, and starts it with `docker compose up --wait`, so every long-running service needs a health check and one-shot jobs (migrations, menu database creation) gate the services that depend on them. Only the web container publishes public ports (80 and 443); the API, the menu service and the RabbitMQ panel listen on the server's loopback, and PostgreSQL stays internal. The deployer refuses Compose settings that reach the host (host paths, the Docker socket, `privileged`, host namespaces and more): see the [deployment guide](../../../deploy/README.md#rules-for-the-compose-file).

## Database and Migrations

- EF Core 10 with PostgreSQL (`Npgsql.EntityFrameworkCore.PostgreSQL`). `HappymealDbContext` has default schema `Happymeal` and applies `IEntityTypeConfiguration<>` classes from the Infrastructure assembly. Table and column names keep the EF PascalCase names, so raw SQL must quote them (`"Happymeal"."Recipes"`).
- `AddDbContext<HappymealDbContext>` is scoped, with retries on (`EnableRetryOnFailure`) and the `AuditableInterceptor`. The outbox dispatcher creates its own scope per batch.
- `OnModelCreating` configures the audit columns of every `IAuditable` entity (`CreatedBy` required, both user columns max `IAuditable.UserMaxLength`).
- Recipe names use the `happymeal_recipe_name` ICU collation (`und-u-ks-level1`,
  non-deterministic) and a partial unique index on `(HouseholdId, Name)` for visible recipes
  (`IsHidden = FALSE`), so names are unique per household. Hidden recipes release their name. Trim names in Domain and compare
  them directly in SQL; there is no derived name key. PostgreSQL 18 supports `LIKE`
  with this collation, but not `ILIKE`. Other text columns retain their own collation.
- The migration role needs `CREATE` on `public` for the recipe collation (the
  database owner has this in the current Docker setup). A runtime-only role does
  not need that permission when migrations are executed separately.
- `timestamptz` columns only accept `DateTimeOffset` values with a UTC offset. Always take time from `TimeProvider.GetUtcNow()`.

## Audit Fields

`Database/Interceptors/AuditableInterceptor` is a `SaveChangesInterceptor`. On every save it sets `CreatedOn`/`CreatedBy` for added `IAuditable` entities and `ModifiedOn`/`ModifiedBy` for modified ones. Time comes from `TimeProvider`; the user comes from `ICurrentUser`.

`ICurrentUser` (Application) is implemented by `HttpCurrentUser` (API). It returns the `NameIdentifier` or `sub` claim, `"anonymous"` for a request without a user, and `"system"` outside a request (for example the outbox dispatcher).

Because it is an interceptor, every save is stamped, including `SeedAsync` in integration tests. Deleted entities are not stamped.
- Migrations live in `Database/Migrations`. Use the local tool from the `Happymeal-BE` folder:

```bash
dotnet tool restore
dotnet ef migrations add <Name> --project RecipeBook/src/Infrastructure --startup-project RecipeBook/src/Infrastructure --output-dir Database/Migrations
```

`DesignTimeHappymealDbContext` supplies the design-time context, so the API is not needed as startup project.

- Outside Development the API does not migrate at startup. Both Compose files run a separate `migrate` service from `happymeal-migrate:<tag>`. `RecipeBook/Dockerfile` (build context `Happymeal-BE`) bundles EF migrations into a self-contained `linux-x64` executable. Compose waits for healthy PostgreSQL, runs the bundle with `--connection`, then starts the API only after `migrate` exits successfully (`service_completed_successfully`). A failed migration blocks API startup. EF tracks applied migrations, so rerunning the same bundle skips them. Build and transfer the migration image with every API release, using the same tag.

## Outbox

`Happymeal.Messaging` owns the outbox, so any service gets the same behavior. A service uses it in three places:

- `modelBuilder.AddOutbox()` adds the `OutboxMessages` table to the default schema of its context.
- `IOutbox<TDbContext>.Add(integrationEvent, occurredOn)` adds an `IIntegrationEvent` to the context of the current scope without saving. The next save stores it with the change that caused it. A row holds the message type, the schema version, the JSON as it will be sent and the correlation id of the scope.
- `services.AddOutboxDispatcher<TDbContext>(configuration)` registers `IOutbox<TDbContext>` and publishes the rows in the background.

The dispatcher polls on a `PeriodicTimer`:

- It claims a batch with one SQL statement: `UPDATE ... WHERE "Id" IN (SELECT ... FOR UPDATE SKIP LOCKED) RETURNING`. It stamps `ClaimedAt` and returns the rows. Several API instances can run without handing the same message to two workers. A partial index on `OccurredOn` (`WHERE "ProcessedOn" IS NULL`) keeps the poll cheap. Table and column names come from the EF model; the statement is PostgreSQL.
- It publishes the stored JSON as it is, without rebuilding the event class. The `message_id` is the row id.
- Messages never claimed are claimed first, then the ones claimed longest ago, and then by `OccurredOn`, so a backlog of waiting messages does not hold back new ones. A batch is published in `OccurredOn` order, but delivery order is not preserved across batches.
- Success sets `ProcessedOn`.
- A temporary failure (broker down or not configured) is not an attempt: the message stays pending with its `Error` and is retried after `ClaimTimeout`, with no limit. The other messages of the same type in that batch are not tried; they come back first.
- A message that can never be sent (body over the size limit, or a row without a schema version) is set aside at once (`DeadLetteredOn`), with the reason in `Error`.
- An unexpected exception increments `Attempts`. When it reaches `MaxAttempts` the message is set aside.
- A `ClaimedAt` older than `ClaimTimeout` makes an unfinished message eligible again. Delivery is at least once.

`OutboxOptions` (section `Outbox`, validated on start): `PollInterval` (default 2 s), `BatchSize` (20), `MaxAttempts` (5), `ClaimTimeout` (1 min).

## Correlation

One action keeps one correlation id across services. `Happymeal.Messaging.Correlation.ICorrelationContext` is scoped and the outbox reads it, so no code passes the id by hand:

- Each scope starts with a new id: one per HTTP request and one per `resend-recipes` run.
- The consumer gives the scope of a message the `correlation_id` of that message, so what its handler queues inherits it. Only the library can set it.
- Logs carry it as the scope `CorrelationId:<id>` (`logger.BeginCorrelationScope`), added by `API/Middleware/CorrelationLogScopeMiddleware` for requests, by the resender, by the dispatcher for each outbox message and by the consumer for each delivery. A service sees the scope only if its log provider includes scopes; the dispatcher and consumer messages also name the id in their text.

A request does not take an id from the client and does not return it. There is no causation id.

## Messaging (RabbitMQ)

Only integration events leave the service, and only through the outbox. `IntegrationEvents/QueueRecipeIntegrationEventDomainEventHandler` handles the publication and hiding domain events inside the transaction of the change. It adds `recipe.published` (`Happymeal.Contracts.RecipePublishedIntegrationEvent`) when a recipe is published, and `recipe.hidden` (`RecipeHiddenIntegrationEvent`) when a published recipe is hidden, built from the aggregate as it is about to be saved. Drafts are never sent. The `version` of both messages is the change counter: order is not guaranteed, so a consumer keeps the highest one applied of either message for each recipe and ignores only a strictly lower one.

- `MessagingOptions` (section `Messaging`): `Host`, `Port` (default 5672), `Username`, `Password`. Without `Host` the API starts and answers as usual and publications and hidings stay pending. The health check does not include the broker.
- Consumers also read `RetryBaseDelay` (default 2 s, at most 20 s) and `HandlerTimeout` (default 30 s, more than 0 and at most 3 min), and a value out of range stops the host from starting. The limit applies to each attempt: it cancels the token of the handler, rolls back the effect and the inbox entry and counts as a failure. A handler must pass the token on, because one that ignores it is not interrupted. A failure while the consumer database cannot be reached uses no retry, and an unreadable message is not retried: see [ADR 0003](../../../../docs/adr/0003-reliable-messaging.md#failures-of-a-message).

A new integration event needs a record in `Happymeal.Contracts` that implements `IIntegrationEvent` (only such types can be queued, published or consumed) and a domain event handler that adds it to the outbox. Do not use MassTransit or another messaging package.

### Resend command

`dotnet Happymeal.API.dll resend-recipes` (in Compose, `docker compose ... run --rm --no-deps api resend-recipes`) gives a consumer every published recipe again, for example one added later. Run it after the consumer has started, because its queue does not exist before. `IntegrationEvents/RecipeResender` reads the published recipes in one repeatable read transaction, adds to the outbox one `recipe.published` for each visible one and one `recipe.hidden` for each hidden one, skips drafts, and the process exits without starting the host. The running API publishes them. Recipes and their change counter stay as they are.

## OpenAPI

`Microsoft.AspNetCore.OpenApi` generates the document. `Scalar.AspNetCore` serves the UI. Both are mapped only in Development. Describe responses with `[ProducesResponseType<T>(status)]`, and use `ProblemDetails`/`ValidationProblemDetails` as the error types. Routes are not versioned.

## Health Checks

`/health` runs the registered checks. Infrastructure adds `AddDbContextCheck<HappymealDbContext>()`.
