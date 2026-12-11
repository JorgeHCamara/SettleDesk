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
`samples/documents` for contract CTR-1042. Each document shows **Received**, **Extracted** with its fields
(INV-8841, CAD 48,250.00, 400 bags) and then **Completed**. The page updates on its own;
**Review** opens the extracted fields and the processing attempts.

`samples/documents/corrupt-invoice.pdf` cannot be read. After three attempts (a little
over two minutes) it shows **Needs attention** and its message sits in `ingest-dlq`. That
is the starting point of incident INC-017.

What happens behind the page: the API stores each file in S3 under `incoming/` and writes
a `RECEIVED` item to the DynamoDB ledger. S3 notifies `ingest-queue`, the extract Lambda
reads the PDF through `IDocumentExtractor`, writes `EXTRACTED` with the fields, and
publishes to `match-queue`. The match Lambda finds the contract and the delivery, writes
the invoice in one transaction and sets the document to `COMPLETED`. `make samples`
regenerates the PDFs.

### Settle the invoice

1. After the upload, INV-8841 is **Matched** against CTR-1042 (400 bags planned).
2. Sign in as Sofia (Shipper), open **Deliveries** and confirm 392 bags for CTR-1042.
   The invoice becomes **Held** with a **Quantity mismatch** (expected 392, invoiced 400).
3. Sign in as Marcus (Analyst) and open **Settlement desk**. Write a resolution note,
   choose **Resolve**, then **Release INV-8841**.

Every step is in the audit trail (`GET /api/audit`, Analyst or Operator). The rules are in
ADR-0027: quantities and amounts match within `MATCHING_TOLERANCE_PERCENT` (0.5 percent
by default).

A message delivered twice does not create a second invoice. Each stage claims an
idempotency key in DynamoDB before it works; a duplicate is dropped and counted in
`settledesk_idempotency_rejections_total` (ADR-0025, ADR-0026).

### Extraction with Claude (optional)

The default extractor is deterministic and offline. To read the documents with Claude
Haiku instead, set these in `.env` and start the stack again:

```sh
EXTRACTION_PROVIDER=Claude
ANTHROPIC_API_KEY=<your key>
```

```sh
docker compose up --build
```

Then upload `samples/documents/commercial-invoice-INV-8841.pdf` as Priya. The document
should reach **Completed** with the same fields as before. This is a manual smoke check:
it makes real, billed API calls, and no test or CI job does it. `ANTHROPIC_MODEL` picks
the model (`claude-haiku-5-5` by default). Nothing else changes between the two providers
(ADR-0024).

`docker compose down -v` deletes the data, and the next `up` migrates and seeds again.
The API is at <http://localhost/api> and its OpenAPI document at
<http://localhost/api/openapi/v1.json>.

### See what the system is doing

The same `docker compose up` starts Prometheus, Alertmanager, Grafana, Loki and Alloy.
Everything is provisioned from files in `obs/`, so `docker compose down` and `up` bring
the same dashboards and alerts back.

| What | Where |
| --- | --- |
| Grafana (no sign-in needed to read; `admin` and `GRAFANA_ADMIN_PASSWORD` to edit) | <http://localhost:3000> |
| Prometheus targets | <http://localhost:9090/targets> |
| Alertmanager | <http://localhost:9093> |

Grafana opens on **Ingest pipeline**. The other dashboards are **API and edge**,
**Database**, **Lambda workers** and **Reconciliation**; each links to the rest.

- The API serves `/metrics` (request rate, duration histograms, status codes, EF Core and
  SQL timings). The ops-exporter turns queue depth, dead-letter depth, the age of the
  oldest unfinished document and the ledger status counts into gauges.
- A Lambda function cannot be scraped, so the workers push their counters to Prometheus
  over OTLP at the end of each invocation, behind `IMetrics`. In AWS the same interface
  writes CloudWatch Embedded Metric Format lines.
- Every log line about a document carries `documentId`, `submissionId` and `traceId`. To
  go from a spike to the logs: open a line in **Pipeline warnings and errors**, choose
  **All logs for this document**, and the dashboard shows that document's path through the
  API and both workers. The same in Explore, with the Loki data source:

  ```logql
  {service=~".+"} | documentId="<document id>"
  ```

- Alerts (Grafana, Alerting, folder SettleDesk): `ingest-dlq-not-empty`,
  `match-dlq-not-empty`, `queue-oldest-message-age-high`, `lambda-error-rate-high`,
  `api-p95-latency-high`, `api-5xx-rate-high`, `idempotency-rejections-spike`. Each links
  to its runbook in `docs/runbooks`.
- Traces are optional: `make up-tracing` (or `TRACING_OTLP_ENDPOINT=http://tempo:4318/v1/traces`
  with `docker compose --profile tracing up`) adds Tempo, and the trace id on a log line
  becomes a link.

### Practise an incident (the lab)

Sign in as the operator, `ana@settledesk.test`. Two pages appear in the toolbar:

- **Operator console** shows the queue depths and both dead-letter queues. From there a
  message can be redriven (type `REDRIVE` to confirm), a single document rerun or
  quarantined, and a document's attempts read as a timeline.
- **Lab** switches six practice failures on and off. Each one drives one alert and has one
  runbook. The page says on top that these are practice failures; they exist only in the
  local stack (`Lab:Enabled`).

| Failure | From a terminal | Alert | Runbook |
| --- | --- | --- | --- |
| Poison message (corrupt PDF) | `make lab-poison` | `ingest-dlq-not-empty` | [RB-002](docs/runbooks/RB-002-ingest-dlq-not-empty.md) |
| Lambda timeout | `make lab-timeout` | `lambda-error-rate-high` | [RB-001](docs/runbooks/RB-001-lambda-error-rate-high.md) |
| Slow SQL | `make lab-slow-sql` | `api-p95-latency-high` | [RB-003](docs/runbooks/RB-003-api-p95-latency-high.md) |
| Queue backlog | `make lab-backlog` | `queue-oldest-message-age-high` | [RB-004](docs/runbooks/RB-004-queue-oldest-message-age-high.md) |
| Duplicate delivery | `make lab-duplicate` | `idempotency-rejections-spike` | [RB-005](docs/runbooks/RB-005-idempotency-rejections-spike.md) |
| Bad deploy | `make lab-bad-deploy` | `api-5xx-rate-high` | [RB-006](docs/runbooks/RB-006-api-5xx-rate-high.md) |

`make lab-dlq-fill N=5` fills the dead-letter queue, `make lab-status` shows what is on,
`make lab-redrive QUEUE=ingest` redrives from a terminal, and `make lab-reset` turns
everything off, quarantines what was dead-lettered and empties both dead-letter queues.
The scripts are in `scripts/` and need only `sh` and `curl`. Two incidents written from
running the lab are in [docs/incidents](docs/incidents).

The endpoints behind those pages, all for the role Operator:

| Method and path | What it does |
| --- | --- |
| `GET /api/admin/queues` | Depth of both queues and both dead-letter queues |
| `GET /api/admin/dead-letters/{ingest\|match}` | The messages of a dead-letter queue, with the document's ledger status and last error |
| `POST /api/admin/dead-letters/{ingest\|match}/redrive` | Sends them back. Body `{"confirm":"REDRIVE"}`, header `Idempotency-Key` |
| `GET /api/admin/documents/{id}` | One document's ledger with every attempt |
| `POST /api/admin/documents/{id}/rerun` | Sends one document through its stage again. Header `Idempotency-Key` |
| `POST /api/admin/documents/{id}/quarantine` | Sets a document aside. Body `{"reason":"..."}` |
| `GET /lab-api/state`, `POST /lab-api/failures/{name}`, `POST /lab-api/reset` | The practice failures, served by the failure injector |

`Idempotency-Key` is a GUID made once per click. The same key again does nothing and
answers `"alreadyRun": true`, so a double click or a retry after a timeout cannot run a
redrive or a rerun twice.

### The nightly reconciliation

Every night at 06:00 UTC, EventBridge Scheduler starts a Step Functions state machine
([infra/statemachine/reconcile.asl.json](infra/statemachine/reconcile.asl.json)). It runs
the reconcile function twice: `Reconcile` compares invoices, settlement lines, deliveries
and the document ledger and saves what it found, `Report` makes the report final. Each step
is retried twice; a run that still fails records why before it ends as failed.

The report lists the leftovers that still need a person:

| Leftover | Meaning |
| --- | --- |
| Held invoice | On hold with open discrepancies |
| Unreleased invoice | Matched, and nobody released it within 48 hours |
| Released without settlement line | Released, and no settlement line was written |
| Settlement line mismatch | The line's amount, quantity or currency differs from its invoice |
| Orphan settlement line | The line's invoice does not exist or is not released |
| Delivered, not invoiced | A delivery arrived and no invoice refers to it |
| Delivery overdue | Planned arrival passed 3 days ago and nobody confirmed it |
| Stuck document | Needs attention, or in the pipeline for more than an hour |

Sign in as the analyst (`marcus@settledesk.test`) or the operator and open
**Reconciliation**. The operator also gets **Run reconciliation now**; from a terminal that is
`make reconcile-run`. The seeded Santos to Halifax delivery for CTR-1042 was planned for
2026-11-18, so the first report already has one leftover.

| Method and path | Role | What it does |
| --- | --- | --- |
| `GET /api/reconciliation/reports` | Analyst, Operator | The latest reports |
| `GET /api/reconciliation/reports/{id}` | Analyst, Operator | One report with its leftovers |
| `POST /api/admin/reconciliation/run` | Operator | Starts the state machine now. Header `Idempotency-Key` |

## Deploy to AWS

Nothing is deployed by default and nothing bills while idle; the numbers are in
[docs/cost.md](docs/cost.md). The Terraform is in [infra/aws](infra/aws/README.md):
CloudFront in front of a private S3 bucket and the API's Lambda function URL, SQS, DynamoDB,
Aurora DSQL, Step Functions and EventBridge Scheduler in `ca-central-1`. No VPC, no load
balancer, no NAT gateway, no instance.

- `make tf-fmt tf-validate tf-plan` checks and plans without an AWS account.
- `.github/workflows/ci.yml` runs on every pull request: build and tests, the four Lambda
  packages, the offline plan with a scan for forbidden resource types, the secret scan.
- `.github/workflows/deploy.yml` is manual, waits for an approval in the GitHub environment
  `production` and uses OIDC; no AWS key is stored anywhere. The one-time setup is in
  [infra/aws/README.md](infra/aws/README.md).
- `scripts/teardown-aws.sh` removes everything again.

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
`LOCALSTACK_AUTH_TOKEN` must be filled in; `ANTHROPIC_API_KEY` is optional and only read
when `EXTRACTION_PROVIDER=Claude`.

## Repository layout

```
src/      C# .NET projects: Domain, Application, Infrastructure, Contracts, Api, Workers, OpsExporter, FailureInjector
tests/    xUnit test projects, and Playwright end-to-end tests in tests/e2e
web/      Angular app
infra/    local Traefik and bootstrap config (Terraform arrives later)
obs/      Prometheus, Alertmanager, Loki, Alloy, Tempo and Grafana config; dashboards and alert rules
docs/     progress log, decision log, runbooks, incidents
scripts/  sample document generator and the lab scripts (lab-*.sh, redrive-dlq.sh)
```
