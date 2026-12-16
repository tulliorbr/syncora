# syntax=docker/dockerfile:1.7
# Multi-stage build: SPA (Node) → API (.NET SDK) → runtime (ASP.NET, non-root). The API serves the SPA (ADR-014).

# Overridable so CI can use a registry mirror (Docker Hub refuses anonymous pulls from shared runners).
ARG NODE_IMAGE=node:24-alpine
FROM ${NODE_IMAGE} AS web
WORKDIR /src/frontend
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY frontend/ ./
RUN npx vite build --outDir /out/wwwroot --emptyOutDir

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY backend/global.json backend/Directory.Build.props backend/Syncora.sln ./
COPY backend/src/Syncora.Domain/Syncora.Domain.csproj src/Syncora.Domain/
COPY backend/src/Syncora.Api/Syncora.Api.csproj src/Syncora.Api/
RUN dotnet restore src/Syncora.Api/Syncora.Api.csproj
COPY backend/src/ src/
COPY --from=web /out/wwwroot src/Syncora.Api/wwwroot
RUN dotnet publish src/Syncora.Api/Syncora.Api.csproj -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_RUNNING_IN_CONTAINER=true \
    DOTNET_gcServer=0
COPY --from=api /app ./
USER app
EXPOSE 8080
HEALTHCHECK --interval=15s --timeout=3s --start-period=30s --retries=3 \
  CMD ["dotnet", "Syncora.Api.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "Syncora.Api.dll"]
