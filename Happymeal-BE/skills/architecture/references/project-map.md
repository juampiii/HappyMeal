# Project Map

Happymeal-BE is a .NET 10 (C# 14) solution with a pragmatic Clean Architecture.

## Solution Layout

```text
Happymeal.slnx
├── Shared/
│   ├── Common                    Happymeal.Common: shared building blocks
│   ├── Contracts                 Happymeal.Contracts: messages shared between services
│   └── Messaging                 Happymeal.Messaging: reliable messaging over RabbitMQ
├── RecipeBook/
│   ├── Dockerfile                api and migrate images (build context: Happymeal-BE)
│   ├── src/
│   │   ├── Domain                Happymeal.Domain
│   │   ├── Application           Happymeal.Application
│   │   ├── Infrastructure        Happymeal.Infrastructure
│   │   └── API                   Happymeal.API
│   └── tests/
│       ├── Unit                  Happymeal.UnitTests
│       └── Integration           Happymeal.IntegrationTests
├── docker-compose.yml            local PostgreSQL
├── global.json                   SDK 10.0.400+, Microsoft.Testing.Platform runner
└── .config/dotnet-tools.json     dotnet-ef
```

Project files, namespaces and assembly names use the `Happymeal.*` convention; folders are short because `Shared/` and the service folder give the context.

## Project Responsibilities

- `Happymeal.Common`: small shared building blocks with no business meaning. `Results/Result`, `Result<T>`, `Error`, `ErrorType` (the single result type for every layer), `Validation/IValidatable`, `ValidationFailure` and `ToValidationError()`, `DomainEvents/IDomainEvent`, `IDomainEventHandler<TDomainEvent>`, `IDomainEventDispatcher` + `DomainEventDispatcher`, the `AddDomainEventHandlers(assembly)` DI scanner, and `IntegrationEvents/IIntegrationEvent` (an event that leaves a service, which declares its `MessageType` and `SchemaVersion`). It is a project in the solution, not a NuGet package. Extract it to a package only when another service needs it.
- `Happymeal.Contracts`: the integration events that services exchange, as plain records with no behavior that implement `IIntegrationEvent`. `RecipePublishedIntegrationEvent` (`recipe.published`, schema version 1) with `RecipePublishedIngredient`, and `RecipeHiddenIntegrationEvent` (`recipe.hidden`, schema version 1). Fields are only added.
- `Happymeal.Messaging`: reliable messaging over RabbitMQ for any service, with no business meaning. Namespaces follow its folders: `Configuration/`, `Publishing/`, `Consuming/`, `Outbox/`, `Inbox/`, `Correlation/` and `RabbitMq/` (the topology and connections that publishing and consuming share). It provides `IMessagePublisher` (persistent, confirmed publish of an `IIntegrationEvent`, with the type and schema version it declares, that returns `Published`, `TemporaryFailure` or `PermanentFailure`), `IMessageHandler<TEvent>` consumers of one `IIntegrationEvent` (durable queue `<service>.<message-type>`, manual acknowledgement, a cooperative time limit per attempt (`Messaging:HandlerTimeout`, 30 s by default, at most 3 min), 5 retries with growing waits, then `<queue>.failed`; an unreadable message goes there at once, and while the consumer database cannot be reached the message waits without using retries), the EF Core inbox (`modelBuilder.AddInbox()`, saved in the same transaction as the handler's effect), the EF Core outbox (`modelBuilder.AddOutbox()`, the scoped `IOutbox<TDbContext>`, `OutboxOptions` (section `Outbox`) and its dispatcher), the scoped `ICorrelationContext` and its log scope (`BeginCorrelationScope`), `MessagingTopology`, `MessagingOptions` (section `Messaging`), and `Configuration/ServiceExtensions.AddCorrelationContext` / `AddMessagePublisher` / `AddOutboxDispatcher` / `AddMessageConsumer`. No sagas, request-response or scheduled messages.
- `Happymeal.Domain`: entities (`Recipe`), base types (`Entity`, `AggregateRoot`, `IAuditable`, `DomainEvent`), params records that validate themselves (`Params/`, `IValidatable`), and domain events (`Events/`, `<Entity><Verb>DomainEvent`).
- `Happymeal.Application`: CQRS contracts (`Common/Messaging`: `ICommand`, `IQuery`, their handlers and `ISender`), repository abstractions (`Common/Interfaces`), feature slices (`Features/<Feature>`), and `Configuration/ServiceExtensions.AddApplicationServices`.
- `Happymeal.Infrastructure`: `HappymealDbContext` (schema `Happymeal`), EF configurations and migrations (`Database/`), repositories and `UnitOfWork` (`Repositories/`), the queuing of recipe publications and hidings in the outbox and the resend of published recipes (`IntegrationEvents/`), and `Configuration/ServiceExtensions.AddInfrastructure`.
- `Happymeal.API`: controllers, request DTOs (`Dtos/`), `ControllerExtensions.ToActionResult`, `ApiServiceExtensions` (controllers, ProblemDetails, OpenAPI, Scalar, health checks), and `Program.cs` as composition root.
- `Happymeal.UnitTests`: isolated tests for Domain, Application and pure Infrastructure helpers.
- `Happymeal.IntegrationTests`: `WebApplicationFactory<Program>` tests against a PostgreSQL Testcontainer, reset with Respawn, and `Messaging/` tests of the library (outbox included) and of recipe publishing against RabbitMQ and PostgreSQL Testcontainers.

## Dependency Direction

```text
Happymeal.Common
  ↑
Happymeal.Domain
  ↑
Happymeal.Application
  ↑
Happymeal.Infrastructure
  ↑
Happymeal.API
```

Actual project references:

- `Happymeal.Common` has no project references.
- `Happymeal.Contracts` references `Happymeal.Common` and nothing else.
- `Happymeal.Messaging` references `Happymeal.Common`, and never `Happymeal.Contracts`.
- `Happymeal.Domain` references `Happymeal.Common`.
- `Happymeal.Application` references `Happymeal.Domain` and `Happymeal.Common`.
- `Happymeal.Infrastructure` references `Happymeal.Application`, `Happymeal.Domain`, `Happymeal.Common`, `Happymeal.Contracts` and `Happymeal.Messaging`.
- `Happymeal.API` references `Happymeal.Application`, `Happymeal.Domain` and `Happymeal.Infrastructure`.
- `Happymeal.UnitTests` references `Happymeal.Application`, `Happymeal.Domain` and `Happymeal.Infrastructure`.
- `Happymeal.IntegrationTests` references `Happymeal.API` and `Happymeal.Messaging`.

## Main Packages

| Project | Packages |
|---------|----------|
| Common | `Microsoft.Extensions.DependencyInjection.Abstractions` |
| Contracts | none (only `Happymeal.Common`) |
| Messaging | `RabbitMQ.Client`, EF Core Relational, Hosting abstractions, Options configuration |
| Domain | none (only `Happymeal.Common`) |
| Application | `Microsoft.Extensions.Logging.Abstractions` |
| Infrastructure | EF Core 10 + Design, `Npgsql.EntityFrameworkCore.PostgreSQL`, EF health check, Options configuration |
| API | `Microsoft.AspNetCore.OpenApi`, `Scalar.AspNetCore` |
| UnitTests | xUnit v3, NSubstitute, AwesomeAssertions |
| IntegrationTests | xUnit v3, AwesomeAssertions, `Microsoft.AspNetCore.Mvc.Testing`, `Testcontainers.PostgreSql`, `Testcontainers.RabbitMq`, Respawn |

All packages are free for commercial use. Do not add MediatR, MassTransit, FluentAssertions 8+ or other packages with a commercial license.

## Architectural Character

This is a CQRS-style application without MediatR: commands, queries, handlers and `ISender` are in-house contracts. Each Application use case groups its nested `Command` or `Query` and `Handler` in a public static `<UseCase>Feature` class in a matching file. Existing Commands/Queries folders and namespaces remain; the Feature suffix prevents namespace collisions. Domain events are handled by the `Happymeal.Common` dispatcher inside the transaction of the change; what leaves the service goes through the in-house transactional outbox of `Happymeal.Messaging`. For the mechanics, read [`layers-and-flows.md`](layers-and-flows.md).
