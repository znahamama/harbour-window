# syntax=docker/dockerfile:1
# Build context: api/. Production target is linux/arm64 (Fargate ARM64):
#   docker build --platform linux/arm64 -t harbour-window-api api

# The SDK stage runs on the build machine's own architecture and cross-publishes for the target.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
WORKDIR /src

COPY global.json Directory.Build.props HarbourWindow.sln ./
COPY src/HarbourWindow.Api/HarbourWindow.Api.csproj src/HarbourWindow.Api/
COPY src/HarbourWindow.Core/HarbourWindow.Core.csproj src/HarbourWindow.Core/
COPY src/HarbourWindow.Infrastructure/HarbourWindow.Infrastructure.csproj src/HarbourWindow.Infrastructure/
RUN dotnet restore src/HarbourWindow.Api/HarbourWindow.Api.csproj -a $TARGETARCH

COPY src/ src/
RUN dotnet publish src/HarbourWindow.Api/HarbourWindow.Api.csproj \
      -c Release -a $TARGETARCH --no-restore -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
# The commit this image was built from (deploy-api.yml passes the 12-character SHA). The API sends it as
# X-Harbour-Window-Build, which the smoke test waits for. Empty (no header) for local builds.
ARG BUILD_VERSION=""
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_gcServer=0 \
    Build__Version=$BUILD_VERSION
COPY --from=build /app ./
# The image's built-in non-root user.
USER $APP_UID
EXPOSE 8080
# ECS defines its own health check in the task definition; this one serves `docker run` and compose.
HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 \
  CMD ["dotnet", "HarbourWindow.Api.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "HarbourWindow.Api.dll"]
