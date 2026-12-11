# Decision log

Short ADR entries: context, decision, consequences. Newest at the bottom.

## Verified versions

Looked up on 2026-12-08. Re-verify before changing a pin.

| Item | Verified value | Source |
| --- | --- | --- |
| AWS Lambda managed runtime for C# .NET | `dotnet10` (.NET 10, Amazon Linux 2023, deprecation Nov 14, 2028). It is the only .NET runtime listed as supported. | AWS Lambda docs, "Lambda runtimes" |
| .NET LTS | 10.0, latest SDK 10.0.405 (.NET 8 and 9 are end of life) | .NET release metadata `releases-index.json` |
| .NET SDK image | `mcr.microsoft.com/dotnet/sdk:10.0.405` | MCR tag list |
| Angular | 22.3.0 (`latest` dist-tag of `@angular/cli`), requires Node `^22.22.3 \|\| ^24.15.0 \|\| >=26.0.0` | npm registry |
| Node LTS | 24.23.0 ("Krypton"); image `node:24.23.0-bookworm-slim` | nodejs.org `index.json`, Docker Hub tags |
| Claude Haiku model id | `claude-haiku-5-5` (Claude Haiku 5.5) | Anthropic docs, models overview |
| gitleaks | v8.30.1; image `ghcr.io/gitleaks/gitleaks:v8.30.1` | GitHub releases, GHCR tag list |
| xunit.v3 | 4.0.4 | nuget.org |
| FluentAssertions | 7.2.2 (latest 7.x; latest overall is 8.11.0, see ADR-0004) | nuget.org |
| NSubstitute | 6.2.0 | nuget.org |

Added on 2026-12-09 for Phase 1:

| Item | Verified value | Source |
| --- | --- | --- |
| ASP.NET runtime image | `mcr.microsoft.com/dotnet/aspnet:10.0.16` (the runtime bundled with SDK 10.0.405) | MCR tag list, `dotnet --list-runtimes` |
| EF Core, JwtBearer, OpenApi, Mvc.Testing, health checks | 10.0.16 | nuget.org |
| `dotnet-ef` (local tool) | 10.0.16 | nuget.org |
| FluentValidation | 12.2.0 | nuget.org |
| Serilog.AspNetCore / Serilog.Formatting.Compact | 10.0.0 / 3.1.0 | nuget.org |
| Testcontainers.MsSql | 4.17.0 | nuget.org |
| Microsoft.Testing.Extensions.CodeCoverage | 18.12.0 | nuget.org |
| Angular Material | 22.3.2 | npm registry (`ng add`) |
| Traefik | `traefik:v3.8.1` | Docker Hub tags |
| nginx | `nginx:1.30.8-alpine` (stable branch; 1.31 is mainline) | Docker Hub tags |
| SQL Server | `mcr.microsoft.com/mssql/server:2025-CU9-ubuntu-24.04`, run with `MSSQL_PID=Express` | MCR tag list |
| LocalStack | `localstack/localstack:2026.11.2` | Docker Hub tags |
| AWS CLI (bootstrap) | `amazon/aws-cli:2.43.5` | Docker Hub tags |

Added on 2026-12-09 for Phase 2:

| Item | Verified value | Source |
| --- | --- | --- |
| AWSSDK.S3 / AWSSDK.SQS / AWSSDK.DynamoDBv2 | 4.1.4.2 / 4.1.0.5 / 4.1.0.6 | nuget.org |
| Amazon.Lambda.Core / .SQSEvents / .Serialization.SystemTextJson | 3.4.0 / 3.0.1 / 3.0.1 | nuget.org |
| PdfPig | 0.1.16 | nuget.org |
| Microsoft.Extensions.Logging.Abstractions / .Configuration.EnvironmentVariables | 10.0.16 | nuget.org |
| Serilog.Extensions.Logging / Serilog.Sinks.Console | 10.0.0 / 6.1.2 | nuget.org |
| Testcontainers.LocalStack | 4.17.0 | nuget.org |
| Lambda base image used for the ad hoc run (not in the repo) | `public.ecr.aws/lambda/dotnet:10` | Amazon ECR Public gallery |

Added on 2026-12-09 for Phase 3:

| Item | Verified value | Source |
| --- | --- | --- |
| Anthropic C# SDK (`Anthropic`) | 13.19.0 | nuget.org (restored and compiled against) |
| Anthropic API version sent by that SDK | `anthropic-version: 2026-10-21`, `POST /v1/messages`, key as `Authorization: Bearer` | Observed in the stubbed HTTP handler of `ClaudeDocumentExtractorTests` |
| Claude Haiku model id | `claude-haiku-5-5`, unchanged | Anthropic docs, models overview |

Added on 2026-12-09 for Phase 4:

| Item | Verified value | Source |
| --- | --- | --- |
| Prometheus | `prom/prometheus:v3.16.0` | GitHub releases, Docker Hub tags; pulled and run |
| Alertmanager | `prom/alertmanager:v0.35.1` | GitHub releases, Docker Hub tags; pulled and run |
| Grafana | `grafana/grafana:13.4.0` | GitHub releases, Docker Hub tags; pulled and run |
| Loki | `grafana/loki:3.7.11` | GitHub releases, Docker Hub tags; pulled and run |
| Alloy | `grafana/alloy:v1.22.1` | GitHub releases, Docker Hub tags; pulled and run |
| Tempo | `grafana/tempo:2.10.10` (latest 2.x; 3.1.1 is the latest overall, see ADR-0037) | GitHub releases, Docker Hub tags |
| OpenTelemetry, OpenTelemetry.Extensions.Hosting, OpenTelemetry.Exporter.OpenTelemetryProtocol | 1.21.0 | nuget.org |
| OpenTelemetry.Instrumentation.AspNetCore / .Runtime / .SqlClient | 1.21.0 | nuget.org |
| OpenTelemetry.Exporter.Prometheus.AspNetCore | 1.21.0-beta.1 (no stable version exists, see ADR-0031) | nuget.org |

Added on 2026-12-10 for Phase 5:

| Item | Verified value | Source |
| --- | --- | --- |
| AWSSDK.Lambda | 4.1.6 | nuget.org |
| Microsoft.Bcl.Cryptography | 10.0.16 (first version patched for GHSA-jhxf-6qff-p2jg, see ADR-0044) | nuget.org, GitHub advisory database |
| @playwright/test | 1.65.2 | npm registry |
| mcr.microsoft.com/playwright | v1.65.2-noble (same version as the package, browsers included) | Microsoft Artifact Registry |

Added on 2026-12-10 for Phase 6:

| Item | Verified value | Source |
| --- | --- | --- |
| Terraform | 1.17.3; image `hashicorp/terraform:1.17.3` | HashiCorp releases, Docker Hub tags |
| Terraform provider `hashicorp/aws` | 6.75.0 (locked in `.terraform.lock.hcl`) | Terraform Registry |
| Terraform provider `hashicorp/random` | 3.9.1 (locked in `.terraform.lock.hcl`) | Terraform Registry |
| Npgsql.EntityFrameworkCore.PostgreSQL | 10.0.4 | nuget.org |
| Amazon.AuroraDsql.EntityFrameworkCore | 1.0.0 | nuget.org |
| AWSSDK.StepFunctions | 4.1.0.5 | nuget.org |
| AWSSDK.SimpleSystemsManagement | 4.1.2.3 | nuget.org |
| Amazon.Lambda.AspNetCoreServer.Hosting | 2.2.1 | nuget.org |
| Amazon.Lambda.RuntimeSupport | 2.3.3 | nuget.org |
| Testcontainers.PostgreSql | 4.17.0 | nuget.org |
| PostgreSQL image (tests only) | `postgres:16.16-bookworm` | Docker Hub tags |
| actions/checkout | v7.0.1 | GitHub releases (`gh release view`) |
| actions/setup-dotnet | v6.1.0 | GitHub releases |
| actions/setup-node | v7.2.0 | GitHub releases |
| actions/upload-artifact | v7.0.2 | GitHub releases |
| actions/download-artifact | v8.0.2 | GitHub releases |
| aws-actions/configure-aws-credentials | v6.3.2 | GitHub releases |
| hashicorp/setup-terraform | v4.0.1 | GitHub releases |

## ADR-0001: Target .NET 10

**Context.** The stack calls for the latest LTS .NET that the AWS Lambda managed runtime
supports. The Lambda docs list `dotnet10` as the supported .NET runtime, and .NET 10 is the
current LTS. .NET 8 is end of life.

**Decision.** All projects target `net10.0`. `global.json` pins SDK 10.0.405 with
`rollForward: latestFeature`.

**Consequences.** The same build output runs in Kestrel locally and on the `dotnet10`
managed runtime. Developers need the .NET 10 SDK, or the `*-docker` Makefile targets.

## ADR-0002: Solution layout and build settings

**Context.** The API and each Lambda must be independently deployable and share the
Domain and Application layers.

**Decision.** One `SettleDesk.slnx` solution with the projects from the agreed layout.
Shared settings live in `Directory.Build.props` (nullable enabled, warnings as errors,
invariant globalization) and package versions in `Directory.Packages.props` (central
package management). Worker projects are plain class libraries in Phase 0 and gain the
Lambda packages in Phase 2. Architecture tests assert that Domain references only the base
class library, Application does not reference outer layers, Contracts references no other
SettleDesk assembly, and entry points never reference each other.

**Consequences.** A version bump is a one-line change. Layering mistakes fail the test run
instead of surfacing in review.

## ADR-0003: xUnit v3 on Microsoft.Testing.Platform

**Context.** xUnit v3 4.x runs on Microsoft.Testing.Platform (MTP). On the .NET 10 SDK,
`dotnet test` through the old VSTest target fails for MTP projects with "Testing with
VSTest target is no longer supported".

**Decision.** `global.json` sets `"test": { "runner": "Microsoft.Testing.Platform" }`.
Test projects are executables (`OutputType` `Exe`) and do not reference
`Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio` or `coverlet.collector`.

**Consequences.** `dotnet test` works from the repo root. Coverage must use an MTP
extension rather than the VSTest coverlet collector; it is added in Phase 1 when there is
code to measure.

## ADR-0004: FluentAssertions pinned to 7.x

**Context.** FluentAssertions 8 changed to a commercial licence for commercial use.
Version 7.x remains under Apache 2.0.

**Decision.** Pin FluentAssertions to the latest 7.x (7.2.2).

**Consequences.** The repository stays free to use for anyone who clones it. No 8.x-only
APIs. Revisit only if 7.x stops working on a future .NET.

## ADR-0005: SourceLink disabled because the repository uses SHA-256 object ids

**Context.** The GitHub repository was created with Git's SHA-256 object format (commit ids
are 64 characters). The SourceLink targets built into the .NET SDK accept only 40-character
SHA-1 ids and fail the build with "SourceRoot.RevisionId ... is not a valid commit hash".

**Decision.** Set `EnableSourceLink` and `EnableSourceControlManagerQueries` to `false` in
`Directory.Build.props`.

**Consequences.** Builds work in this repository. Assemblies carry no source-control
metadata, which does not matter because nothing is published as a NuGet package. Other
tools may also assume SHA-1; any that do get recorded here.

## ADR-0006: Secret scanning with gitleaks, run from a pinned container

**Context.** Secrets must never be committed, and gitleaks is not installed on every
machine.

**Decision.** `.githooks/pre-commit` scans staged changes with gitleaks, using a local
binary when present and otherwise `ghcr.io/gitleaks/gitleaks:v8.30.1`. `make hooks` enables
it (`core.hooksPath`). `make secrets-scan` scans the full history. `.gitleaks.toml` extends
the default rules with one allowlist entry: the documented local-only `SA_PASSWORD` default
in `.env.example`. A CI scan is added with `ci.yml` in Phase 6.

**Consequences.** The hook is opt-in per clone because Git does not version
`core.hooksPath`. Until Phase 6, a contributor who skips `make hooks` is not scanned.

## ADR-0007: Makefile with container fallbacks

**Context.** The Makefile is part of the agreed layout, but GNU Make and the SDKs are not
guaranteed on a Windows machine.

**Decision.** Each build and test target has a `*-docker` twin that runs in a pinned
image, and `make verify` runs all Phase 0 acceptance checks that way. The underlying
commands are documented in `CLAUDE.md` for machines without Make.

**Consequences.** The acceptance checks are reproducible with only Docker installed.
Container builds on a Windows bind mount are slower than native ones.

## ADR-0008: Terraform for infrastructure as code

**Context.** The cloud deployment needs IaC. AWS CDK in C# was the alternative.

**Decision.** Terraform. It is the most requested IaC skill in job postings, it has a
provider for every service used here including Aurora DSQL and Grafana, and the same files
can be tested locally with `tflocal` against LocalStack. State is local unless Jorge asks
for remote state.

**Consequences.** Local state must not be committed (`.gitignore` covers it) and is lost
with the machine; `docs/cost.md` and the teardown script will cover recovery in Phase 6.

## ADR-0009: Aurora DSQL limitations and what they mean for the schema

**Context.** The relational model runs on SQL Server locally and on Aurora DSQL in AWS.
The limitations below were read from the Aurora DSQL user guide on 2026-12-08. They have
changed a lot since launch, so re-check before Phase 6.

| Area | Finding |
| --- | --- |
| Foreign keys | Supported and enforced (NO ACTION, RESTRICT, CASCADE, SET NULL, SET DEFAULT). Adding one with `ALTER TABLE` needs `NOT VALID` and then an asynchronous `VALIDATE CONSTRAINT`. FK checks add reads and can fail at commit with a concurrency conflict. |
| Sequences and identity | Supported, bigint only, with an explicit `CACHE` of 1 or at least 65536. AWS recommends UUID primary keys. |
| Primary keys | Must be declared in `CREATE TABLE` and cannot be changed later. At most 8 columns. |
| Indexes | Created with `CREATE [UNIQUE] INDEX ASYNC`, which returns a job to wait for. At most 24 per table. |
| DDL | One DDL statement per transaction, and DDL cannot be mixed with DML. No `ALTER COLUMN TYPE` and no `SET NOT NULL` in the documented syntax. |
| Not available | Temporary tables, `TRUNCATE`, `CREATE TYPE`. Triggers and extensions are not in the supported DDL list. |
| Transactions | At most 3,000 modified rows and 10 MiB per transaction, 5 minutes per transaction, 60 minutes per connection. |
| Concurrency | Repeatable read (snapshot) with optimistic concurrency and no locks. Conflicts fail at commit with SQLSTATE `40001` (`OC000` data conflict, `OC001` stale schema). The recommended answer is idempotent transactions with retry. |
| Authentication | An IAM SigV4 token is the password (15 minutes by default). TLS is mandatory. |
| Types | uuid, numeric, varchar, text, timestamptz, boolean and date can be indexed. json and jsonb can be stored but not indexed. |
| Region | Available in `ca-central-1`. |
| Free tier | 100,000 DPUs and 1 GB of storage per month (pricing page). |

Could not be confirmed from a dedicated documentation page: an explicit statement on
triggers and extensions (inferred from the supported DDL list), and `SERIAL` columns.
There is no official EF Core adapter for DSQL; AWS ships an Npgsql connector
(`Amazon.AuroraDsql.Npgsql`).

**Decision.** The schema uses only what both engines support:

- Client-generated `Guid` primary keys, declared at table creation. No identity columns or sequences.
- Foreign keys and unique indexes are declared in the EF Core model. SQL Server enforces
  them, and DSQL can enforce the same ones, so the planned "enforce in the application
  where DSQL lacks foreign keys" fallback is no longer needed.
- No triggers, stored procedures, temporary tables or provider-specific column types.
  Enums are stored as text, money as `decimal(18,2)` or `decimal(18,4)`, dates as `date`.
- Seeding and later write paths save parents before children and keep each transaction
  far below 3,000 rows.
- Writes that can conflict will retry on SQLSTATE `40001` when the Postgres provider is added.

**Consequences.** The SQL Server migration set is generated by `dotnet ef`. The DSQL
migration set cannot be: one DDL statement per transaction, asynchronous index builds and
`NOT VALID` constraints need hand-written, idempotent SQL (see ADR-0010).

## ADR-0010: SQL Server provider in Phase 1, Postgres provider with Aurora DSQL in Phase 6

**Context.** The stack asks for a `Database:Provider` switch with one migration set per
provider. Phase 1 only needs SQL Server, and ADR-0009 shows that the DSQL migration set is
custom work that belongs with the DSQL cluster.

**Decision.** `Database:Provider` is read and validated now. `SqlServer` is implemented,
with migrations under `Persistence/Migrations/SqlServer`. `Postgres` is a recognised value
that fails fast at startup with a message pointing to Phase 6, where the Npgsql provider,
its migration set and the Testcontainers PostgreSQL tests are added together.

**Consequences.** Nothing can silently run against the wrong provider. Portability rests
on the rules in ADR-0009 until Phase 6 proves it with a second migration set.

## ADR-0011: Migrations and seeding run as a one-shot container

**Context.** `docker compose up` must migrate and seed by itself. Migrating inside API
startup would also run on every Lambda cold start in AWS.

**Decision.** The API image has a `--migrate` mode that applies migrations, seeds when
`Seed:Enabled` is true, and exits. Compose runs it as the `db-migrate` service, and `api`
starts only after it completes successfully. Seeding inserts rows that are missing by id,
so running it again changes nothing.

**Consequences.** The API never changes the schema while serving. One image serves both
roles, so there is no extra project to deploy. The same mode can back the migration job in
Phase 6.

## ADR-0012: JWT signing key and demo passwords

**Context.** The only values Jorge must supply are the LocalStack token, the SQL Server
password and an optional Anthropic key, and no secret may be committed.

**Decision.** With `Jwt:SigningKey` empty, the API generates a random key at startup in
the Development environment and refuses to start in any other environment. The five demo
users share one password taken from `SEED_USER_PASSWORD`, with a documented default in
`docker-compose.yml`. Passwords are stored as PBKDF2-HMAC-SHA256 hashes (210,000
iterations) using the base class library, so no extra dependency is needed.

**Consequences.** Local tokens stop working when the API restarts and the browser returns
to the login page. Running more than one local API replica would need a shared key. In
AWS the key comes from SSM Parameter Store (Phase 6). The demo password protects invented
data only.

## ADR-0013: Traefik routes from a file, not from the Docker socket

**Context.** Traefik is the local front door. Its Docker provider needs the Docker socket,
which is root-equivalent access to the host.

**Decision.** Routes, the rate limit and the JWT-check example (forwardAuth to
`/api/auth/verify` on `/api/admin`) live in `infra/local/traefik/dynamic.yml`. Only
LocalStack mounts the Docker socket, because it needs it to run Lambda containers.

**Consequences.** Routing is reviewable in one file and the front door has no host access.
A new service needs a line in that file. The API serves its routes under `/api` itself
(and health at both `/health/*` and `/api/health/*`), so Traefik and later CloudFront
forward paths without rewriting them.

## ADR-0014: Minimal APIs, read stores and the local database login

**Context.** The API style had to be chosen once and kept.

**Decision.** Minimal APIs grouped per feature under `Endpoints/`. Read-only list routes
use read-store interfaces in Application that return DTOs from Contracts; use cases with
rules (login) are handler classes. Every route outside login, health and OpenAPI requires
a role policy. Locally the API connects as `sa`, which is acceptable only because the
database is a throwaway container; AWS uses IAM tokens.

**Consequences.** Endpoints stay thin and the same Application code will serve the Lambda
workers. The web app keeps its session in `sessionStorage`, which ends with the tab.

## ADR-0015: The `.env` deny rule in `.claude/settings.json` names real env files only

**Context.** The deny list held `Read(./.env)` and `Read(./.env.*)`. The wildcard also
matched `.env.example`, so Claude Code could neither read nor edit the one env file that is
meant to be committed, and `.env.example` fell behind `docker-compose.yml` by two
variables (`SEED_USER_PASSWORD`, `JWT_SIGNING_KEY`).

**Decision.** Jorge replaced the wildcard in commit `b4cf747` (requested in the PR #3
review). The deny list now holds `Read(./.env)`, `Read(./.env.local)`,
`Read(./.env.*.local)`, `Read(./.env.development)` and `Read(./.env.production)`. Claude
Code did not make this edit: a change that loosens the rules governing its own session is
committed by a person.

**Consequences.** `.env.example` is readable and editable again, and it lists every
variable the compose file reads. Real env files stay unreadable. A new env file with a
name outside that list (for example `.env.staging`) is not covered, so add its name to the
deny list before creating it.

## ADR-0016: Sample PDFs come from a dependency-free Node script

**Context.** Phase 2 needs three readable CTR-1042 documents and one corrupt PDF, for
tests, the UI and incident INC-017. Binary files that nobody can regenerate drift from the
story.

**Decision.** `scripts/generate-sample-documents.mjs` writes the four files in
`samples/documents` by hand-assembling PDF 1.4 objects (Helvetica, one page, "Label: value"
lines). It has no dependencies and its output is byte-for-byte repeatable, so the PDFs are
committed and `make samples` reproduces them. The corrupt file has a valid `%PDF-` header
and a garbled body, so it passes the API's upload validation and fails in the worker.

**Consequences.** The generator is Node because the web toolchain already requires it. The
deterministic extractor is tested against these exact layouts and is not a general parser.

## ADR-0017: Deterministic extractor with PdfPig behind `IDocumentExtractor`

**Context.** The default extraction provider has to work offline and give the same answer
every time.

**Decision.** `DeterministicDocumentExtractor` (Application) takes page text from
`IPdfTextReader` and applies label rules per document type. `PdfPigTextReader`
(Infrastructure) is the only code that touches PdfPig 0.1.16 and turns any parser failure
into `DocumentUnreadableException`. `ExtractedDocumentValidator` rejects results without a
known document type, a document reference, a contract reference or a quantity. `Extraction:Provider=Claude` throws `NotSupportedException`
until Phase 3 adds that provider.

**Consequences.** This is structured field extraction, not retrieval. A document whose
labels differ from the fixtures fails validation and takes the retry path, which is what
the support lab needs.

## ADR-0018: Storage key layout and what the API writes on upload

**Decision.** Objects are stored as `incoming/{submissionId}/{documentId}.pdf`; the worker
parses both ids back from the key, so the S3 event needs no extra metadata. `POST
/api/submissions` writes the submission and documents to SQL Server, then a `RECEIVED`
ledger item, then the object, then appends an `Upload` attempt without touching the
status. Writing the ledger item before the object means the worker never sees an object
without a ledger item.

**Consequences.** If S3 rejects the object the API answers 503 and the document stays
`RECEIVED` with no upload attempt. Nothing cleans that up yet; the reconciliation job in
Phase 6 is the place for it.

## ADR-0019: Ledger item shape, attempt trail and `NEEDS_ATTENTION`

**Decision.** `settledesk-ledger` holds one item per document (partition key
`documentId`). Every stage appends to an `attempts` list with `list_append(if_not_exists(...))`
in a single `UpdateItem`, so concurrent writers do not lose entries. A failed extraction
records the SQS `ApproximateReceiveCount` and the error, then rethrows so the message is
reported in `batchItemFailures`. When the receive count reaches `Pipeline:MaxReceiveCount`
(3, equal to the queue's `maxReceiveCount`), the same write sets `NEEDS_ATTENTION`. SQS
moves the message to `ingest-dlq` on the next receive.

An idempotency key (SHA-256 of bucket, key, version or ETag, and stage) is stored with
each extraction. Phase 2 stores it; Phase 3 enforces it, so a redelivered S3 event
currently extracts again.

**Consequences.** The status can read `NEEDS_ATTENTION` up to one visibility timeout
before the message is visible in the DLQ. The two numbers must stay equal; both come from
configuration and the bootstrap script.

## ADR-0020: Lambda timeout 10 s, visibility timeout 65 s, batch size 5

**Decision.** The extract function gets a 10 s timeout and 512 MB. `ingest-queue` and
`match-queue` use a 65 s visibility timeout (AWS asks for at least six times the function
timeout; five seconds are added for the batch window). The event source mapping uses
batch size 5 with `ReportBatchItemFailures`.

**Consequences.** A document that cannot be read takes a little over two minutes to reach
the DLQ locally (three receives, two visibility timeouts). The UI shows "Attempt n of 3
failed. Trying again." in between.

## ADR-0021: The bootstrap image packages and deploys the extract Lambda

**Context.** `docker compose up` has to deploy the Lambda to LocalStack without a .NET SDK
on the host.

**Decision.** `infra/local/bootstrap/Dockerfile` is multi-stage: the SDK stage runs the
`PackageLambda` target of `SettleDesk.Workers.Extract` (publish for `linux-x64`,
framework-dependent, zipped to `extract.zip`), and the final stage is the pinned AWS CLI
image with the zip and `bootstrap.sh`. The script is idempotent: it creates or updates the
bucket, both queue pairs with redrive policies, three DynamoDB tables, the function
(`dotnet10`), the event source mapping and the S3 notification for `incoming/`.

**Consequences.** Changing worker code needs `docker compose up --build`. The match and
reconcile functions will reuse the same stage in later phases.

## ADR-0022: LocalStack tests skip without a token, with an endpoint override

**Context.** The pinned `localstack/localstack:2026.11.2` image needs
`LOCALSTACK_AUTH_TOKEN`. The machine this phase was built on has none.

**Decision.** `LocalStackFixture` starts the pinned image through Testcontainers when
`LOCALSTACK_AUTH_TOKEN` is set. When `SETTLEDESK_TEST_AWS_ENDPOINT` is set it uses that
endpoint instead. With neither, the three pipeline tests report as skipped with a reason
(`Assert.SkipWhen`) instead of failing or silently passing. The tests run the handler
in-process against real S3, SQS and DynamoDB APIs and act as the event source mapping
themselves; they do not deploy a Lambda.

**Consequences.** In Phase 2 these tests passed only against the token-free community
image `localstack/localstack:4.4.0`, which is not the pinned version. CI (Phase 6) must
provide the token as a secret so the pinned image is used.

## ADR-0023: Live status by polling

**Decision.** The Upload and Document review pages poll `GET /api/submissions/{id}` and
`GET /api/documents/{id}` every 2 s (`POLL_INTERVAL_MS`) and stop when every document is in
a settled status. No WebSocket or server-sent events.

**Consequences.** One small request per open page every two seconds while work is in
flight, nothing once it settles. Good enough for a desk tool, and it works unchanged
behind CloudFront and a Lambda Function URL, which do not hold connections open.

## ADR-0024: The Claude extractor uses the official C# SDK and structured outputs

**Context.** `Extraction:Provider=Claude` has to return the same `ExtractedDocument` as
the deterministic extractor, with schema validation and retries, and must never be called
for real in tests or CI.

**Decision.** `ClaudeDocumentExtractor` (Infrastructure) calls the Messages API through
the official `Anthropic` package, 13.19.0. The PDF text comes from the same
`PdfPigTextReader` the deterministic extractor uses, so the model receives text, not the
file. The request asks for a JSON object that follows `ExtractionSchema` (structured
output, effort low). The answer is parsed and passed through the same
`ExtractedDocumentValidator`. When it does not parse or does not validate, the extractor
sends one follow-up turn with the validation errors, up to `Extraction:Claude:MaxAttempts`
(3). The model id comes from `ANTHROPIC_MODEL` (default `claude-haiku-5-5`), the key from
`ANTHROPIC_API_KEY`. The three prompts are files under `Extraction/Prompts`, embedded in
the assembly. Transport retries (429, 5xx) are the SDK's own. The client is built lazily,
so a missing key fails the first extraction with a clear message, not the start of the
process.

**Consequences.** Tests give the SDK an `HttpClient` with a stub handler and assert on the
request and on canned responses; no test reaches the network. Nothing outside
Infrastructure knows which provider runs. A real call has not been made: there is no key
on this machine. The README documents the manual smoke run.

## ADR-0025: Idempotency by claim, lease and completion

**Context.** S3 notifications and SQS deliver at least once. Phase 2 stored the
idempotency key (ADR-0019) without enforcing it.

**Decision.** `IIdempotencyStore` has three calls. `TryBegin` does a conditional put on
`settledesk-idempotency` for the key SHA-256(bucket + key + ETag + stage). The put succeeds
when the item does not exist or when it is `IN_PROGRESS` with an expired lease (60 s). An
existing `COMPLETED` item means a duplicate: the handler adds one to
`settledesk_idempotency_rejections_total` (tag `stage`), logs, and returns success so the
message is deleted. An existing `IN_PROGRESS` item with a live lease means another
delivery is working on it: the handler throws `WorkInProgressException`, the function
reports that message as a batch item failure, and nothing is written to the ledger.
`Complete` marks the item `COMPLETED` when the stage is done; `Release` deletes the claim
when the stage fails, so the retry can run. Items expire through the `expiresAt` TTL
attribute after 7 days (`Aws:IdempotencyTtlHours`).

The claim is taken before the first ledger write of the stage. Both the extract and the
match stage use it.

**Consequences.** A redelivered message does not extract or match twice. A worker that
dies mid-stage blocks retries for at most the lease. A document whose object is missing
stays `RECEIVED` with a failed attempt, because the claim comes before the `EXTRACTING`
write.

## ADR-0026: The unique index on invoice reference and issuer is the last guard

**Decision.** `invoices` has a unique index on (`Reference`, `IssuerKey`). `IssuerKey` is
the counterparty id when the issuer is known, otherwise `name:<NORMALIZED NAME>`. The
match stage writes the invoice, its discrepancies, the settlement line and the audit
entry in one transaction. A unique violation (SQL Server errors 2601 and 2627) is not an
error: the repository reports "already exists", the handler counts an idempotency
rejection and completes the document.

**Consequences.** Even if the idempotency table loses an item (TTL, a wiped LocalStack),
the same invoice from the same counterparty cannot be written twice. The same reference
from two different issuers is allowed.

## ADR-0027: Matching rules

**Decision.** The rules are pure functions in `SettleDesk.Domain.Settlement`
(`ContractResolver`, `DeliverySelector`, `InvoiceMatcher`), configured by `MatchingPolicy`
(`Matching:TolerancePercent`, default 0.5; `Matching:DateWindowDays`, default 120).

- The contract is found by the reference on the invoice. Without one, by seller name,
  commodity and a date within the window, and only when exactly one contract fits. No
  contract gives a `MissingContract` discrepancy.
- The invoiced quantity is compared with the realized quantity of the delivery. While the
  delivery is still `Pending` it is compared with the planned quantity, and the result is
  provisional.
- The invoiced amount is compared with invoiced quantity times the contract unit price.
- A difference within the tolerance, boundary included, matches. Anything above gives a
  `QuantityMismatch` or `AmountMismatch` discrepancy.
- No discrepancy: the invoice is `Matched` and the document `COMPLETED`. Any discrepancy:
  the invoice is `Held` and the document `NEEDS_ATTENTION`.
- Bills of lading and packing lists complete the match stage without creating anything.

When the shipper realizes a delivery, every invoice on it that is not released is
evaluated again in the same transaction. That is how the 392 of 400 bags example turns a
`Matched` invoice into a `Held` one with a `QuantityMismatch`.

**Consequences.** An analyst can release only when every discrepancy is resolved, and
resolving needs a note. Releasing sets the document back to `COMPLETED`. Every one of
these steps writes an audit entry with the actor.

## ADR-0028: The match Lambda reaches SQL Server over the compose network

**Decision.** `bootstrap.sh` deploys `settledesk-match` the same way as the extract
function (shared `ensure_function` and `ensure_mapping`), with a 30 s timeout and a
`match-queue` visibility timeout of 185 s. Function environments are written as JSON files
because a connection string holds commas and semicolons; the files are deleted and never
logged. LocalStack gets `LAMBDA_DOCKER_NETWORK=settledesk_default` so Lambda containers
can resolve `sqlserver`. `bootstrap` now waits for `db-migrate`.

**Consequences.** The database password and, when set, the Claude key are in the local
function configuration. That is acceptable for LocalStack only; in AWS (Phase 6) they come
from IAM authentication and Secrets Manager or SSM.

## ADR-0029: `EXTRACTED` is no longer a final status in the UI

**Decision.** The pages keep polling until a document is `COMPLETED`, `NEEDS_ATTENTION`
or `QUARANTINED`. `EXTRACTED` shows as work in progress, because matching follows.

## ADR-0030: One database per settlement API test

**Decision.** `SettlementApiTests` create a fresh database for each test
(`SqlServerFixture.CreateDatabaseAsync`) on the shared SQL Server container, because the
tests realize the same seeded delivery and write the same invoice.

## ADR-0031: OpenTelemetry for metrics, with a pre-release Prometheus exporter

**Context.** The API must expose `/metrics` with request rate, latency histograms and the
5xx rate. ASP.NET Core, Kestrel, EF Core and SqlClient already publish those numbers
through `System.Diagnostics.Metrics`.

**Decision.** The API and the ops-exporter use the OpenTelemetry SDK and serve `/metrics`
with `OpenTelemetry.Exporter.Prometheus.AspNetCore`. That package has only ever shipped
pre-release versions; 1.21.0-beta.1 is pinned, and it is the one pre-release dependency in
the solution. `/metrics` is on the API's own port and outside `/api`, so Traefik does not
route to it and it needs no token.

**Alternatives.** `prometheus-net` is stable but is a second metrics API next to the one
the framework uses. Pushing the API's metrics over OTLP as well would lose the `up` signal
that a scrape gives for free.

## ADR-0032: Worker metrics behind `IMetrics`: OTLP push locally, EMF in AWS

**Context.** A Lambda function cannot be scraped, and it is frozen between invocations.

**Decision.** Application code counts through `IMetrics` (`Count`, `RecordSeconds`,
`Flush`). `Metrics:Provider` selects the implementation: `Otlp` (local) records to a
`Meter` that the OpenTelemetry SDK exports to Prometheus' OTLP receiver
(`--web.enable-otlp-receiver`); `Emf` writes CloudWatch Embedded Metric Format lines to
stdout; `None` records nowhere. Each function calls `Flush` at the end of every
invocation, and a failed flush is logged and never fails the batch. Temporality is
cumulative. Each execution environment reports under its own `service.instance.id`, so two
warm copies of a function are two series and not one series that jumps backwards. At cold
start a function reports its counters at zero, so the first failure is a rise from 0 to 1;
without that, a counter that first appears at 1 is invisible to `increase()` and the alert
would miss the first event.

**Consequences.** Prometheus maps `service.name` to `job` and the instance id to
`instance`; counters gain `_total` and durations `_seconds`. One short series per
execution environment is acceptable locally. The EMF writer is covered by unit tests and
has not run in AWS (Phase 6).

## ADR-0033: Ledger statistics by scan, and message age read from the ledger

**Context.** The ops-exporter must expose ledger status counts and the age of the oldest
message. SQS has no API for the oldest message age (CloudWatch computes
`ApproximateAgeOfOldestMessage`); receiving a message to read its timestamp would use up
one of its three deliveries.

**Decision.** Every 15 seconds the ops-exporter scans the ledger table and counts items
per status. `settledesk_queue_oldest_message_age_seconds` is the age of the oldest
document still waiting for the stage a queue feeds: `RECEIVED` or `EXTRACTING` for
`ingest-queue`, `EXTRACTED` or `MATCHING` for `match-queue`. Queue depths come from
`GetQueueAttributes`.

**Consequences.** A scan is fine for a local table of hundreds of items. In AWS the
queue age comes from CloudWatch and the counts from a status index or a counter item; that
is decided with the Terraform in Phase 6. The age measures what a user cares about (how
long a document has waited) and keeps growing if a message is lost, which a queue metric
would not show.

## ADR-0034: Loki and Tempo run without a container healthcheck

**Context.** Every service should have a healthcheck. The Loki and Tempo images contain
the binary and nothing else: no shell, no `wget`, no `curl`.

**Decision.** Those two services have no healthcheck, and the services that need them
wait with `condition: service_started`. Prometheus scrapes Loki, so `/targets` shows its
health. Alloy has `bash` only; its healthcheck reads `/-/ready` through `/dev/tcp`.

**Alternatives.** A custom image that adds a probe binary means building and pinning one
more image for a check that Prometheus already performs.

## ADR-0035: Alert rules are Grafana-managed and notify through Alertmanager

**Decision.** The alert rules are Grafana alert rules provisioned from
`obs/grafana/provisioning/alerting/rules.yml`, because the acceptance check asks for each
rule to exist in Grafana. Grafana sends firing alerts to the Alertmanager container through
a provisioned contact point; Alertmanager does grouping and would do routing to people. It
has one receiver with no integration, since nothing outside the machine should be
notified. Every rule carries `runbook_url`, pointing at the file on `main` in GitHub, and
`dashboard_url`. Rules have no `__dashboardUid__` annotation: Grafana rejects it without a
`__panelId__`, and panel ids are an output of the dashboard files.

**Consequences.** The rules are not in Prometheus, so Prometheus' own `/alerts` page is
empty; look in Grafana or Alertmanager. A runbook link resolves on GitHub once the phase's
PR is merged; a test checks that every linked file exists in the repository.

## ADR-0036: Logs through Alloy, ids as structured metadata, and how far a trace reaches

**Decision.** Alloy reads container logs through the Docker socket (read-only) and sends
them to Loki with the labels `service`, `level` and `container`. From each JSON line it
lifts `documentId`, `submissionId` and `traceId` into Loki structured metadata, not
labels: they have one value per document and would create a stream each. The handlers
open a log scope with both ids, so every line written while a document is processed
carries them; `{service=~".+"} | documentId="<id>"` returns the API and both workers. A
derived field on `documentId` opens the Ingest pipeline dashboard for that document, which
is the jump from a spike to its logs.

The extract function puts its trace context on the message to `match-queue`
(`DocumentExtractedMessage.TraceParent`), so extract and match share a trace id. The API
request that uploaded the file is a separate trace: an S3 notification carries no trace
context, and writing one into object metadata was judged not worth a second S3 call per
message. The document id joins the two.

**Consequences.** Mounting the Docker socket into Alloy is a local-only choice. The
functions run in containers that LocalStack starts; their output reaches Loki only if
Alloy can see those containers, which is unverified with the pinned LocalStack image (see
`docs/PROGRESS.md`).

## ADR-0037: Tempo 2.10 behind the `tracing` profile

**Decision.** Tracing is off by default: `TRACING_OTLP_ENDPOINT` is empty and no trace
exporter is registered. `make up-tracing` starts Tempo and points the API and the workers
at it. Tempo is pinned to 2.10.10, the last 2.x: it runs as one process with a local
directory. Tempo 3 changed the architecture of the single binary, and learning it buys
nothing for an optional local profile.

## ADR-0038: Dashboards are JSON files written for this system

**Decision.** The five dashboards in `obs/grafana/dashboards` are provisioned read-only
(`editable: false`) into the folder SettleDesk with fixed uids, which alert annotations,
runbooks and derived fields link to. Each panel has a description that says what the
number means and which alert watches it. Log panels show `service: message` and keep the
raw JSON line in the details. The Reconciliation dashboard shows the desk's state
(invoices, discrepancies, documents that need a person); the panels for the nightly run
are added with the state machine in Phase 6.

## ADR-0039: Practice failures are flags in DynamoDB, behind `Lab:Enabled`

**Context.** Phase 5 needs failures that can be switched on and off while the system
runs: a delay in the extract function, slow SQL and an API that throws. The API runs in
a container and the workers run as Lambda functions, so an environment variable or an
in-memory switch reaches only one of them.

**Decision.** The switches are one item in a DynamoDB table, `settledesk-lab`, which the
local bootstrap creates. Code reads it through `ILabFlags`, cached for 2 seconds; a read
that fails means "all off", so the lab can never be the reason real work fails. The reader
is only registered when `Lab:Enabled` is `true`. Docker Compose sets it for the local
stack; the default is `false`, and the Terraform of Phase 6 will not set it. With it off,
`NoLabFlags` is registered, the fault middleware and the slow-SQL decorator are not added,
and nothing reads the table.

**Consequences.** A flag takes up to 2 seconds to reach every process. The lab code ships
in the production assemblies but is unreachable without the setting. There is no lab in
AWS, which is deliberate: failures are practised locally.

## ADR-0040: A stage cut off by the function deadline is a failed attempt

**Context.** The workers cancel their work 2 seconds before the Lambda timeout. Until
Phase 5 a cancellation left no trace: no ledger attempt, no failure metric. A timeout was
then invisible to `lambda-error-rate-high` and the document's attempts showed a gap.

**Decision.** Both stage handlers now treat cancellation like any other failure: they
write a failed attempt ("Timeout: the stage did not finish before the function's
deadline."), count it in `settledesk_documents_failed_total`, give the idempotency claim
back, and after the third delivery set `NEEDS_ATTENTION`. The record is written with a
fresh token and a budget of 1.5 seconds (`StageDeadline`), inside the 2 seconds the
worker keeps in reserve.

**Consequences.** A timeout shows up in the same places as an exception. If even the
1.5 seconds are not enough, Lambda kills the function and SQS redelivers; the gap is then
visible as a delivery without an attempt.

## ADR-0041: How each practice failure is produced

**Decision.**

| Failure | How | Alert it drives |
| --- | --- | --- |
| Poison message | A file with a PDF header and no PDF body is put under `incoming/`, with its ledger item, as an upload would | `ingest-dlq-not-empty` |
| Lambda timeout | Flag `extractDelaySeconds`: the extract stage waits longer than the function may run | `lambda-error-rate-high` |
| Slow SQL | Flag `slowSqlMilliseconds`: a decorator on `ISettlementReadStore` runs `WAITFOR DELAY` before each read (SQL Server only) | `api-p95-latency-high` |
| Queue backlog | The event source mapping of the extract function is disabled through the Lambda API, and valid documents are uploaded | `queue-oldest-message-age-high` |
| Duplicate delivery | One document is sent through the pipeline, then its match message is sent again (6 times by default, above the alert's threshold of 5) | `idempotency-rejections-spike` |
| Bad deploy | Flag `apiFault`: a middleware throws on every `/api` route except sign-in, health and `/api/admin` | `api-5xx-rate-high` |

The backlog pauses the consumer and does not make the function fail, because a failing
function uses up deliveries and fills the dead-letter queue, which is a different
incident. `WAITFOR` takes a literal and not a parameter; the statement is built from an
integer clamped to 30 seconds and nothing else. The bad deploy spares `/api/admin` so the
operator can still work while it is on.

Slow SQL and the bad deploy are only seen when somebody calls the API. While either flag
is on, the failure injector signs in as the operator and reads `GET /api/invoices` four
times per second (`TrafficGenerator`). Without it, an idle local stack would never cross
the latency or error-rate thresholds.

## ADR-0042: The failure injector sits behind Traefik's token check

**Context.** The Lab page calls the failure injector from the browser. The injector must
not be open to anyone on the network, and giving it its own copy of the JWT validation
would duplicate the API's key handling.

**Decision.** Traefik routes `/lab-api` to the injector through the existing `require-jwt`
forwardAuth middleware, which asks the API to verify the token and copies `X-User-Role`
from the API's answer onto the request (replacing anything the caller sent). The injector
answers only when that header says `Operator`. It publishes no host port and refuses to
start unless `Lab:Enabled` is `true`.

**Consequences.** Inside the compose network the injector trusts a header, so another
container could call it directly. That is accepted for a local practice tool.

## ADR-0043: Redrive and rerun are idempotent by run id, and every operator action is in the ledger

**Decision.** The two admin endpoints that start work need an `Idempotency-Key` header
holding a GUID the client makes once per click. That GUID is the run id. Without it the
API answers 400 and does nothing.

`POST /api/admin/dead-letters/{queue}/redrive` also needs the word `REDRIVE` in the body.
The run id is claimed in the idempotency table (`redrive:<dlq>:<runId>`) before anything
moves; the same request a second time moves nothing and answers `alreadyRun: true`. A run
that fails half way gives its claim back, so the same id finishes the rest.

`POST /api/admin/documents/{id}/rerun` claims `rerun:<documentId>:<runId>` before it
removes a dead letter, sends a message or writes to the ledger. The same key a second time
(a double click, a retry after a timeout, a script run twice, two operators replaying one
request) sends nothing and writes nothing, and answers 200 with `alreadyRun: true` and the
queue the first run sent to, read back from the `Rerun` attempt that carries the run id. A
rerun that fails gives its claim back. A new key is a new decision and reruns again; the
stage's own idempotency key still stops a second invoice. The operator console keeps one
key per click, and keeps it while the outcome is unknown, so a retry repeats the same rerun.
*Added after Jorge's review of PR #13: rerun had no key, and only the console's busy flag
stood between a double click and two messages.*

The run id was first sent in the redrive body. It moved to the header so that both
endpoints follow one rule, the one the build prompt gives for job-triggering endpoints, and
a client cannot forget it in one place and not the other. The confirmation word stays in
the body because it is input from a person, not a property of the request.

Quarantine takes no key: it is idempotent by its outcome (asking twice changes nothing
more). The lab endpoints under `/lab-api` take none either. Their switches set a state, and
the ones that upload practice documents are meant to add more each time they are called. Each message is sent to the source
queue first and deleted from the dead-letter queue second. Should the process stop in
between, the message exists twice and the stage's own idempotency key drops the copy,
which is why no redrive, however often it is repeated, can make a second invoice.

Redrive, rerun and quarantine each add an attempt to the document's ledger item (stages
`Redrive`, `Rerun`, `Quarantine`) with a note naming the run id, the operator and the
reason. A redrive or rerun moves a `NEEDS_ATTENTION` document back to the status it waits
in (`RECEIVED` or `EXTRACTED`). Quarantine moves the file from `incoming/` to
`quarantine/`, removes the document's dead-letter messages and ends at `QUARANTINED`.

The API moves messages itself (receive, send, delete) and does not use SQS
`StartMessageMoveTask`, because the ledger must record each document and the task gives
no per-message hook.

**Consequences.** Browsing a dead-letter queue receives its messages with a short
visibility timeout and releases them, so two operators looking at the same second may
each see part of the list. At most 500 messages are handled per call.

## ADR-0044: `Microsoft.Bcl.Cryptography` is pinned above what its parents ask for

**Context.** On 2026-12-10 advisory GHSA-jhxf-6qff-p2jg (high) was published for
`Microsoft.Bcl.Cryptography` 10.0.0 to 10.0.15. `Microsoft.IdentityModel.Tokens` 8.19.2
asks for 10.0.2, and warnings are errors here, so the restore failed.

**Decision.** `SettleDesk.Infrastructure` references the package directly at 10.0.16, the
first patched version, which lifts it for every project that uses Infrastructure.

**Consequences.** Remove the direct reference once the IdentityModel packages ask for a
patched version themselves.

## ADR-0045: Playwright end-to-end tests live in `tests/e2e` and run against the running stack

**Context.** The main flow (upload, confirm the delivery, resolve the mismatch, release the
invoice) crosses the web app, the API, both workers and the database. Only a browser test
against the whole stack covers it. The stack has no .NET or Node on the host.

**Decision.** A small Node project in `tests/e2e` with `@playwright/test`, apart from `web/`
so the Angular toolchain and the browser tests do not share dependencies. It does not start
anything: it runs against a stack that is already up (`SETTLEDESK_URL`, default
`http://localhost`). `make e2e-docker` runs it in Microsoft's Playwright image of the same
version, which carries the browsers. One worker, no retries.

**Consequences.** The main flow uploads INV-8841 and realizes the CTR-1042 delivery, so it
needs a fresh database and is not expected to pass twice on the same data. It
is not part of `make verify`, which has no running stack. CI for it comes with Phase 6.

## ADR-0046: Grafana resends firing alerts to Alertmanager every 2 minutes

**Context.** In the first Phase 5 drill two alerts left Alertmanager while Grafana still showed
them firing. Grafana hands an alert to an external Alertmanager with an end time a few minutes
ahead and has to send it again before that time passes. The notification policy had
`repeat_interval: 1h`, so nothing was resent in time and Alertmanager expired the alerts after
about 5 minutes.

**Decision.** `repeat_interval: 2m` in Grafana's notification policy. In the second drill
`lambda-error-rate-high` stayed listed in Alertmanager for as long as Grafana showed it firing.

**Consequences.** The value is a heartbeat between the two, not a notification frequency: how
often a person would be told is Alertmanager's own `repeat_interval` (1 h, and the lab receiver
has no integration). A deployment that lets Grafana notify people directly would set it back.

## ADR-0047: The consumer control only updates a mapping whose state differs

**Context.** The backlog failure pauses a queue's consumer by disabling the Lambda event source
mapping, and the lab reset enables all of them. In LocalStack 4.4.0 the reset's update of the match
mapping, which was enabled and had never been touched, left it disabled, so the reset stopped
the consumer that had not been paused.

**Decision.** `LambdaConsumerControl` reads the mappings first and updates only those in the
other state. Reset twice in a row leaves both consumers enabled (checked in the drill).

**Consequences.** One more read per switch. Against AWS the no-op update would have been
harmless; the code no longer depends on that.

## ADR-0048: The reconciliation is a pure comparison, and its report is one row

**Context.** Phase 6 asks for a nightly run that compares settlements, deliveries and
invoices and writes a report of the leftovers that still need a person.

**Decision.** `Reconciler.FindLeftovers` in the Domain is a pure function over a snapshot
(invoices, settlement lines, deliveries, documents of the ledger) and a policy. It returns
leftovers of eight kinds: held invoice, unreleased invoice, released without a settlement
line, settlement line mismatch, orphan settlement line, delivered and not invoiced, delivery
overdue, stuck document. The policy has three numbers (`Reconciliation:ReleaseAfterHours`
48, `DeliveryOverdueAfterDays` 3, `StuckAfterMinutes` 60). The report is one row in
`reconciliation_reports` with the leftovers as JSON text in one column.

**Consequences.** The rules are unit tested without a database. A report is read and
written whole, so one column is enough and it works the same on SQL Server and Aurora DSQL
(which has no JSON column type). Nobody can query "all reports that mention INV-8841" in
SQL; the UI filters in the browser.

## ADR-0049: One reconcile function with three actions, and the run id is the execution name

**Context.** The state machine has to reconcile, report, retry and catch. Step Functions
retries a task, so a step can run twice.

**Decision.** `infra/statemachine/reconcile.asl.json` has `Reconcile` then `Report`, each
with a retry (2 attempts, 5 s, backoff 2) and a catch to `RecordFailure`, which ends in a
`Fail` state. All three tasks invoke the same Lambda with `action` set to `reconcile`,
`report` or `fail`. The run id is `$$.Execution.Name`, and `reconciliation_reports.RunId`
has a unique index. Every action first looks for the report of its run id, so a retried step
finds its own row and changes nothing. The same file is used by the local bootstrap and by
Terraform; `${reconcile_function_arn}` is the only placeholder.

**Consequences.** One function, one IAM role and one package instead of three. A failed
run still leaves a report with the reason, which the UI shows. The manual trigger
(`POST /api/admin/reconciliation/run`, Operator, `Idempotency-Key` required) names the
execution `manual-<key>`, so the same key never starts a second run (ADR-0043 pattern).

## ADR-0050: The Postgres migration set is hand-written SQL, applied by our own migrator

**Context.** Aurora DSQL is PostgreSQL compatible with limits: one DDL statement per
transaction, no foreign keys, no sequences, indexes are created with `CREATE INDEX ASYNC`.
EF Core migrations for Npgsql generate statements DSQL rejects.

**Decision.** `Persistence/Migrations/Postgres/*.sql` is written by hand to mirror the SQL
Server model (same table and column names). `PostgresSchemaMigrator` applies each script
once, one statement per transaction, records it in `schema_migrations`, replaces
`{{ASYNC}}` with `ASYNC` on DSQL only, and retries on serialization conflicts (40001,
OC000, OC001). Every statement is `IF NOT EXISTS`, so a half-applied script can run again.
`Database:Provider=Postgres` without `Database:Dsql:Endpoint` is plain PostgreSQL, used by
the Testcontainers tests (`postgres:16.16-bookworm`, the major version DSQL is compatible
with).

**Consequences.** Two migration sets to keep in step. `PostgresProviderTests` fails when a
table, column or unique index of the EF model is missing from the hand-written schema. The
tests run against PostgreSQL, not against DSQL: DSQL-only behaviour (async index builds,
optimistic concurrency errors, IAM tokens) is not verified until a cluster exists.

## ADR-0051: Without foreign keys, the application checks references before it saves

**Context.** Aurora DSQL does not enforce foreign keys. The build prompt asks for the
checks in the application layer, with tests that prove them.

**Decision.** `ReferenceGuardInterceptor` is added to the DbContext on the Postgres
provider. Before a save it reads the foreign keys from the EF model: an added or changed
row must point at a row that exists (or is added in the same save), and a deleted row must
have nothing pointing at it. A violation throws `DbUpdateException` and nothing is written.

**Consequences.** One place, driven by the model, so a new relationship is covered without
new code. It costs one query per reference. It is a check then a write, so two concurrent
transactions can still race where a database constraint would not; the reconciliation
reports orphan settlement lines for that reason. `PostgresProviderTests` proves the refusal
and also shows that the same insert succeeds without the guard.

## ADR-0052: Aurora DSQL through the official EF Core adapter, with the admin role for now

**Context.** DSQL authenticates with short-lived IAM tokens and rejects some statements EF
Core sends (isolation levels, savepoints).

**Decision.** With `Database:Dsql:Endpoint` set, the hosts use
`Amazon.AuroraDsql.EntityFrameworkCore` 1.0.0 (`AddDsqlDataSource`, `UseDsql`), which signs
the tokens and retries on optimistic concurrency conflicts. All functions connect as the
`admin` role with `dsql:DbConnectAdmin`.

**Consequences.** The adapter is built against EF Core 9; a test builds the model and a
query through it on EF Core 10 without a connection, which is all that can be checked
without a cluster. A database role per function with `dsql:DbConnect` is the least
privilege end state and is listed as follow-up work.

## ADR-0053: Secrets come from SSM Parameter Store at start-up

**Context.** The cloud deployment keeps the JWT signing key, the seed password and the
Claude key as SecureString parameters, not in Lambda environment variables and not in
Secrets Manager (which bills per secret).

**Decision.** When `Secrets:SsmPrefix` is set, `SsmSecrets.LoadAsync` reads the parameters
under the prefix once at start-up and adds them to configuration: `jwt-signing-key` to
`Jwt:SigningKey`, `seed-user-password` to `Seed:UserPassword`, `anthropic-api-key` to
`ANTHROPIC_API_KEY`. Locally the prefix is empty and nothing is read.

**Consequences.** Terraform creates the parameters with generated values and never prints
them. A rotated secret is picked up on the next cold start. Each function's role can read
only the parameters it needs.

## ADR-0054: The API runs on Lambda behind CloudFront with the token in a second header

**Context.** The Function URL uses `AWS_IAM` auth and CloudFront signs requests with origin
access control. That signature replaces the `Authorization` header, and for POST and PUT
it needs the body hash from the client in `x-amz-content-sha256`.

**Decision.** `AddAWSLambdaHosting(LambdaEventSource.HttpApi)` lets the same `Program.cs`
run in Kestrel and on Lambda. The web app sends the JWT in `Authorization` and in
`X-SettleDesk-Authorization`; the API reads the second when the first is not a bearer
token. On HTTPS the web app adds `x-amz-content-sha256` to requests with a body. The
migrate function is the same package with `SettleDesk__Mode=Migrate`.

**Consequences.** Nothing but CloudFront can call the Function URL. The extra header and
the hash are untested against real CloudFront until the first deploy; the smoke tests in
`deploy.yml` cover login and one POST. The production support lab is local only, so its
page does not work in the cloud deployment.

## ADR-0055: Terraform state is local by default; the deploy workflow adds an S3 backend

**Context.** The build prompt asks for local state unless Jorge asks for remote state. A
GitHub Actions runner has no disk that survives a run, so a deploy from CI with local state
would forget everything it created.

**Decision.** `infra/aws` has no backend block, so `terraform plan` on a laptop and in
`ci.yml` uses local state. `deploy.yml` writes `backend_override.tf` (git-ignored) at run
time. It points at the S3 bucket that `infra/aws/bootstrap-oidc` creates, with key
`<name_prefix>/terraform.tfstate` and S3 native locking (`use_lockfile = true`), so there
is no DynamoDB lock table. The bootstrap itself keeps local state: it is applied once, by
hand, by the account owner.

**Consequences.** Nothing remote exists until Jorge runs the bootstrap. A manual apply
from a laptop and a deploy from the workflow would use different states; the README says
to pick one. The state bucket is versioned, encrypted, private and refuses plain HTTP.

## ADR-0056: The plan in CI is offline, and a script scans it for forbidden resources

**Context.** `ci.yml` must show `fmt`, `validate` and `plan` on every PR, but the
repository holds no AWS credentials and a PR must not be able to assume the deploy role.

**Decision.** The root module has a variable `offline_plan`. When it is true the provider
skips credential validation, the account id lookup and the Region check, and no data
source calls AWS, so `terraform plan` runs with dummy credentials and reads nothing.
`scripts/check-plan.sh` reads `terraform show -json` and fails when the plan holds a load
balancer, NAT gateway, VPC, EC2, RDS, ECS, EKS or another always-on billable resource
type. It also prints the count of every type. `deploy.yml` runs the same scan on the real
plan before `apply`.

**Consequences.** The offline plan proves that the configuration is consistent and what
it would create. It does not prove that AWS accepts every argument: that is known only
after the first apply. The lambda zips must exist for a plan, so the `terraform` job
downloads the artifact of the `lambda-packages` job.

## ADR-0057: Cost guards: nine alarms, reserved concurrency of 2, one budget

**Context.** The cloud deployment must stay close to zero cost when idle and must not be
able to run away.

**Decision.** By default the stack has nine CloudWatch alarms (two DLQ depth, five
function errors, reconciliation executions failed, API 5xx), which is inside the ten free
alarm metrics; `extra_alarms = true` adds five more (queue age, worker throttles). The
three workers get `worker_reserved_concurrency` (default 2, which is also the maximum
concurrency of each SQS event source mapping); `-1` turns the reservation off, for a new
account whose concurrency quota is too low to reserve anything. One AWS Budget of USD 5 a
month mails at 80 % actual and 100 % forecast. Log groups keep 7 days. Secrets are
SecureString parameters under the AWS managed key, written with the write-only argument
`value_wo` from ephemeral random values, so they are in neither the plan nor the state.

**Consequences.** `docs/cost.md` lists what each service costs idle and under the demo
load. The prices there come from the public price lists and are not confirmed by a bill.
The EMF custom metrics of the workers may exceed the ten free custom metrics; cost.md
says how much that is.

## ADR-0058: The deploy role is limited by resource name, not by a permissions boundary

**Context.** Terraform has to create the Lambda roles, so the deploy role needs
`iam:CreateRole` and `iam:PassRole`. A permissions boundary would cap what those roles
can ever do.

**Decision.** The deploy role can be assumed only by the `production` environment of
`JorgeHCamara/SettleDesk` through GitHub OIDC (`sub` and `aud` are both checked, and no
access key exists). Its policies are limited to resources whose name starts with the
prefix wherever the service supports that, and each statement that cannot be limited says
why. It has no permissions boundary.

**Consequences.** Someone who can change `deploy.yml` on a branch still needs the
environment approval to run it. Inside an approved run, the role could create a
`settledesk-*` role with broader rights than the modules define. A boundary is the next
step if the project gets more than one maintainer.

## ADR-0059: What `ci.yml` runs, and what "lint" means here

**Context.** Jorge asked for `dotnet build`/`test`, `ng build`/`test`, the Lambda package
builds and `terraform fmt -check`/`validate` on the PR.

**Decision.** Five jobs: `dotnet` (build with warnings as errors, then every test project;
LocalStack 4.4.0 runs as a service container for S3, SQS and DynamoDB, and Testcontainers
starts SQL Server and PostgreSQL), `web` (`ng build`, `ng test`), `lambda-packages` (the
four zips, checked for their entry assembly, uploaded as an artifact), `terraform` (fmt,
validate, offline plan, plan scan, and fmt/validate of `bootstrap-oidc`) and `hygiene`
(gitleaks over the full history, `docker compose config`, `sh -n` on every script, the
state machine definition parses). There is no separate linter: the analyzers with
warnings as errors and strict TypeScript are the lint. Every action is pinned to a
verified release tag.

**Consequences.** Playwright and the lab drills are not in CI: they need the whole compose
stack with the pinned LocalStack image and Lambda, which needs a LocalStack token. They
stay manual checks recorded in `docs/PROGRESS.md`.

## ADR-0060: The ops-exporter publishes the latest reconciliation report as gauges

**Context.** The reconcile worker counts runs, but a counter cannot say how many leftovers
the latest report has or how long ago it ran.

**Decision.** The ops-exporter reads the newest report through
`IReconciliationReportStore` on every collection and publishes
`settledesk_reconciliation_leftovers`, `settledesk_reconciliation_last_run_age_seconds`
and `settledesk_reconciliation_last_run_failed`. The reconciliation dashboard shows them
next to the run counter.

**Consequences.** The gauges are absent until the first report exists. No alert rule uses
them yet.

## ADR-0061: `LAMBDA_RUNTIME` in the bootstrap and a pipeline timeout in the Playwright test

**Context.** The pinned LocalStack image needs a token that this machine does not have.
LocalStack 4.4.0 runs without one but does not know the `dotnet10` runtime, so until now
`bootstrap.sh` stopped at the first function and the functions ran in stand-in containers.
The Playwright test waited a fixed 150 s for the pipeline, which a cold function start on
a slow machine exceeds.

**Decision.** `bootstrap.sh` reads `LAMBDA_RUNTIME` (default `dotnet10`). With LocalStack
4.4.0, `LAMBDA_RUNTIME=dotnet8` and `LAMBDA_RUNTIME_IMAGE_MAPPING` pointing `dotnet8` at
`public.ecr.aws/lambda/dotnet:10` let the whole script run and deploy the real zips. The
compose file does not set either; they belong in a local override file. The Playwright
test reads `SETTLEDESK_PIPELINE_TIMEOUT_MS` (default 150000).

**Consequences.** The committed defaults are unchanged. The checks of Phase 6 ran the
committed compose file and bootstrap as a whole for the first time, but still not on the
pinned image.

## ADR-0062: The running example is Canadian canola, with grade, dockage and `QualityAdjustment`

**Context.** Issue #10 asks for a Canadian agribusiness example: No. 1 Canada canola shipped
by rail from a Saskatchewan elevator to a terminal at the Port of Vancouver, priced in CAD
per tonne, with grade and dockage on the delivery and a `QualityAdjustment` discrepancy.
The old example was 400 bags of coffee from Santos to Halifax.

**Decision.**

- The example. Contract CTR-1042: 400 tonnes of "Canola, No. 1 Canada" at CAD 720.00 per
  tonne (CAD 288,000.00), CPT Vancouver, grade "No. 1 Canada", dockage allowance 1.0
  percent. Seller Wascana Plains Grain Co-operative (Moose Jaw), buyer Harbour and Grain
  Terminals Ltd. (Vancouver), broker Northshore Grain Brokerage, carrier Bluewater Rail
  Logistics. All companies, the train and the car numbers are invented. The people and
  their sign-in addresses are unchanged. CTR-1043 became yellow peas; CTR-1044 (wheat) now
  leaves from Swift Current and is otherwise
  unchanged. Only CTR-1042 has quality terms.
- The data. `Contract.Grade` and `Contract.DockageAllowancePercent`,
  `Delivery.RealizedGrade` and `Delivery.RealizedDockagePercent`,
  `Discrepancy.PriceAdjustmentPerUnit`. All five are nullable: a contract without quality
  terms behaves as before. SQL Server migration `QualityTerms`, Postgres script
  `0003_quality_terms.sql` (`ALTER TABLE ... ADD COLUMN IF NOT EXISTS`, nullable, no
  default, one statement each).
- The rule (`InvoiceMatcher`). For a realized delivery, dockage above the allowance or a
  grade other than the contract's gives one `QualityAdjustment` finding. The price
  adjustment per unit is `-round(unit price * (dockage - allowance) / 100, 2)`: the excess
  is not the commodity, so the price falls by that share. 2.5 percent against 1.0 at
  CAD 720.00 is CAD -10.80 per tonne, CAD -4,320.00 on 400 tonnes. The matching tolerance
  does not apply: an allowance already is the agreed margin. Another grade is flagged with
  no amount, because the contract sets no price for it. Grades are compared without case
  and punctuation.
- The flow is the existing one: the shipper reports grade and dockage when confirming the
  arrival (`PUT /api/deliveries/{id}/realize`, two optional fields), the invoice is
  compared again and becomes `Held`, the analyst resolves with a note and releases.
  Resolving does not change the invoice amount; the note records what was agreed (a credit
  note in the example).
- The quantity mismatch (392 of 400 tonnes) stays as the second scenario. Both can be open
  on one invoice, because a finding type is raised once per invoice.
- The sample documents keep their three types and file names. The bill of lading is a
  rail bill of lading (train instead of vessel), the invoice names the grade and the
  dockage allowance. The extractor ignores labels it does not know, so
  `ExtractedDocument` is unchanged.

**Consequences.** The dockage rule is a simplification: real contracts have discount
schedules per grade and per grading factor, and dockage is usually deducted from the
weight before the price is applied. The adjustment is information for the analyst and is
not posted anywhere: the settlement line still carries the invoice amount. The drill
records in INC-017 and RB-002 keep their times and ids, with the amounts of the new
example. The "Port of Loading" label on the documents now holds an inland origin; the
field name in `ExtractedDocument` was kept so stored ledger items stay readable.

## ADR-0063: What "a green desk" means, and how the README is kept honest

**Context.** Phase 7 must show that a fresh clone reaches a green desk by following the
README, and that the demo script runs end to end.

**Decision.** Green means: `docker compose ps` shows every long-running service healthy,
`db-migrate` and `bootstrap` exited with 0, sign-in works at `http://localhost`, and no
alert is firing. The measurement is taken from `docker compose up --build -d` on a fresh
clone to the moment all of those hold. The demo script states that its 90 seconds are
talking time and that the poison message and the alert need about eight minutes of wall
clock, instead of shortening the alert's `for: 5m` for the sake of the demo. Screenshots
are taken by the Playwright flow when `SETTLEDESK_SCREENSHOTS` is set, so they can be
regenerated and never show a state the application cannot reach.

**Consequences.** The measured time depends on the machine and on what Docker has cached;
the measurement in `docs/PROGRESS.md` says which. The README does not promise a number.
