# SettleDesk task runner. Targets are added as each phase lands (see docs/PROGRESS.md).
# Every *-docker target runs in a pinned container, so it works without local SDKs.

DOTNET_IMAGE   := mcr.microsoft.com/dotnet/sdk:10.0.405
NODE_IMAGE     := node:24.23.0-bookworm-slim
GITLEAKS_IMAGE := ghcr.io/gitleaks/gitleaks:v8.30.1
DOCKER_RUN     := MSYS_NO_PATHCONV=1 docker run --rm -v "$(CURDIR):/work" -w /work

.DEFAULT_GOAL := help
.PHONY: help hooks build test web-install web-build web-test secrets-scan \
        build-docker test-docker web-build-docker web-test-docker verify

help: ## List targets
	@grep -E '^[a-zA-Z_-]+:.*## ' $(MAKEFILE_LIST) | awk -F ':.*## ' '{printf "  %-18s %s\n", $$1, $$2}'

hooks: ## Enable the pre-commit secret scan for this clone
	git config core.hooksPath .githooks

build: ## Build the C# .NET solution (needs the .NET 10 SDK)
	dotnet build

test: ## Run all C# .NET tests (needs the .NET 10 SDK)
	dotnet test

web-install: ## Install Angular dependencies
	cd web && npm ci

web-build: ## Build the Angular app
	cd web && npx ng build

web-test: ## Run Angular unit tests once
	cd web && npx ng test --watch=false

build-docker: ## Build the C# .NET solution in the pinned SDK container
	$(DOCKER_RUN) $(DOTNET_IMAGE) dotnet build

test-docker: ## Run all C# .NET tests in the pinned SDK container
	$(DOCKER_RUN) $(DOTNET_IMAGE) dotnet test

web-build-docker: ## Install and build the Angular app in the pinned Node container
	$(DOCKER_RUN) -w /work/web $(NODE_IMAGE) sh -c "npm ci && npx ng build"

web-test-docker: ## Run Angular unit tests in the pinned Node container
	$(DOCKER_RUN) -w /work/web $(NODE_IMAGE) sh -c "npm ci && npx ng test --watch=false"

secrets-scan: ## Scan the full git history for committed secrets
	$(DOCKER_RUN) $(GITLEAKS_IMAGE) detect --source /work --config /work/.gitleaks.toml --redact --no-banner

verify: build-docker test-docker web-build-docker secrets-scan ## Run every Phase 0 acceptance check in containers
