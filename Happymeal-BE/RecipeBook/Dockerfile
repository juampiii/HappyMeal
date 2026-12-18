FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Project files first, so the restore layer stays cached while the code changes
COPY global.json ./
COPY Shared/Common/Happymeal.Common.csproj Shared/Common/
COPY Shared/Contracts/Happymeal.Contracts.csproj Shared/Contracts/
COPY Shared/Messaging/Happymeal.Messaging.csproj Shared/Messaging/
COPY Shared/Observability/Happymeal.Observability.csproj Shared/Observability/
COPY RecipeBook/src/API/Happymeal.API.csproj RecipeBook/src/API/
COPY RecipeBook/src/Application/Happymeal.Application.csproj RecipeBook/src/Application/
COPY RecipeBook/src/Domain/Happymeal.Domain.csproj RecipeBook/src/Domain/
COPY RecipeBook/src/Infrastructure/Happymeal.Infrastructure.csproj RecipeBook/src/Infrastructure/
RUN dotnet restore RecipeBook/src/API/Happymeal.API.csproj

COPY .editorconfig ./
COPY Shared/ Shared/
COPY RecipeBook/src/ RecipeBook/src/
RUN dotnet publish RecipeBook/src/API/Happymeal.API.csproj -c Release -o /app/publish --no-restore

FROM build AS migrations-build
COPY .config/ .config/
RUN dotnet tool restore
RUN dotnet ef migrations bundle \
    --project RecipeBook/src/Infrastructure \
    --startup-project RecipeBook/src/Infrastructure \
    --self-contained -r linux-x64 \
    -o /app/efbundle

FROM mcr.microsoft.com/dotnet/runtime-deps:10.0 AS migrate
WORKDIR /app
COPY --from=migrations-build /app/efbundle .
USER $APP_UID
ENTRYPOINT ["./efbundle"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .

USER $APP_UID
EXPOSE 8080
# The image has no shell tools, so the service probes its own /health (see HealthProbe).
# Migrations run in their own container, so startup only needs a short grace period.
HEALTHCHECK --interval=10s --timeout=5s --start-period=30s --retries=3 \
    CMD ["dotnet", "Happymeal.API.dll", "--health-probe"]
ENTRYPOINT ["dotnet", "Happymeal.API.dll"]
