# The production backend (Statnice.Api). Built by .github/workflows/deploy.yml (pushed to GHCR) or, from source,
# by deploy/docker-compose.build.yml; it applies EF Core migrations at start (DatabaseMigrator) and listens on
# port 8080 on the internal network only.
FROM mcr.microsoft.com/dotnet/sdk:10.0.404 AS build
WORKDIR /src
# Restore first, from the project files only, so the layer is reused while only code changes.
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/Statnice.Api/Statnice.Api.csproj src/Statnice.Api/
COPY src/Statnice.Application/Statnice.Application.csproj src/Statnice.Application/
COPY src/Statnice.Domain/Statnice.Domain.csproj src/Statnice.Domain/
COPY src/Statnice.Infrastructure/Statnice.Infrastructure.csproj src/Statnice.Infrastructure/
COPY src/Statnice.ServiceDefaults/Statnice.ServiceDefaults.csproj src/Statnice.ServiceDefaults/
RUN dotnet restore src/Statnice.Api/Statnice.Api.csproj
COPY src/ src/
# The OpenAPI document is committed and checked in CI; the image does not need to write it.
RUN dotnet publish src/Statnice.Api/Statnice.Api.csproj --no-restore -c Release -o /app \
    -p:OpenApiGenerateDocuments=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0.15
# The Git commit the image is built from, reported by GET /api/status (the deploy workflow waits for it).
ARG BUILD_COMMIT=unknown
WORKDIR /app
# The storage volume is mounted here; an empty named volume takes this folder's owner, the non-root app user.
RUN mkdir -p /data/storage && chown "$APP_UID" /data/storage
COPY --from=build /app .
USER $APP_UID
ENV ASPNETCORE_ENVIRONMENT=Production \
    Storage__Path=/data/storage \
    Build__Commit=$BUILD_COMMIT
EXPOSE 8080
ENTRYPOINT ["dotnet", "Statnice.Api.dll"]
