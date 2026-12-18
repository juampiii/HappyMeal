FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Project files first, so the restore layer stays cached while the code changes
COPY global.json ./
COPY Shared/Common/Happymeal.Common.csproj Shared/Common/
COPY Shared/Contracts/Happymeal.Contracts.csproj Shared/Contracts/
COPY Shared/Messaging/Happymeal.Messaging.csproj Shared/Messaging/
COPY Shared/Observability/Happymeal.Observability.csproj Shared/Observability/
COPY MenuPlanning/src/API/Happymeal.MenuPlanning.API.csproj MenuPlanning/src/API/
COPY MenuPlanning/src/Application/Happymeal.MenuPlanning.Application.csproj MenuPlanning/src/Application/
COPY MenuPlanning/src/Domain/Happymeal.MenuPlanning.Domain.csproj MenuPlanning/src/Domain/
COPY MenuPlanning/src/Infrastructure/Happymeal.MenuPlanning.Infrastructure.csproj MenuPlanning/src/Infrastructure/
RUN dotnet restore MenuPlanning/src/API/Happymeal.MenuPlanning.API.csproj

COPY .editorconfig ./
COPY Shared/ Shared/
COPY MenuPlanning/src/ MenuPlanning/src/
RUN dotnet publish MenuPlanning/src/API/Happymeal.MenuPlanning.API.csproj -c Release -o /app/publish --no-restore

FROM build AS migrations-build
COPY .config/ .config/
RUN dotnet tool restore
RUN dotnet ef migrations bundle \
    --project MenuPlanning/src/Infrastructure \
    --startup-project MenuPlanning/src/Infrastructure \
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
    CMD ["dotnet", "Happymeal.MenuPlanning.API.dll", "--health-probe"]
ENTRYPOINT ["dotnet", "Happymeal.MenuPlanning.API.dll"]
