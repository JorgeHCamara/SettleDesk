# SettleDesk

A trade settlement and document reconciliation desk. Freight forwarders, customs brokers
and shippers upload invoices and trade documents. An AI step extracts structured fields.
The system matches them against contracts and deliveries, a settlements analyst resolves
the exceptions, and an operator runs production support with a built-in failure lab,
Grafana alerts and runbooks.

All data is invented. The running example is a coffee shipment from Santos to Halifax:
contract CTR-1042, commercial invoice INV-8841 for CAD 48,250.00, and 392 of 400 bags
arriving.

> **Status: Phase 0 (foundations).** The repository has the solution skeleton, the Angular
> shell, the tooling and the decision log. There is nothing to demo yet. Progress is
> tracked in [docs/PROGRESS.md](docs/PROGRESS.md).

## Stack

| Area | Choice |
| --- | --- |
| Frontend | Angular 22, Angular Material, Playwright |
| API | C# .NET 10, ASP.NET Core, JWT with five roles |
| Workers | C# .NET Lambda functions (extract, match, reconcile) |
| Messaging and storage | S3, SQS with dead-letter queues, DynamoDB |
| Relational data | SQL Server locally, Aurora DSQL in AWS, EF Core with a provider switch |
| Extraction | `IDocumentExtractor`: a deterministic parser (default) or Claude Haiku |
| Local runtime | Docker Compose with Traefik, LocalStack, Prometheus, Grafana, Loki |
| Cloud | CloudFront, S3, Lambda Function URL, Terraform, GitHub Actions with OIDC |

The reasoning behind each choice is in [docs/DECISIONS.md](docs/DECISIONS.md).

## Build and test

With the .NET 10 SDK and Node `^22.22.3` or `^24.15.0` installed:

```sh
dotnet build
dotnet test
cd web && npm ci && npx ng build && npx ng test --watch=false
```

With only Docker installed, the same checks run in pinned containers:

```sh
make verify
```

Enable the pre-commit secret scan once per clone:

```sh
make hooks
```

## Configuration

Copy `.env.example` to `.env` and fill in `LOCALSTACK_AUTH_TOKEN`. `SA_PASSWORD` has a
working local default and `ANTHROPIC_API_KEY` is optional. `.env` is git-ignored.

## Repository layout

```
src/      C# .NET projects: Domain, Application, Infrastructure, Contracts, Api, Workers, OpsExporter, FailureInjector
tests/    xUnit test projects (Playwright e2e arrives later)
web/      Angular app
docs/     progress log, decision log, runbooks, incidents
```
