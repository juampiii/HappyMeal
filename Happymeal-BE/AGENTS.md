# Happymeal-BE

.NET 10 backend with a pragmatic Clean Architecture. Solution: `Happymeal.slnx`. Shared projects are in `Shared/` (`Common`, `Contracts`, `Messaging`, and `Testing`, the test support of both services' integration tests, such as the RabbitMQ container fixture); the recipe book service is in `RecipeBook/{src,tests}` and the menu planning service in `MenuPlanning/{src,tests}` (assemblies `Happymeal.MenuPlanning.*`), each with its `Dockerfile`. `MenuPlanning` references `Shared` and never `RecipeBook`.

## Skills

Use the [skill index](skills/INDEX.md) to choose a skill for the task. Read the architecture skill before designing or reviewing a feature. Read [code-style](skills/code-style/SKILL.md) when writing or reviewing C# code and tests. Open the selected skill's `SKILL.md` and follow its relative links to the references that apply.

For feature planning and closure, apply [plan-feature](../../ai-tools/skills/planning/plan-feature/SKILL.md)
as described in the repository's [root instructions](../AGENTS.md).

## Commands

```bash
docker compose up -d
dotnet build Happymeal.slnx -c Release -p:EnforceCodeStyleInBuild=true
dotnet test --project RecipeBook/tests/Unit
dotnet test --project RecipeBook/tests/Integration
dotnet test --project MenuPlanning/tests/Unit
dotnet test --project MenuPlanning/tests/Integration
dotnet run --project RecipeBook/src/API
dotnet run --project MenuPlanning/src/API
dotnet tool restore
dotnet ef migrations add <Name> --project RecipeBook/src/Infrastructure --startup-project RecipeBook/src/Infrastructure --output-dir Database/Migrations
dotnet ef migrations add <Name> --project MenuPlanning/src/Infrastructure --startup-project MenuPlanning/src/Infrastructure --output-dir Database/Migrations
```

Integration tests need Docker and are slow. Run them only after asking.

## Git

Feature branches use `feature/<issue>-<description>` (for example: `feature/14-automate-testing`).

## Hard rules

- Always use braces for every C# `if` and `else`, including single statements.

- Do not add Aspire, MediatR, MassTransit, or packages with a commercial license such as FluentAssertions 8+. Shared building blocks go in `Shared/Common`.
- Ask before adding any production package. Domain has no third-party packages: params implement `IValidatable` and rules are written by hand. No FluentValidation.
- Handlers return `Result`/`Result<T>` with an `Error`. Errors are ProblemDetails. Validation errors are `400 ValidationProblemDetails`.
- Domain events are handled inside the transaction of the change, before it is saved; their handlers never save the context. The outbox holds only integration events (`IIntegrationEvent`), and their consumers must tolerate repeated deliveries.
- Application use cases use `<UseCase>Feature.cs`: a public static class with a nested `Command` or `Query` record and a public sealed `Handler`. Keep existing Commands/Queries folders and namespaces; the Feature suffix prevents namespace collisions. Domain events retain `<Entity><Verb>DomainEvent`; every async method retains the `Async` suffix.
