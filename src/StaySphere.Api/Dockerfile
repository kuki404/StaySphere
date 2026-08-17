# Multi-stage build following the official dotnet/dotnet-docker sample pattern:
# https://github.com/dotnet/dotnet-docker/blob/main/samples/aspnetapp/Dockerfile
# Build context is the repo root (not this folder) because the Api project references sibling
# projects (Domain/Application/Infrastructure) outside src/StaySphere.Api.
#
# SDK pinned to an exact patch (see StaySphere.Web/Dockerfile for why: a later patch was found to
# drop blazor.web.js from a Blazor Server publish) — pinned here too for a reproducible build even
# though the Api has no razor components of its own.
FROM mcr.microsoft.com/dotnet/sdk:10.0.302 AS build
WORKDIR /src

# Central Package Management: restore needs these at the repo root before it can resolve any
# PackageReference's version.
COPY Directory.Packages.props Directory.Build.props ./

COPY src/StaySphere.Domain/StaySphere.Domain.csproj src/StaySphere.Domain/
COPY src/StaySphere.Application/StaySphere.Application.csproj src/StaySphere.Application/
COPY src/StaySphere.Infrastructure/StaySphere.Infrastructure.csproj src/StaySphere.Infrastructure/
COPY src/StaySphere.Api/StaySphere.Api.csproj src/StaySphere.Api/
RUN dotnet restore src/StaySphere.Api/StaySphere.Api.csproj

COPY src/StaySphere.Domain/ src/StaySphere.Domain/
COPY src/StaySphere.Application/ src/StaySphere.Application/
COPY src/StaySphere.Infrastructure/ src/StaySphere.Infrastructure/
COPY src/StaySphere.Api/ src/StaySphere.Api/
# No --no-restore — see StaySphere.Web/Dockerfile for why: restoring only against .csproj files
# (the layer above) can produce a stale/incomplete asset graph for the full source tree.
RUN dotnet publish src/StaySphere.Api/StaySphere.Api.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# curl for the HEALTHCHECK below — the base runtime image doesn't include it.
RUN apt-get update && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=5s --start-period=20s --retries=5 \
    CMD curl -f http://localhost:8080/health/ready || exit 1
ENTRYPOINT ["dotnet", "StaySphere.Api.dll"]
