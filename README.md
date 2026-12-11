# SettleDesk

[![ci](https://github.com/JorgeHCamara/SettleDesk/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/JorgeHCamara/SettleDesk/actions/workflows/ci.yml)
![C# .NET 10](https://img.shields.io/badge/C%23%20.NET-10-512BD4)
![Angular 22](https://img.shields.io/badge/Angular-22-DD0031)
![Terraform 1.17](https://img.shields.io/badge/Terraform-1.17-844FBA)
![AWS ca-central-1](https://img.shields.io/badge/AWS-ca--central--1-FF9900)
![Runs locally with one command](https://img.shields.io/badge/local-docker%20compose%20up-2496ED)

A trade settlement and document reconciliation desk. Brokers, forwarders and shippers
upload invoices and trade documents. An AI step extracts structured fields. The system
matches them against contracts and deliveries, a settlements analyst resolves the
exceptions, and an operator runs production support with a built-in failure lab, Grafana
alerts and runbooks.

All data is invented. The running example is a rail shipment of No. 1 Canada canola from
Moose Jaw, Saskatchewan to the Port of Vancouver:

- Contract **CTR-1042**: 400 tonnes at CAD 720.00 per tonne (CAD 288,000.00), grade No. 1
  Canada, dockage allowance 1.0 percent. Seller Wascana Plains Grain Co-operative, buyer
  Harbour and Grain Terminals Ltd., carrier Bluewater Rail Logistics.
- Priya (Northshore Grain Brokerage) uploads the bill of lading, commercial invoice
  **INV-8841** and the packing list.
- Sofia (terminal operations) confirms the unload: 400 tonnes with **2.5 percent dockage**.
- The invoice is **Held** with a **Quality adjustment** of CAD -10.80 per tonne until
  Marcus (settlements analyst) resolves it and releases the invoice.
- A second scenario is a quantity mismatch: 392 of 400 tonnes arrive.
- Ana (operator) practises incident INC-017: a corrupt PDF in the dead-letter queue.

| The analyst's desk | The ingest pipeline in Grafana |
| --- | --- |
| ![Settlement desk with INV-8841 held for a quality adjustment](docs/screenshots/settlement-desk-held.png) | ![Grafana dashboard for the ingest pipeline](docs/screenshots/grafana-ingest-pipeline.png) |
| **The upload page** | **The operator console** |
| ![Three documents processed on the upload page](docs/screenshots/upload-completed.png) | ![Operator console with queue depths](docs/screenshots/operator-console.png) |

A 90 second walk through all of it is in [docs/demo-script.md](docs/demo-script.md).

## Architecture

```mermaid
flowchart LR
  user([Broker, shipper,<br/>analyst, operator])

  subgraph edge [Front door]
    direction TB
    local[Traefik<br/>local]
    cloud[CloudFront<br/>AWS]
  end

  web[Angular app<br/>nginx or S3]
  api[API<br/>C# .NET 10<br/>Kestrel or Lambda Function URL]

  subgraph pipeline [Document pipeline]
    direction TB
    s3[(S3<br/>incoming / processed / quarantine)]
    ingest[[SQS ingest-queue<br/>+ DLQ]]
    extract[Extract Lambda<br/>IDocumentExtractor]
    match_q[[SQS match-queue<br/>+ DLQ]]
    match[Match Lambda]
  end

  subgraph data [Data]
    direction TB
    sql[(SQL Server local<br/>Aurora DSQL in AWS<br/>contracts, deliveries,<br/>invoices, audit)]
    ddb[(DynamoDB<br/>ledger, idempotency keys,<br/>extraction results, events)]
  end

  subgraph nightly [Nightly reconciliation]
    direction TB
    sched[EventBridge Scheduler] --> sfn[Step Functions] --> reconcile[Reconcile Lambda]
  end

  subgraph obs [Observability, local]
    direction TB
    prom[Prometheus] --> grafana[Grafana<br/>dashboards and alerts]
    loki[Loki] --> grafana
  end

  user --> edge
  edge --> web
  edge --> api
  api -- upload --> s3
  s3 -- event --> ingest --> extract --> match_q --> match
  api --> sql
  api --> ddb
  extract --> ddb
  match --> sql
  match --> ddb
  reconcile --> sql
  reconcile --> ddb
  api -. metrics and logs .-> obs
  extract -. metrics and logs .-> obs
  match -. metrics and logs .-> obs
```

The same C# .NET code runs in both places. Locally the API runs in Kestrel behind Traefik
and the three workers run as real Lambda functions inside LocalStack. In AWS the API is a
Lambda function behind CloudFront. Domain and Application are shared by the API and the
workers, and the architecture tests keep the entry points from referencing each other.

## Run it locally

You need Docker Desktop (4 or more CPUs, 6 GB RAM or more) and a free
[LocalStack](https://app.localstack.cloud) account for the auth token.

1. Copy `.env.example` to `.env` and set `LOCALSTACK_AUTH_TOKEN`. `SA_PASSWORD` already
   has a working local default.
2. Start everything:

   ```sh
   docker compose up --build
   ```

3. Open <http://localhost> and sign in. The desk is green when `docker compose ps` shows
   every service healthy and Grafana at <http://localhost:3000> shows no firing alert.

| User | Email | Role |
| --- | --- | --- |
| Liam Chen, Bluewater Rail Logistics | `liam@bluewater.test` | Forwarder |
| Priya Nair, Northshore Grain Brokerage | `priya@northshore.test` | Broker |
| Sofia Almeida, Harbour and Grain Terminals Ltd. | `sofia@harbourandgrain.test` | Shipper |
| Marcus Bell, settlements | `marcus@settledesk.test` | Analyst |
| Ana Ribeiro, operations | `ana@settledesk.test` | Operator |

All five share the demo password `SettleDesk-Demo-2026!` (override it with
`SEED_USER_PASSWORD`). `docker compose down -v` deletes the data, and the next `up`
migrates and seeds again. The API is at <http://localhost/api> and its OpenAPI document at
<http://localhost/api/openapi/v1.json>.

How long the first start takes is measured in [docs/PROGRESS.md](docs/PROGRESS.md) (Phase 7).

### Upload documents

Sign in as Priya (Broker) or Liam (Forwarder), open **Upload** and add the three files in
`samples/documents` for contract CTR-1042. Each document shows **Received**, **Extracted**
with its fields (INV-8841, CAD 288,000.00, 400 tonnes) and then **Completed**. The page
updates on its own; **Review** opens the extracted fields and the processing attempts.

`samples/documents/corrupt-invoice.pdf` cannot be read. After three attempts (a little
over two minutes) it shows **Needs attention**, and about a minute later its message sits
in `ingest-dlq`. That is the starting point of incident INC-017.

What happens behind the page: the API stores each file in S3 under `incoming/` and writes
a `RECEIVED` item to the DynamoDB ledger. S3 notifies `ingest-queue`, the extract Lambda
reads the PDF through `IDocumentExtractor`, writes `EXTRACTED` with the fields, and
publishes to `match-queue`. The match Lambda finds the contract and the delivery, writes
the invoice in one transaction and sets the document to `COMPLETED`. `make samples`
regenerates the PDFs.

### Settle the invoice

1. After the upload, INV-8841 is **Matched** against CTR-1042 (400 tonnes planned).
2. Sign in as Sofia (Shipper) and open **Deliveries**. For CTR-1042 keep 400 tonnes and
   grade No. 1 Canada, set **Dockage percent** to 2.5 and choose **Confirm**.
3. The invoice becomes **Held** with a **Quality adjustment**: the contract allows 1.0
   percent dockage, the 1.5 points above it take 1.5 percent off the price, CAD -10.80 per
   tonne and CAD -4,320.00 on the invoice.
4. Sign in as Marcus (Analyst) and open **Settlement desk**. Write a resolution note,
   choose **Resolve**, then **Release INV-8841**.

The second scenario: confirm 392 tonnes instead (with dockage at or under 1.0). The
invoice is held with a **Quantity mismatch** (expected 392, invoiced 400). Both can happen
on the same delivery, and then the invoice carries two discrepancies.

Every step is in the audit trail (`GET /api/audit`, Analyst or Operator). The matching
rules are in ADR-0027 and the quality rules in ADR-0062: quantities and amounts match
within `MATCHING_TOLERANCE_PERCENT` (0.5 percent by default); a dockage allowance has no
tolerance on top, because it already is the agreed margin.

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
(ADR-0024). This step is structured field extraction: one document in, one validated JSON
object out.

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
`make reconcile-run`. The seeded Moose Jaw to Vancouver delivery for CTR-1042 was planned for
2026-11-18, so the first report already has one leftover.

| Method and path | Role | What it does |
| --- | --- | --- |
| `GET /api/reconciliation/reports` | Analyst, Operator | The latest reports |
| `GET /api/reconciliation/reports/{id}` | Analyst, Operator | One report with its leftovers |
| `POST /api/admin/reconciliation/run` | Operator | Starts the state machine now. Header `Idempotency-Key` |

## Why these choices

Each choice has an ADR in [docs/DECISIONS.md](docs/DECISIONS.md). The short version:

- **SQL for money, DynamoDB for the pipeline.** Contracts, deliveries, invoices,
  discrepancies, settlement lines and the audit trail live in a relational database:
  releasing an invoice writes its settlement line and its audit entry in one transaction,
  and a unique index decides which of two racing workers wins. The processing ledger, the
  idempotency keys, the extraction results and the event log live in DynamoDB: they are
  written once per stage, read by key, expire by TTL, and a conditional write is exactly
  the "claim this key or lose" the pipeline needs. Neither store is asked to do the other's
  job.
- **Traefik locally, a Function URL behind CloudFront in AWS.** Locally Traefik is the one
  front door for the web app, the API and the lab. In AWS, CloudFront serves the Angular
  files from a private S3 bucket and forwards `/api/*` to the API's Lambda function URL,
  signed with origin access control. That gives one domain, TLS and caching with nothing
  that bills by the hour.
- **No ALB, no NAT gateway, no VPC.** An Application Load Balancer and a NAT gateway each
  cost money every hour whether or not anyone opens the site. Everything in the cloud
  deployment is pay per request and scales to zero; the idle cost is in
  [docs/cost.md](docs/cost.md). CI scans every Terraform plan for the forbidden resource
  types.
- **Terraform.** One declarative description of the cloud side, reviewed like code. The
  plan runs offline in CI on every pull request, so a change to the infrastructure is
  visible before anything is applied, and `apply` is a manual, approved workflow.
- **SQS with dead-letter queues and partial batch responses.** A document that cannot be
  processed is retried three times and then parked where an operator can see it, without
  blocking the documents behind it.
- **The extraction step sits behind `IDocumentExtractor`.** The deterministic parser makes
  the project run offline and keeps tests and CI free of billed calls. Claude Haiku is one
  configuration value away, and both go through the same validator.
- **One codebase for local and cloud.** The provider switch (`Database:Provider`) and the
  `IMetrics` interface are the only places that know where the code runs.

## Tradeoffs, honestly

- **Lambda cold starts.** The first request after idle time waits for a C# .NET runtime
  to start and for the first database connection, which takes seconds and not
  milliseconds (not measured in AWS yet, because nothing is deployed). For a desk with a
  handful of users that is acceptable and it is what makes the idle cost zero. It would not
  be acceptable for a latency-sensitive public API; provisioned concurrency or a container
  service would fix it and bill by the hour.
- **Aurora DSQL is not SQL Server.** Local development uses SQL Server Express, the cloud
  uses Aurora DSQL, which speaks PostgreSQL with limits: one DDL statement per
  transaction, indexes created asynchronously, optimistic concurrency instead of locks, a
  cap on rows per transaction. So there are two migration sets (EF Core migrations for SQL
  Server, hand-written SQL for DSQL, ADR-0050), a test that compares the EF model with the
  PostgreSQL schema, and a DSQL schema without foreign key constraints, where the
  application checks references before it saves (ADR-0051). The PostgreSQL path is tested
  against PostgreSQL 16 in a container, not against DSQL itself.
- **No SSH box in the cloud.** There is no instance to log in to. Diagnosis goes through
  logs, metrics, the ledger and the operator endpoints, which is good discipline and
  sometimes slower than attaching to a process.
- **LocalStack emulation gaps.** LocalStack is close to AWS and not identical: IAM is not
  enforced, Lambda timing and concurrency differ, Function URLs, CloudFront and DSQL are
  not part of the local stack at all, and the local Prometheus and Grafana stand in for
  CloudWatch. The local stack proves the application logic and the operating procedures;
  it does not prove the IAM policies or the CloudFront configuration.
- **The cloud deployment has not been applied.** The Terraform validates and plans, and
  the deploy workflow exists, but no `terraform apply` has been run. Everything that needs
  a real AWS account is listed as not verified in [docs/PROGRESS.md](docs/PROGRESS.md).
- **The quality rules are deliberately small.** Dockage above the allowance reduces the
  price in proportion; another grade is flagged with no amount, because the contract sets
  no price for it. Real grain contracts have discount schedules per grade and per factor.
- **Demo-grade identity.** Users are seeded with one shared password and JWTs are signed
  with a local key. A real desk would use an identity provider.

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
| Reconciliation | EventBridge Scheduler and Step Functions |
| Local runtime | Docker Compose with Traefik, LocalStack, Prometheus, Grafana, Loki |
| Cloud | CloudFront, S3, Lambda Function URL, Terraform, GitHub Actions with OIDC |

## Build and test

With the .NET 10 SDK and Node `^22.22.3` or `^24.15.0` installed:

```sh
dotnet build
dotnet test
make coverage     # the same tests with Cobertura reports in TestResults/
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

`dotnet test` includes integration tests that start SQL Server and PostgreSQL through
Testcontainers, so Docker must be running. The pipeline tests also need LocalStack: they
start the pinned image when `LOCALSTACK_AUTH_TOKEN` is set in the environment, use an
already running endpoint when `SETTLEDESK_TEST_AWS_ENDPOINT` is set, and are reported as
skipped otherwise (ADR-0022).

`make e2e-docker` runs the Playwright flow (upload, dockage, resolve, release) against the
running stack; it needs a fresh database (`make reset`).

## Configuration

`.env` is git-ignored. `.env.example` documents the variables. Only
`LOCALSTACK_AUTH_TOKEN` must be filled in; `ANTHROPIC_API_KEY` is optional and only read
when `EXTRACTION_PROVIDER=Claude`.

## Repository layout

```
src/      C# .NET projects: Domain, Application, Infrastructure, Contracts, Api, Workers, OpsExporter, FailureInjector
tests/    xUnit test projects, and Playwright end-to-end tests in tests/e2e
web/      Angular app
infra/    local Traefik and bootstrap config, the state machine, Terraform for AWS (infra/aws)
obs/      Prometheus, Alertmanager, Loki, Alloy, Tempo and Grafana config; dashboards and alert rules
docs/     progress log, decision log, cost estimate, demo script, runbooks, incidents, screenshots
scripts/  sample document generator, lab scripts (lab-*.sh, redrive-dlq.sh), packaging and Terraform helpers
```
