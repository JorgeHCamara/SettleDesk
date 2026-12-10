# SettleDesk task runner. Targets are added as each phase lands (see docs/PROGRESS.md).
# Every *-docker target runs in a pinned container, so it works without local SDKs.

DOTNET_IMAGE   := mcr.microsoft.com/dotnet/sdk:10.0.405
NODE_IMAGE     := node:24.23.0-bookworm-slim
GITLEAKS_IMAGE := ghcr.io/gitleaks/gitleaks:v8.30.1
DOCKER_RUN     := MSYS_NO_PATHCONV=1 docker run --rm -v "$(CURDIR):/work" -w /work
# Integration tests start SQL Server through Testcontainers, so the SDK container gets the
# Docker socket and a NuGet cache volume.
DOTNET_RUN     := $(DOCKER_RUN) -v settledesk-nuget:/root/.nuget/packages -v /var/run/docker.sock:/var/run/docker.sock -e TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal $(DOTNET_IMAGE)

.DEFAULT_GOAL := help
.PHONY: help hooks up-tracing build test web-install web-build web-test secrets-scan \
        build-docker test-docker web-build-docker web-test-docker verify \
        up down reset ps logs coverage

help: ## List targets
	@grep -E '^[a-zA-Z_-]+:.*## ' $(MAKEFILE_LIST) | awk -F ':.*## ' '{printf "  %-18s %s\n", $$1, $$2}'

hooks: ## Enable the pre-commit secret scan for this clone
	git config core.hooksPath .githooks

up: ## Build and start the local stack, wait until every service is healthy
	docker compose up --build -d --wait

up-tracing: ## Like up, plus Tempo; the API and the workers export traces to it
	TRACING_OTLP_ENDPOINT=http://tempo:4318/v1/traces docker compose --profile tracing up --build -d --wait

down: ## Stop the local stack, keep the data
	docker compose --profile tracing down

reset: ## Stop the stack, delete its data, start again from scratch
	docker compose --profile tracing down -v
	docker compose up --build -d --wait

ps: ## Show the state and health of every service
	docker compose ps -a

logs: ## Follow the logs of every service
	docker compose logs -f

build: ## Build the C# .NET solution (needs the .NET 10 SDK)
	dotnet build

test: ## Run all C# .NET tests (needs the .NET 10 SDK and Docker)
	dotnet test

coverage: ## Run all C# .NET tests with Cobertura coverage reports in TestResults/
	dotnet test --coverage --coverage-output-format cobertura --results-directory TestResults

web-install: ## Install Angular dependencies
	cd web && npm ci

web-build: ## Build the Angular app
	cd web && npx ng build

web-test: ## Run Angular unit tests once
	cd web && npx ng test --watch=false

build-docker: ## Build the C# .NET solution in the pinned SDK container
	$(DOTNET_RUN) dotnet build

test-docker: ## Run all C# .NET tests in the pinned SDK container
	$(DOTNET_RUN) dotnet test

web-build-docker: ## Install and build the Angular app in the pinned Node container
	$(DOCKER_RUN) -w /work/web $(NODE_IMAGE) sh -c "npm ci && npx ng build"

web-test-docker: ## Run Angular unit tests in the pinned Node container
	$(DOCKER_RUN) -w /work/web $(NODE_IMAGE) sh -c "npm ci && npx ng test --watch=false"

samples: ## Regenerate the sample PDFs in samples/documents (needs Node)
	node scripts/generate-sample-documents.mjs

samples-docker: ## Regenerate the sample PDFs in the pinned Node container
	$(DOCKER_RUN) $(NODE_IMAGE) node scripts/generate-sample-documents.mjs

secrets-scan: ## Scan the full git history for committed secrets
	$(DOCKER_RUN) $(GITLEAKS_IMAGE) detect --source /work --config /work/.gitleaks.toml --redact --no-banner

verify: build-docker test-docker web-build-docker secrets-scan ## Build, test and scan everything in containers
