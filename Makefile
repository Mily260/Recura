WEB_DIR := src/Recura.Web
SLN := Recura.sln

.PHONY: help check check-backend check-frontend check-android dev dev-db dev-backend dev-frontend api-types docker-build docker-up docker-down clean

help:
	@echo "Recura development commands:"
	@echo "  make check          Run full quality gate (backend + frontend)"
	@echo "  make check-backend  Run dotnet format, build, and tests"
	@echo "  make check-frontend Run ESLint, Prettier, TypeScript, Vitest, and Vite build"
	@echo "  make check-android  Run Android unit tests, Lint, and Debug APK build"
	@echo "  make dev            Start PostgreSQL container and print backend/frontend dev commands"
	@echo "  make dev-db         Start PostgreSQL via Docker Compose"
	@echo "  make dev-backend    Run ASP.NET Core API in watch mode (http://localhost:5080)"
	@echo "  make dev-frontend   Run Vite dev server (http://localhost:5173)"
	@echo "  make api-types      Generate TypeScript API types from running OpenAPI v1 spec"
	@echo "  make docker-build   Build production multi-stage Docker image"
	@echo "  make docker-up      Start full Docker Compose stack"
	@echo "  make docker-down    Stop Docker Compose stack"

check: check-backend check-frontend

check-backend:
	dotnet format $(SLN) --verify-no-changes
	dotnet build $(SLN) --no-incremental
	dotnet test $(SLN)

check-frontend:
	cd $(WEB_DIR) && npm run lint
	cd $(WEB_DIR) && npm run format:check
	cd $(WEB_DIR) && npm run typecheck
	cd $(WEB_DIR) && npm run test
	cd $(WEB_DIR) && npm run build

check-android:
	cd android && ./gradlew testDebugUnitTest lintDebug assembleDebug --console=plain

dev-db:
	docker compose up -d postgres

dev-backend:
	dotnet watch --project src/Recura.Api/Recura.Api.csproj run

dev-frontend:
	cd $(WEB_DIR) && npm run dev

dev: dev-db
	@echo "PostgreSQL is running. Start backend and frontend in separate terminals:"
	@echo "  make dev-backend"
	@echo "  make dev-frontend"

api-types:
	cd $(WEB_DIR) && npm run api:generate

docker-build:
	docker compose build

docker-up:
	docker compose up -d

docker-down:
	docker compose down

clean:
	dotnet clean $(SLN)
	rm -rf $(WEB_DIR)/dist
