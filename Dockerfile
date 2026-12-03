# syntax=docker/dockerfile:1
# Grant's container image: the host (API and backend for frontend) serving the React
# SPA. Built, scanned and attested by .github/workflows/container.yml. Base images
# are pinned by digest; Renovate keeps tags and digests current.

# --- The SPA: static files only, served by the host from wwwroot.
FROM node:26.14.0-slim@sha256:0266f6c9d930c7e62881a56f737231ea23fc02b0e96703da0784a09032f71389 AS web
WORKDIR /src/web
COPY src/web/package.json src/web/pnpm-lock.yaml src/web/pnpm-workspace.yaml ./
# pnpm at the version package.json pins (packageManager); Node.js 26 ships no corepack.
RUN npm install --global "$(node --print "require('./package.json').packageManager")" \
 && pnpm install --frozen-lockfile
COPY src/web/ ./
RUN pnpm run build

# --- The host: restored from the project files first, so the layer is cached.
FROM mcr.microsoft.com/dotnet/sdk:11.0.100-resolute@sha256:2794448a07118a6eaf00f29ab5d2bf44928517ce5ff86505a63a69230374f599 AS build
WORKDIR /src
COPY .editorconfig global.json nuget.config Directory.Build.props Directory.Packages.props ./
COPY src/Grant.Host/Grant.Host.csproj src/Grant.Host/
COPY src/Grant.ServiceDefaults/Grant.ServiceDefaults.csproj src/Grant.ServiceDefaults/
COPY src/Shared/Grant.SharedKernel/Grant.SharedKernel.csproj src/Shared/Grant.SharedKernel/
COPY src/Modules/Access/Grant.Access.Contracts/Grant.Access.Contracts.csproj src/Modules/Access/Grant.Access.Contracts/
COPY src/Modules/Access/Grant.Access/Grant.Access.csproj src/Modules/Access/Grant.Access/
COPY src/Modules/Audit/Grant.Audit.Contracts/Grant.Audit.Contracts.csproj src/Modules/Audit/Grant.Audit.Contracts/
COPY src/Modules/Audit/Grant.Audit/Grant.Audit.csproj src/Modules/Audit/Grant.Audit/
COPY src/Modules/Credentials/Grant.Credentials.Contracts/Grant.Credentials.Contracts.csproj src/Modules/Credentials/Grant.Credentials.Contracts/
COPY src/Modules/Credentials/Grant.Credentials/Grant.Credentials.csproj src/Modules/Credentials/Grant.Credentials/
COPY src/Modules/Inventory/Grant.Inventory.Contracts/Grant.Inventory.Contracts.csproj src/Modules/Inventory/Grant.Inventory.Contracts/
COPY src/Modules/Inventory/Grant.Inventory/Grant.Inventory.csproj src/Modules/Inventory/Grant.Inventory/
RUN dotnet restore src/Grant.Host/Grant.Host.csproj
COPY src/ src/
ARG VERSION=0.0.0-dev
RUN dotnet publish src/Grant.Host/Grant.Host.csproj --configuration Release --no-restore \
    --output /app -p:Version=$VERSION -p:UseAppHost=false

# --- Runtime: chiseled Ubuntu, no shell or package manager, non-root user.
FROM mcr.microsoft.com/dotnet/aspnet:11.0.0-resolute-chiseled@sha256:d65614f569196c51b093c6ca79cd15c05ca048ab3b7308add972d04b225500c8 AS runtime
WORKDIR /app
COPY --from=build /app ./
COPY --from=web /src/web/dist ./wwwroot
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Grant.Host.dll"]
