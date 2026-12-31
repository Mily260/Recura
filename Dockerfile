# Stage 1: Build React + Vite PWA
FROM node:22-alpine@sha256:83d923b3c7447fd998cbada9d918d67f64efc7375a104f4ce681f0e8cd496400 AS web-build
WORKDIR /src/Recura.Web

COPY src/Recura.Web/package.json src/Recura.Web/package-lock.json ./
RUN npm ci

COPY src/Recura.Web/ ./
RUN npm run build

# Stage 2: Build and publish .NET 10 API
FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:20ea3ff66cb468380b277c332b64cf816a385e44179a11f43fbd9385de4b0f60 AS api-build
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
FROM mcr.microsoft.com/dotnet/aspnet:11.0@sha256:7307feb1b08419ff3d001b9f0280fbc090f5ec31f8de3caddac5b460e9e284a9 AS runtime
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
