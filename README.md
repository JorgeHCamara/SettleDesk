# SettleDesk

A trade settlement and document reconciliation desk. Freight forwarders, customs brokers
and shippers upload invoices and trade documents. An AI step extracts structured fields.
The system matches them against contracts and deliveries, a settlements analyst resolves
the exceptions, and an operator runs production support with a built-in failure lab,
Grafana alerts and runbooks.

All data is invented. The running example is a coffee shipment from Santos to Halifax:
contract CTR-1042, commercial invoice INV-8841 for CAD 48,250.00, and 392 of 400 bags
arriving.

> **Status: Phase 1 (local compose skeleton).** One command starts the front door, the
> web app, the API, SQL Server and LocalStack. You can sign in and see the seeded
> contracts. The upload pipeline comes next. Progress is tracked in
> [docs/PROGRESS.md](docs/PROGRESS.md).

## Run it locally

You need Docker Desktop (4 or more CPUs, 6 GB RAM or more) and a free
[LocalStack](https://app.localstack.cloud) account for the auth token.

1. Copy `.env.example` to `.env` and set `LOCALSTACK_AUTH_TOKEN`. `SA_PASSWORD` already
   has a working local default.
2. Start everything:

   ```sh
   docker compose up --build
   ```

3. Open <http://localhost> and sign in.

| User | Email | Role |
| --- | --- | --- |
| Liam Chen, Bluewater Forwarding | `liam@bluewater.test` | Forwarder |
| Priya Nair, Northshore Brokerage | `priya@northshore.test` | Broker |
| Sofia Almeida, Harbour and Grain Co. | `sofia@harbourandgrain.test` | Shipper |
| Marcus Bell, settlements | `marcus@settledesk.test` | Analyst |
| Ana Ribeiro, operations | `ana@settledesk.test` | Operator |

All five share the demo password `SettleDesk-Demo-2026!` (override it with
`SEED_USER_PASSWORD`). The data is invented.

### Upload documents

Sign in as Priya (Broker) or Liam (Forwarder), open **Upload** and add the three files in
`samples/documents` for contract CTR-1042. Each document shows **Received**, then
**Extracted** with its fields (INV-8841, CAD 48,250.00, 400 bags). The page updates on its
own; **Review** opens the extracted fields and the processing attempts.

`samples/documents/corrupt-invoice.pdf` cannot be read. After three attempts (a little
over two minutes) it shows **Needs attention** and its message sits in `ingest-dlq`. That
is the starting point of incident INC-017.

What happens behind the page: the API stores each file in S3 under `incoming/` and writes
a `RECEIVED` item to the DynamoDB ledger. S3 notifies `ingest-queue`, the extract Lambda
reads the PDF through `IDocumentExtractor`, writes `EXTRACTED` with the fields, and
publishes to `match-queue`. `make samples` regenerates the PDFs.

`docker compose down -v` deletes the data, and the next `up` migrates and seeds again.
The API is at <http://localhost/api> and its OpenAPI document at
<http://localhost/api/openapi/v1.json>.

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

**After cloning, enable the pre-commit secret scan.** It is opt-in per clone because Git
does not version hook settings:

```sh
make hooks        # or: git config core.hooksPath .githooks
```

`dotnet test` includes integration tests that start SQL Server through Testcontainers, so
Docker must be running. The pipeline tests also need LocalStack: they start the pinned
image when `LOCALSTACK_AUTH_TOKEN` is set in the environment, use an already running
endpoint when `SETTLEDESK_TEST_AWS_ENDPOINT` is set, and are reported as skipped
otherwise (ADR-0022).

## Configuration

`.env` is git-ignored. `.env.example` documents the variables. Only
`LOCALSTACK_AUTH_TOKEN` must be filled in; `ANTHROPIC_API_KEY` is optional.

## Repository layout

```
src/      C# .NET projects: Domain, Application, Infrastructure, Contracts, Api, Workers, OpsExporter, FailureInjector
tests/    xUnit test projects (Playwright e2e arrives later)
web/      Angular app
infra/    local Traefik and bootstrap config (Terraform arrives later)
docs/     progress log, decision log, runbooks, incidents
```
