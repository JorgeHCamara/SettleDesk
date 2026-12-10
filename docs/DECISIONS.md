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

Not yet verified (deferred to the phase that first uses them): the Terraform and provider
versions (Phase 6).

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
