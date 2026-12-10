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

Not yet verified (deferred to the phase that first uses them): the observability images
(Phase 4) and the Terraform and provider versions (Phase 6).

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
