# syntax=docker/dockerfile:1

# ==============================================================================
# Stage 1: Build & Publish (.NET 10 SDK)
# ==============================================================================
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copia apenas o csproj primeiro para maximizar cache de camada do NuGet restore
COPY QoreAnalytics/QoreAnalytics.csproj QoreAnalytics/
RUN dotnet restore QoreAnalytics/QoreAnalytics.csproj

# Copia o restante do código-fonte e publica sem AppHost nativo (menor tamanho)
COPY QoreAnalytics/ QoreAnalytics/
RUN dotnet publish QoreAnalytics/QoreAnalytics.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

# ==============================================================================
# Stage 2: Runtime (.NET 10 ASP.NET Debian + Node.js 22 + Playwright Chromium/FFmpeg)
# Base Debian (não Alpine) é obrigatória para binários glibc do Chromium/FFmpeg MCP.
# ==============================================================================
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_RUNNING_IN_CONTAINER=true \
    PLAYWRIGHT_BROWSERS_PATH=/ms-playwright \
    PlaywrightMcp__Headless=true \
    PlaywrightMcp__Browser=chromium \
    HOME=/home/appuser

# Instala Node.js 22 LTS + curl (healthcheck) + Playwright MCP + Chromium + libs SO + FFmpeg
RUN apt-get update && apt-get install -y --no-install-recommends \
        ca-certificates \
        curl \
        gnupg \
    && mkdir -p /etc/apt/keyrings \
    && curl -fsSL https://deb.nodesource.com/gpgkey/nodesource-repo.gpg.key \
        | gpg --dearmor -o /etc/apt/keyrings/nodesource.gpg \
    && echo "deb [signed-by=/etc/apt/keyrings/nodesource.gpg] https://deb.nodesource.com/node_22.x nodistro main" \
        > /etc/apt/sources.list.d/nodesource.list \
    && apt-get update \
    && apt-get install -y --no-install-recommends nodejs \
    && mkdir -p /ms-playwright \
    && NPM_CONFIG_CACHE=/tmp/root-npm-cache npm install -g @playwright/mcp@latest \
    && PLAYWRIGHT_CLI="$(find "$(npm root -g)" -maxdepth 6 \( -path '*/playwright-core/cli.js' -o -path '*/playwright/cli.js' \) | head -n 1)" \
    && if [ -n "$PLAYWRIGHT_CLI" ]; then node "$PLAYWRIGHT_CLI" install-deps chromium; else NPM_CONFIG_CACHE=/tmp/root-npm-cache npx -y playwright@latest install-deps chromium; fi \
    && NPM_CONFIG_CACHE=/tmp/root-npm-cache npx -y @playwright/mcp@latest install-browser chromium \
    && NPM_CONFIG_CACHE=/tmp/root-npm-cache npx -y @playwright/mcp@latest install-browser ffmpeg \
    && rm -rf /var/lib/apt/lists/* /root/.npm /tmp/* /tmp/.[!.]* \
    && apt-get purge -y --auto-remove gnupg

# Cria usuário não-root dedicado com UID/GID fixos
RUN groupadd -g 1001 -r appgroup \
    && useradd -u 1001 -r -g appgroup -m -d /home/appuser -s /usr/sbin/nologin appuser

WORKDIR /app
COPY --from=build --chown=1001:1001 /app/publish .

RUN mkdir -p /app/wwwroot/evidencias /app/uploads /home/appuser/.npm \
    && chown -R 1001:1001 /app /home/appuser /ms-playwright \
    && chmod -R a+rX /ms-playwright

ENV NPM_CONFIG_CACHE=/home/appuser/.npm
USER 1001:1001

EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 \
    CMD curl -fsS http://127.0.0.1:8080/health || exit 1

ENTRYPOINT ["dotnet", "QoreAnalytics.dll"]
