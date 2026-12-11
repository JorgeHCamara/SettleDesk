# SettleDesk task runner. Targets are added as each phase lands (see docs/PROGRESS.md).
# Every *-docker target runs in a pinned container, so it works without local SDKs.

DOTNET_IMAGE   := mcr.microsoft.com/dotnet/sdk:10.0.405
NODE_IMAGE     := node:24.23.0-bookworm-slim
PLAYWRIGHT_IMAGE := mcr.microsoft.com/playwright:v1.65.2-noble
GITLEAKS_IMAGE := ghcr.io/gitleaks/gitleaks:v8.30.1
TERRAFORM_IMAGE := hashicorp/terraform:1.17.3
DOCKER_RUN     := MSYS_NO_PATHCONV=1 docker run --rm -v "$(CURDIR):/work" -w /work
# Integration tests start SQL Server through Testcontainers, so the SDK container gets the
# Docker socket and a NuGet cache volume.
DOTNET_RUN     := $(DOCKER_RUN) -v settledesk-nuget:/root/.nuget/packages -v /var/run/docker.sock:/var/run/docker.sock -e TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal $(DOTNET_IMAGE)

.DEFAULT_GOAL := help
.PHONY: help hooks up-tracing build test web-install web-build web-test secrets-scan \
        build-docker test-docker web-build-docker web-test-docker verify \
        up down reset ps logs coverage coverage-docker screenshots-docker e2e e2e-docker \
        lab-status lab-poison lab-dlq-fill lab-timeout lab-timeout-off lab-slow-sql lab-slow-sql-off \
        lab-backlog lab-backlog-off lab-duplicate lab-bad-deploy lab-bad-deploy-off lab-redrive lab-reset \
        reconcile-run package-lambdas package-lambdas-docker tf-fmt tf-validate tf-plan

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

coverage-docker: ## The tests with Cobertura coverage reports in TestResults/, in the pinned SDK container
	$(DOTNET_RUN) dotnet test --coverage --coverage-output-format cobertura --results-directory TestResults

screenshots-docker: ## Run the Playwright flow and write the README screenshots to docs/screenshots (fresh database)
	$(DOCKER_RUN) -w /work/tests/e2e --add-host host.docker.internal:host-gateway -e SETTLEDESK_SCREENSHOTS=1 -e SETTLEDESK_URL=$(or $(SETTLEDESK_URL),http://host.docker.internal) -e SETTLEDESK_GRAFANA_URL=$(or $(SETTLEDESK_GRAFANA_URL),http://host.docker.internal:3000) $(PLAYWRIGHT_IMAGE) sh -c "npm ci && npx playwright test"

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

e2e: ## Playwright main flow against the running stack; needs a fresh database (make reset)
	cd tests/e2e && npm ci && npx playwright install chromium && npx playwright test

e2e-docker: ## The same in the pinned Playwright container (browsers included)
	$(DOCKER_RUN) -w /work/tests/e2e --add-host host.docker.internal:host-gateway -e SETTLEDESK_URL=$(or $(SETTLEDESK_URL),http://host.docker.internal) $(PLAYWRIGHT_IMAGE) sh -c "npm ci && npx playwright test"

reconcile-run: ## Start the reconciliation state machine now and list the reports (RUN=<id> repeats a run)
	sh scripts/reconcile-run.sh $(RUN)

package-lambdas: ## Build the four Lambda zips into artifacts/lambda (needs the .NET SDK)
	sh scripts/package-lambdas.sh

package-lambdas-docker: ## The same in the pinned SDK container
	$(DOTNET_RUN) sh scripts/package-lambdas.sh

# Terraform runs in a pinned container. fmt, validate and plan change nothing in AWS.
# The plan is offline: dummy credentials, no account lookups, no state backend.
# Terraform's working data lives in a Docker volume: on a Windows bind mount init can hang.
TERRAFORM_RUN := $(DOCKER_RUN) -w /work/infra/aws -v sd-tfdata-aws:/tfdata -e TF_DATA_DIR=/tfdata -e AWS_ACCESS_KEY_ID=offline -e AWS_SECRET_ACCESS_KEY=offline -e AWS_EC2_METADATA_DISABLED=true $(TERRAFORM_IMAGE)

tf-fmt: ## terraform fmt -check over infra/aws
	$(TERRAFORM_RUN) fmt -check -recursive

tf-validate: ## terraform init (no backend) and validate
	$(TERRAFORM_RUN) init -backend=false -input=false
	$(TERRAFORM_RUN) validate

tf-plan: tf-validate ## Offline terraform plan (needs artifacts/lambda, see package-lambdas)
	$(TERRAFORM_RUN) plan -input=false -lock=false -refresh=false -var offline_plan=true -var budget_email=ci@example.invalid

# The production support lab (local stack only). Each target switches one practice failure on;
# the runbook to follow is in docs/runbooks/. N=, SECONDS=, MS= and QUEUE= change the defaults.
lab-status: ## Lab: what is switched on, queue depths and dead-letter queues
	sh scripts/lab-status.sh

lab-poison: ## Lab 1: upload a corrupt PDF (ends in ingest-dlq, RB-002)
	sh scripts/lab-poison.sh

lab-dlq-fill: ## Lab: fill ingest-dlq with N corrupt PDFs (default N=5)
	sh scripts/lab-dlq-fill.sh $(N)

lab-timeout: ## Lab 2: extract stage slower than the function timeout (RB-001)
	sh scripts/lab-timeout.sh on $(SECONDS)

lab-timeout-off: ## Lab 2: turn the extract delay off
	sh scripts/lab-timeout.sh off

lab-slow-sql: ## Lab 3: slow SQL on settlement reads (RB-003)
	sh scripts/lab-slow-sql.sh on $(MS)

lab-slow-sql-off: ## Lab 3: turn the SQL delay off
	sh scripts/lab-slow-sql.sh off

lab-backlog: ## Lab 4: pause the consumer of ingest-queue (RB-004)
	sh scripts/lab-backlog.sh on $(N)

lab-backlog-off: ## Lab 4: resume the consumer
	sh scripts/lab-backlog.sh off

lab-duplicate: ## Lab 5: deliver one match message N more times (RB-005)
	sh scripts/lab-duplicate.sh $(N)

lab-bad-deploy: ## Lab 6: the API answers 500 (RB-006)
	sh scripts/lab-bad-deploy.sh on

lab-bad-deploy-off: ## Lab 6: turn the API fault off
	sh scripts/lab-bad-deploy.sh off

lab-redrive: ## Lab: redrive a dead-letter queue, QUEUE=ingest or match (asks for REDRIVE)
	sh scripts/redrive-dlq.sh $(QUEUE)

lab-reset: ## Lab: everything off, dead-letter queues emptied, back to green
	sh scripts/lab-reset.sh
