# Progress

## Phase status

| Phase | Scope | Status | Issue | PR |
| --- | --- | --- | --- | --- |
| 0 | Foundations | Merged 2026-12-09 | none (first phase) | [#1](https://github.com/JorgeHCamara/SettleDesk/pull/1) |
| 1 | Local compose skeleton running | Merged 2026-12-09 | [#2](https://github.com/JorgeHCamara/SettleDesk/issues/2) | [#3](https://github.com/JorgeHCamara/SettleDesk/pull/3) |
| 2 | Upload pipeline with S3, SQS, DLQ and Lambda | In progress, PR open | [#4](https://github.com/JorgeHCamara/SettleDesk/issues/4) | [#5](https://github.com/JorgeHCamara/SettleDesk/pull/5) |
| 3 | Extraction providers, matching, ledger and idempotency | Not started | | |
| 4 | Observability | Not started | | |
| 5 | Production support lab | Not started | | |
| 6 | Nightly reconciliation, AWS IaC and CI/CD | Not started | | |
| 7 | Polish for interviews | Not started | | |

A phase starts only when an issue authored by JorgeHCamara says to proceed and the previous
phase's PR is merged.

## Phase 0: Foundations (2026-12-08)

**Built**

- `.claude/settings.json` (permissions), `CLAUDE.md` (project rules).
- `SettleDesk.slnx` with ten `src/` projects and three test projects, all on `net10.0`,
  central package management, warnings as errors.
- Five architecture tests that enforce the layering (Domain, Application, Contracts,
  entry points).
- `web/`: Angular 22.3 app (standalone, signals, strict, SCSS, Vitest) with a SettleDesk
  shell page.
- `.gitignore`, `.gitattributes`, `.editorconfig`, `.env.example`, `.gitleaks.toml`,
  `.githooks/pre-commit`, `Makefile`.
- `docs/DECISIONS.md` with the verified versions and ADR-0001 to ADR-0008.

**Acceptance checks**

All checks ran in pinned containers because this machine has no .NET 10 SDK and its
Node (22.22.2) is one patch below what Angular 22.3 requires.

| Check | Result |
| --- | --- |
| `dotnet build` | Passed, 0 warnings, 0 errors |
| `dotnet test` | Passed, 5 of 5 |
| `ng build` | Passed |
| `ng test --watch=false` | Passed, 2 of 2 |
| `gitleaks detect` | Passed, 2 commits scanned, no leaks found |

**Decisions made:** ADR-0001 to ADR-0008 in `docs/DECISIONS.md`.

**Problems hit and fixed**

- The repository uses Git's SHA-256 object format and the SDK's SourceLink rejected the
  64-character commit id. SourceLink is disabled (ADR-0005).
- `dotnet test` failed through VSTest on the .NET 10 SDK. `global.json` opts in to
  Microsoft.Testing.Platform (ADR-0003).

## Phase 1: Local compose skeleton running (2026-12-09)

Authorized by issue [#2](https://github.com/JorgeHCamara/SettleDesk/issues/2).

**Built**

- Domain: `Counterparty`, `Contract`, `Delivery`, `User` with their rules.
- Application: login use case, validators, read-store interfaces.
- Infrastructure: EF Core `SettleDeskDbContext`, SQL Server migration `InitialSchema`,
  seed data (CTR-1042 to CTR-1044, four deliveries, five counterparties, one user per
  role), PBKDF2 password hashing.
- API: `POST /api/auth/login`, `GET /api/auth/verify`, `GET /api/contracts`,
  `GET /api/deliveries`, `/health/live`, `/health/ready` (also under `/api/health`),
  OpenAPI at `/api/openapi/v1.json`, RFC 7807 errors, Serilog JSON logs, `--migrate` mode.
- Web: Angular Material, login page, contracts list, auth service, interceptor and guard.
- `docker-compose.yml`: traefik, web, api, db-migrate, sqlserver, localstack, bootstrap,
  each with a healthcheck and `depends_on` conditions.
- Makefile targets `up`, `down`, `reset`, `ps`, `logs`, `coverage`.

**Acceptance checks**

| Check | Result |
| --- | --- |
| `docker compose up --build` reaches all-healthy | Passed for traefik, web, api, db-migrate, sqlserver. **Not run for localstack and bootstrap**: no LocalStack auth token on this machine. |
| `curl http://localhost/api/health/ready` | 200 |
| Seeded Analyst logs in and sees CTR-1042 in the browser | Passed (Marcus Bell, CAD 48,250.00) |
| `docker compose down -v` then `up` from scratch | Passed in 20 seconds with cached images, same five services |
| Testcontainers test proves migrations and seed on SQL Server | Passed (`MigrationAndSeedTests`, `ApiTests`) |
| `dotnet test` | 75 of 75 |
| `ng test --watch=false` | 17 of 17 |
| Line coverage from unit tests | Domain 80.5 percent, Application 88.1 percent |

**Decisions made:** ADR-0009 to ADR-0015 in `docs/DECISIONS.md`.

**Review fix on PR #3**

- Jorge narrowed the env deny rule in `.claude/settings.json` (commit `b4cf747`,
  ADR-0015), which made `.env.example` editable.
- `.env.example` now lists `SEED_USER_PASSWORD` and `JWT_SIGNING_KEY`, so it covers every
  variable `docker-compose.yml` reads.

**Reviewer notes from issue #2**

- `web/tsconfig.json` now sets `"strict": true` and `"strictTemplates": true` explicitly.
- The README tells anyone cloning the repo to run `make hooks`.
- Aurora DSQL limitations are recorded in ADR-0009.

## Phase 2: Upload pipeline with S3, SQS, DLQ and Lambda (2026-12-09)

Authorized by issue [#4](https://github.com/JorgeHCamara/SettleDesk/issues/4).

**Built**

- `scripts/generate-sample-documents.mjs` and the four PDFs in `samples/documents`
  (bill of lading BL-20417, commercial invoice INV-8841, packing list PL-5530, and a
  corrupt invoice).
- Domain: `Submission`, `Document`, `DocumentType`, `LedgerStatus`, `ProcessingStage`,
  `IdempotencyKey`. SQL Server migration `AddSubmissionsAndDocuments`.
- Application: `CreateSubmissionHandler`, `DocumentStatusReader`, `ExtractDocumentHandler`,
  `IDocumentExtractor` with `DeterministicDocumentExtractor`, `ExtractedDocumentValidator`,
  and the ports `IDocumentStore`, `ILedger`, `IExtractionPublisher`.
- Infrastructure: `S3DocumentStore`, `DynamoDbLedger`, `SqsExtractionPublisher`,
  `PdfPigTextReader`, AWS client factory with a LocalStack endpoint switch.
- API: `POST /api/submissions` (Broker, Forwarder), `GET /api/submissions/{id}`,
  `GET /api/documents/{id}`.
- `SettleDesk.Workers.Extract`: the Lambda function with partial batch responses and a
  `PackageLambda` target.
- Bootstrap image and script: bucket, `ingest-queue`, `ingest-dlq`, `match-queue`,
  `match-dlq`, tables `settledesk-ledger`, `settledesk-idempotency`, `settledesk-events`,
  the extract Lambda, its event source mapping and the S3 notification.
- Angular: Upload page and Document review page with live status, `DocumentsService`,
  status chip, navigation links.

**Acceptance checks**

There is no `LOCALSTACK_AUTH_TOKEN` on this machine, so the pinned
`localstack/localstack:2026.11.2` image could not start. The pipeline was checked against
the token-free community image `localstack/localstack:4.4.0` instead (S3, SQS and DynamoDB
only), with the packaged Lambda zip running in `public.ecr.aws/lambda/dotnet:10` and a
throwaway script standing in for the event source mapping. Neither is in the repository.

| Check | Result |
| --- | --- |
| `dotnet build` | Passed, 0 warnings, 0 errors |
| `dotnet test` (LocalStack 4.4.0 through `SETTLEDESK_TEST_AWS_ENDPOINT`) | Passed, 194 of 194, 0 skipped (the three LocalStack pipeline tests included) |
| `ng build` | Passed |
| `ng test --watch=false` | Passed, 49 of 49 |
| `docker compose --env-file .env.example config -q` (dummy token), `sh -n bootstrap.sh` | Passed |
| Bootstrap image build; `extract.zip` | Built; 22.0 MB, 85 entries, assembly and runtimeconfig at the root |
| `bootstrap.sh` against LocalStack 4.4.0 | Bucket, both queue pairs (visibility 65 s, `maxReceiveCount` 3) and three tables created; stopped at `CreateFunction` because that image has no Lambda service enabled |
| Three CTR-1042 documents through the API | `RECEIVED`, then `EXTRACTED` within 10 s: BL-20417, INV-8841 with CAD 48,250.00, PL-5530, each 400 bags; one message per extracted document on `match-queue` |
| Upload page in the browser (invoice) | Received, then Extracted, showing "INV-8841 · CAD 48,250.00 · 400 bags"; the review page shows the fields and both attempts |
| Corrupt PDF | Three receives, all failed (01:49:21, 01:50:22, 01:51:34 UTC), status `NEEDS_ATTENTION` with the three attempts in the ledger, then one message in `ingest-dlq` and none left on `ingest-queue`; the Upload page shows "Needs attention" |
| gitleaks | Passed, 9 commits scanned, no leaks found |

**Not verified**

- The pinned LocalStack image, in compose or in tests.
- Lambda deployment inside LocalStack: `create-function`, the event source mapping and
  the `dotnet10` runtime there. The S3 notification command was run by hand with the same
  JSON the script uses.
- A full `docker compose up` with `bootstrap` exiting 0.
- Uploading all three documents at once through the browser (done through the API; the
  browser run used the invoice alone).
- Playwright end-to-end tests are still not written. Without LocalStack on this machine an
  upload test could not have been run, and an unrun test is not worth committing.

**Decisions made:** ADR-0016 to ADR-0023 in `docs/DECISIONS.md`.

**Problems hit and fixed**

- `PutBucket` failed outside `us-east-1` until the bucket region was set explicitly.
- A non-multipart request to `POST /api/submissions` is answered with 415 by the endpoint
  metadata, not 400; the test and the endpoint documentation say so.
- The `PackageLambda` target failed when the output folder did not exist.
- Component tests froze under fully faked timers; only the polling interval is faked now.
- "Upload more documents" did not return to the empty form when the page was opened from
  a submission link. Found by a unit test, fixed in the component.

## Open issues

- **LocalStack with the pinned image is unverified** (see Phase 2, "Not verified"). After
  adding `.env` with `LOCALSTACK_AUTH_TOKEN`, run `make up` and `docker compose ps -a`;
  `bootstrap` should exit 0 after logging the Lambda, the event source mapping and the S3
  notification. Then upload the samples as described in the README.
- A redelivered S3 event extracts the document again. The idempotency key is stored but
  not enforced until Phase 3 (ADR-0019).
- An upload that fails at S3 leaves a `RECEIVED` document behind (ADR-0018).
- **Local tooling missing on Jorge's machine:** .NET 10 SDK, Node `^22.22.3` or
  `^24.15.0`, Terraform (Phase 6), gitleaks and GNU Make (optional). Everything so far
  runs through Docker.
- Playwright end-to-end tests are not written yet.
- The Postgres provider and its migration set arrive in Phase 6 (ADR-0010).
- The secret scan is an opt-in pre-commit hook until `ci.yml` in Phase 6.

## How to resume

```sh
git checkout main && git pull
gh issue list --repo JorgeHCamara/SettleDesk --state open --json number,title,author,updatedAt
gh pr list --repo JorgeHCamara/SettleDesk --state open
make hooks      # once per clone
make verify     # build, test and secret scan in containers
make up         # local stack (needs .env)
```

Watch state lives in `.claude/watch-state.json` (git-ignored). If it is missing, rebuild it
from the open issues, the open PRs and this file.
