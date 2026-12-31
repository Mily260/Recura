# NOTE: Pin base image tags to @sha256 digests once online registry lookup is available.
# Stage 1: Build React + Vite PWA
FROM node:22-alpine AS web-build
WORKDIR /src/Recura.Web

COPY src/Recura.Web/package.json src/Recura.Web/package-lock.json ./
RUN npm ci

COPY src/Recura.Web/ ./
RUN npm run build

# Stage 2: Build and publish .NET 10 API
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api-build
WORKDIR /src

COPY Directory.Build.props ./
COPY Recura.sln ./
COPY src/Recura.Domain/Recura.Domain.csproj src/Recura.Domain/
COPY src/Recura.Application/Recura.Application.csproj src/Recura.Application/
COPY src/Recura.Infrastructure/Recura.Infrastructure.csproj src/Recura.Infrastructure/
COPY src/Recura.Api/Recura.Api.csproj src/Recura.Api/

RUN dotnet restore src/Recura.Api/Recura.Api.csproj

COPY src/Recura.Domain/ src/Recura.Domain/
COPY src/Recura.Application/ src/Recura.Application/
COPY src/Recura.Infrastructure/ src/Recura.Infrastructure/
COPY src/Recura.Api/ src/Recura.Api/

RUN dotnet publish src/Recura.Api/Recura.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

# Stage 3: Minimal runtime image serving API + static SPA
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

LABEL org.opencontainers.image.title="Recura" \
      org.opencontainers.image.description="Self-hosted, privacy-first subscription tracker" \
      org.opencontainers.image.licenses="MIT" \
      org.opencontainers.image.version="1.0.0"

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production

EXPOSE 8080

COPY --from=api-build /app/publish ./
COPY --from=web-build /src/Recura.Web/dist ./wwwroot
COPY catalog/ ./catalog

USER $APP_UID

HEALTHCHECK --interval=60s --timeout=5s --start-period=15s --retries=3 \
    CMD ["dotnet", "/app/Recura.Api.dll", "--healthcheck"]

ENTRYPOINT ["dotnet", "Recura.Api.dll"]
