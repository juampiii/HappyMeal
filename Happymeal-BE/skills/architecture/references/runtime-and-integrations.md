# Runtime and Integrations

## API Startup

`src/Happymeal.API/Program.cs`:

```text
WebApplication.CreateBuilder
  -> AddApiServices             controllers, ProblemDetails, OpenAPI, ICurrentUser (HttpCurrentUser)
  -> AddApplicationServices     command/query handlers, ISender, domain event handlers
  -> AddInfrastructure          DbContext + AuditableInterceptor, repositories, UnitOfWork, outbox, message publisher, health checks
  -> Build
  -> resend-recipes argument: RecipeResender, then exit (nothing below runs)
  -> MigrateAsync (Development only)
  -> UseApiServices             exception handler, status code pages, OpenAPI + Scalar (Development), HTTPS redirect (non-Development), /health, controllers
  -> Run
```

There is no Aspire, no ServiceDefaults and no MigrationService. Logging is the default ASP.NET Core logging. Authentication is JWT bearer. The API signs access tokens with ES256 using `Authentication:Jwt:PrivateKey` (EC P-256, PKCS#8 DER, base64) and accepts no other algorithm; outside the `Testing` environment it does not start without a valid key. The anonymous `/.well-known/openid-configuration` and `/.well-known/jwks.json` publish the public key, so other services can check sessions without being able to create them. Caddy forwards only `/api/*`, so they are not public.

## Local Development

1. Copy `.env.example` to `.env` and set `POSTGRES_PASSWORD`, `HAPPYMEAL_TAG` and the access settings, including `JWT_PRIVATE_KEY` (see the [backend README](../../../README.md#access-settings)).
2. `docker compose up -d --build` starts PostgreSQL 18, runs the one-shot `migrate` service, then starts the API at `http://localhost:8080`. PostgreSQL is also published on `localhost:5432` (container `happymeal-postgres`, database `happymeal`, named volume `happymeal-postgres-data`).
3. To use the local SDK instead, start only `docker compose up -d postgres`, set `ConnectionStrings__Happymeal` for `Host=localhost` with the password from `.env`, and run `dotnet run --project src/Happymeal.API`. The .NET process does not load `.env`. In Development it applies pending migrations at startup.
4. Scalar UI: `/scalar/v1`. OpenAPI document: `/openapi/v1.json`. Both are Development-only. Health: `/health` (includes a DbContext check). The container uses Production by default; check `/health` and `/api/recipes` there.

Compose reads the database password from `.env`; the password in `appsettings.Development.json` is only a local fallback and may differ. `appsettings.json` keeps the connection string empty. Other environments must provide `ConnectionStrings__Happymeal`. Startup fails fast when it is missing.

`docker-compose.prod.yml` is a standalone deployment file, used with `docker compose -f docker-compose.prod.yml ...`. It loads prebuilt API and migration images with the same `HAPPYMEAL_TAG`, publishes only the API on port 8091, and keeps PostgreSQL internal. The [deployment guide](../../../docs/learning/02-docker-compose-build-and-deploy.md) covers building, transferring both images, verifying and rolling back.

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
dotnet ef migrations add <Name> --project src/Happymeal.Infrastructure --startup-project src/Happymeal.Infrastructure --output-dir Database/Migrations
```

`DesignTimeHappymealDbContext` supplies the design-time context, so the API is not needed as startup project.

- Outside Development the API does not migrate at startup. Both Compose files run a separate `migrate` service from `happymeal-migrate:<tag>`. The Dockerfile bundles EF migrations into a self-contained `linux-x64` executable. Compose waits for healthy PostgreSQL, runs the bundle with `--connection`, then starts the API only after `migrate` exits successfully (`service_completed_successfully`). A failed migration blocks API startup. EF tracks applied migrations, so rerunning the same bundle skips them. Build and transfer the migration image with every API release, using the same tag.

## Outbox Dispatcher

`Outbox/OutboxDispatcher` is a `BackgroundService` that polls `Happymeal.OutboxMessages` on a `PeriodicTimer`:

- It claims a batch with one SQL statement: `UPDATE ... WHERE "Id" IN (SELECT ... FOR UPDATE SKIP LOCKED) RETURNING`. It stamps `ClaimedAt` and returns the rows. Several API instances can run without handing the same message to two workers. A partial index on `OccurredOn` (`WHERE "ProcessedOn" IS NULL`) keeps the poll cheap.
- For each message it resolves the event type from `Happymeal.Domain`, checks `IDomainEventHandlerCatalog`, deserializes the payload and calls `IDomainEventDispatcher.DispatchAsync` in a new DI scope.
- Messages never claimed are claimed first, then the ones claimed longest ago, and then by `OccurredOn`, so a backlog of waiting messages does not hold back new ones. A batch is processed in `OccurredOn` order, but delivery order is not preserved across batches.
- Success sets `ProcessedOn`. Failure increments `Attempts` and stores `Error`. When `Attempts` reaches `MaxAttempts` the message is dead-lettered (`DeadLetteredOn` is set) and leaves the poll.
- A result of type `ErrorType.Unavailable` (for example, the broker is down) is not an attempt: the message stays pending with its `Error` and is retried after `ClaimTimeout`, with no limit. The other messages of the same event type in that batch are not tried; they come back first.
- A message that can never be delivered (error code `OutboxErrorCodes.Undeliverable`) is dead-lettered at once, with the reason in `Error`.
- A `ClaimedAt` older than `ClaimTimeout` makes an unfinished message eligible again. Delivery is at least once.

`OutboxOptions` (section `Outbox`, validated on start): `PollInterval` (default 2 s), `BatchSize` (20), `MaxAttempts` (5), `ClaimTimeout` (1 min).

The raw SQL uses the quoted PostgreSQL name `"Happymeal"."OutboxMessages"`. Update it if the schema or provider changes.

## Messaging (RabbitMQ)

Events leave the service through the outbox. `IntegrationEvents/PublishRecipeChangedDomainEventHandler` handles the recipe events, reads the current recipe (all households, in one repeatable read transaction) and publishes `recipe.changed` (`Happymeal.Contracts.RecipeChangedIntegrationEvent`) with `IMessagePublisher` from `Happymeal.Messaging`. The message id is the outbox message id.

- A temporary publish failure becomes `ErrorType.Unavailable`, so the change waits in the outbox.
- A permanent failure (body over the size limit) or a recipe that no longer exists is `Undeliverable`.
- `MessagingOptions` (section `Messaging`): `Host`, `Port` (default 5672), `Username`, `Password`. Without `Host` the API starts and answers as usual and changes stay pending. The health check does not include the broker.

A new integration event needs a record in `Happymeal.Contracts` that implements `IIntegrationEvent` (only such types can be published or consumed) and an outbox handler in Infrastructure that publishes it. Do not use MassTransit or another messaging package.

### Resend command

`dotnet Happymeal.API.dll resend-recipes` (in Compose, `docker compose ... run --rm --no-deps api resend-recipes`) gives a consumer every recipe again, for example one added later. Run it after the consumer has started, because its queue does not exist before. `IntegrationEvents/RecipeResender` adds one `RecipeResendRequestedDomainEvent` outbox message per recipe, hidden ones included, and the process exits without starting the host. The running API publishes them. Recipes and their change counter stay as they are.

## OpenAPI

`Microsoft.AspNetCore.OpenApi` generates the document. `Scalar.AspNetCore` serves the UI. Both are mapped only in Development. Describe responses with `[ProducesResponseType<T>(status)]`, and use `ProblemDetails`/`ValidationProblemDetails` as the error types. Routes are not versioned.

## Health Checks

`/health` runs the registered checks. Infrastructure adds `AddDbContextCheck<HappymealDbContext>()`.
