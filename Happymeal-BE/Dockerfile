FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Project files first, so the restore layer stays cached while the code changes
COPY global.json ./
COPY src/Happymeal.API/Happymeal.API.csproj src/Happymeal.API/
COPY src/Happymeal.Application/Happymeal.Application.csproj src/Happymeal.Application/
COPY src/Happymeal.Common/Happymeal.Common.csproj src/Happymeal.Common/
COPY src/Happymeal.Contracts/Happymeal.Contracts.csproj src/Happymeal.Contracts/
COPY src/Happymeal.Domain/Happymeal.Domain.csproj src/Happymeal.Domain/
COPY src/Happymeal.Infrastructure/Happymeal.Infrastructure.csproj src/Happymeal.Infrastructure/
COPY src/Happymeal.Messaging/Happymeal.Messaging.csproj src/Happymeal.Messaging/
RUN dotnet restore src/Happymeal.API/Happymeal.API.csproj

COPY .editorconfig ./
COPY src/ src/
RUN dotnet publish src/Happymeal.API/Happymeal.API.csproj -c Release -o /app/publish --no-restore

FROM build AS migrations-build
COPY .config/ .config/
RUN dotnet tool restore
RUN dotnet ef migrations bundle \
    --project src/Happymeal.Infrastructure \
    --startup-project src/Happymeal.Infrastructure \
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
ENTRYPOINT ["dotnet", "Happymeal.API.dll"]
