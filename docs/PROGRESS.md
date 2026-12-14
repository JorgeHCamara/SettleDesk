# Progress

## Phase status

| Phase | Scope | Status | Issue | PR |
| --- | --- | --- | --- | --- |
| 0 | Foundations | Merged 2026-12-09 | none (first phase) | [#1](https://github.com/JorgeHCamara/SettleDesk/pull/1) |
| 1 | Local compose skeleton running | Merged 2026-12-09 | [#2](https://github.com/JorgeHCamara/SettleDesk/issues/2) | [#3](https://github.com/JorgeHCamara/SettleDesk/pull/3) |
| 2 | Upload pipeline with S3, SQS, DLQ and Lambda | Merged 2026-12-09 | [#4](https://github.com/JorgeHCamara/SettleDesk/issues/4) | [#5](https://github.com/JorgeHCamara/SettleDesk/pull/5) |
| 3 | Extraction providers, matching, ledger and idempotency | Merged 2026-12-09 | [#6](https://github.com/JorgeHCamara/SettleDesk/issues/6) | [#7](https://github.com/JorgeHCamara/SettleDesk/pull/7) |
| 4 | Observability | Merged 2026-12-10 | [#8](https://github.com/JorgeHCamara/SettleDesk/issues/8) | [#11](https://github.com/JorgeHCamara/SettleDesk/pull/11) |
| 5 | Production support lab | Merged 2026-12-10 | [#12](https://github.com/JorgeHCamara/SettleDesk/issues/12) | [#13](https://github.com/JorgeHCamara/SettleDesk/pull/13) |
| 6 | Nightly reconciliation, AWS IaC and CI/CD | Merged 2026-12-11. No `terraform apply` and no `deploy.yml` run: the AWS deploy is still not approved ([#16](https://github.com/JorgeHCamara/SettleDesk/issues/16)) | [#14](https://github.com/JorgeHCamara/SettleDesk/issues/14) | [#15](https://github.com/JorgeHCamara/SettleDesk/pull/15) |
| 7 | Polish for interviews | Merged 2026-12-11. Includes the Canadian canola example and the dockage `QualityAdjustment` | [#16](https://github.com/JorgeHCamara/SettleDesk/issues/16), [#10](https://github.com/JorgeHCamara/SettleDesk/issues/10) | [#17](https://github.com/JorgeHCamara/SettleDesk/pull/17) |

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

## Phase 3: Extraction providers, matching, ledger and idempotency (2026-12-09)

Authorized by issue [#6](https://github.com/JorgeHCamara/SettleDesk/issues/6).

**Built**

- Domain (`SettleDesk.Domain.Settlement`): `Invoice`, `Discrepancy`, `SettlementLine`,
  `AuditEntry`, and the pure matching rules `ContractResolver`, `DeliverySelector`,
  `InvoiceMatcher` with `MatchingPolicy` (tolerance 0.5 percent by default).
- Application: `MatchDocumentHandler`, `IIdempotencyStore`, the idempotency claim in
  `ExtractDocumentHandler`, the counter `settledesk_idempotency_rejections_total`, and the
  desk use cases `RealizeDeliveryHandler`, `ResolveDiscrepancyHandler`,
  `ReleaseInvoiceHandler`.
- Infrastructure: `ClaudeDocumentExtractor` on the `Anthropic` SDK with prompt files and
  the extraction schema, `DynamoDbIdempotencyStore` (conditional put, lease, TTL),
  `SettlementRepository` and `SettlementReadStore`, SQL Server migration `Settlement`
  (tables `invoices`, `discrepancies`, `settlement_lines`, `audit_entries`; unique index on
  invoice reference and issuer).
- `SettleDesk.Workers.Match`: the match Lambda with partial batch responses.
- API: `PUT /api/deliveries/{id}/realize` (Shipper), `GET /api/invoices`,
  `GET /api/settlement/queue`, `POST /api/discrepancies/{id}/resolve`,
  `POST /api/invoices/{id}/release` (Analyst), `GET /api/audit` (Analyst, Operator).
- Bootstrap: `match.zip` in the image, `settledesk-match` with its event source mapping on
  `match-queue`, function environments as JSON files. Compose: `MATCHING_TOLERANCE_PERCENT`,
  `LAMBDA_DOCKER_NETWORK`, `bootstrap` waits for `db-migrate`.
- Angular: Deliveries page (the shipper confirms what arrived), Settlement desk (held
  queue, resolve with a note, release), navigation by role. `EXTRACTED` is no longer a
  final status.

**Acceptance checks**

As in Phase 2 there is no `LOCALSTACK_AUTH_TOKEN` on this machine. Everything that needs
AWS APIs ran against the token-free `localstack/localstack:4.4.0` (S3, SQS, DynamoDB),
with both packaged Lambda zips running in `public.ecr.aws/lambda/dotnet:10` and a
throwaway script standing in for the two event source mappings.

| Check | Result |
| --- | --- |
| `dotnet build` | Passed, 0 warnings, 0 errors |
| `dotnet test` (LocalStack 4.4.0 through `SETTLEDESK_TEST_AWS_ENDPOINT`) | Passed, 360 of 360, 0 skipped |
| `ng build` | Passed |
| `ng test --watch=false` | Passed, 72 of 72 |
| `sh -n bootstrap.sh`, `docker compose config -q` (dummy values) | Passed |
| Images `settledesk/api`, `settledesk/web`, `settledesk/bootstrap` | Built; `match.zip` has 87 entries with the match assembly, `Microsoft.Data.SqlClient` and `Anthropic` |
| `bootstrap.sh` against LocalStack 4.4.0 | Bucket, both queue pairs and three tables created; stopped at `CreateFunction` (no Lambda service in that image) |
| Happy path, three CTR-1042 documents through the API | All three `RECEIVED`, `EXTRACTED`, `MATCHING`, `COMPLETED`; one invoice, INV-8841 CAD 48,250.00 400 bag, `Matched` |
| Same match message sent twice more | Both dropped by the match Lambda ("Duplicate delivery ... matching already done"); still one invoice |
| Realized delivery set to 392 bags (Sofia, API) | Invoice `Held`, `QuantityMismatch` expected 392 bag, actual 400 bag; document `NEEDS_ATTENTION`; invoice in the held queue |
| Marcus resolves with a note and releases (browser, Settlement desk) | Discrepancy `Resolved` with the note, invoice `Released`, document `COMPLETED`, five audit entries in order |
| Same SQS message twice creates one invoice and counts a rejection (automated) | `MatchDocumentHandlerTests` (in memory), `SettlementApiTests` (SQL Server), `LocalStackSettlementTests` (match function, SQS, DynamoDB and SQL Server; also an 8-way race on one key) |
| Tolerance edges (property-style, automated) | `MatchingTests`: 25 seeded cases each side of the tolerance and the exact boundary |
| Provider swap (automated) | `ClaudeDocumentExtractorTests` with a stubbed HTTP handler: valid answer, invalid answer then corrected, exhausted attempts, 429 retried, 401, missing key |
| gitleaks | Passed, 11 commits scanned, no leaks found. A scan of the working tree flags only Angular's git-ignored test cache under `web/.angular`. |

**Not verified**

- The pinned LocalStack image, in compose or in tests.
- Lambda deployment inside LocalStack: `create-function`, `update-function-*`, the two
  event source mappings, `LAMBDA_DOCKER_NETWORK` and the `dotnet10` runtime there. These
  lines of `bootstrap.sh` have never run.
- A full `docker compose up` with `bootstrap` exiting 0.
- A real Claude call. There is no key on this machine. The manual smoke run is in the
  README.
- The Deliveries page in the browser as the shipper (covered by unit tests; the 392 bags
  were confirmed through the API in the end-to-end run).
- The value of `settledesk_idempotency_rejections_total` in the running stack. Tests read
  it through a meter listener; `/metrics` and the worker metrics pipeline arrive in Phase 4.
- Playwright end-to-end tests are still not written, for the same reason as in Phase 2.

**Decisions made:** ADR-0024 to ADR-0030 in `docs/DECISIONS.md`.

**Problems hit and fixed**

- The SDK sends the key as `Authorization: Bearer`, not `x-api-key`; the test now accepts
  either.
- `DynamoDbLedger.CreateAsync` does not take an extraction result, so the LocalStack match
  test seeds it through an extract attempt.
- Claiming the idempotency key before the first ledger write means a document whose S3
  object is missing stays `RECEIVED`; the test says so.
- Three older web specs treated `EXTRACTED` as final and were updated.

## Phase 4: Observability (2026-12-09)

Authorized by issue [#8](https://github.com/JorgeHCamara/SettleDesk/issues/8).

**Built**

- Application: `IMetrics` with `MeterMetrics`, the pipeline metric names, stage outcome
  and duration recording in both handlers, a log scope with `DocumentId` and
  `SubmissionId`, and the read interfaces `IQueueStatistics`, `ILedgerStatistics`,
  `ISettlementStatistics`.
- Infrastructure: `WorkerTelemetry` (OTLP metrics and optional traces, flushed per
  invocation), `EmfMetrics` for AWS, the three statistics readers.
- Workers: counters reported at zero on cold start, metrics flushed after each batch, the
  trace context carried from extract to match in `DocumentExtractedMessage.TraceParent`.
- API: `/metrics` (ASP.NET Core, Kestrel, runtime, EF Core, SqlClient), optional traces.
- `SettleDesk.OpsExporter`: gauges for queue depth, dead-letter depth, in-flight
  messages, age of the oldest unfinished document, ledger status counts, invoices by
  status and open discrepancies by type; its own image.
- Compose: `ops-exporter`, Prometheus (OTLP receiver on), Alertmanager, Loki, Alloy,
  Grafana, and Tempo under the profile `tracing`; all pinned. `make up-tracing`.
- `obs/`: scrape config, Loki, Alloy and Tempo config, Grafana data sources, five
  dashboards as JSON, seven alert rules, contact point and notification policy.
- `docs/runbooks`: RB-001 to RB-006, one per alert (RB-002 serves both dead-letter
  queues). Phase 5 drills them with the failure injector.

**Acceptance checks**

There is still no `LOCALSTACK_AUTH_TOKEN` on this machine. The whole stack ran with one
substitution: `localstack/localstack:4.4.0` (S3, SQS, DynamoDB) in place of the pinned
image, with the two packaged Lambda zips running in `public.ecr.aws/lambda/dotnet:10` on
the compose network and a throwaway script standing in for the event source mappings.
Every other service ran from `docker-compose.yml` as committed.

| Check | Result |
| --- | --- |
| `dotnet build` | Passed, 0 warnings, 0 errors |
| `dotnet test` (LocalStack 4.4.0 through `SETTLEDESK_TEST_AWS_ENDPOINT`) | Passed, 385 of 385, 0 skipped |
| `ng build`, `ng test --watch=false` | Passed; 72 of 72 |
| `sh -n bootstrap.sh`, `docker compose config -q` (dummy values) | Passed |
| All dashboards load with data after uploading the sample set | Five dashboards provisioned from file. Every panel query was run through Grafana: 44 of 45 panels return data. The one without is **Database errors seen by the services**, which is empty when nothing is wrong (a later run filled it: after a restart the token-free LocalStack had lost its idempotency table, the same invoice was uploaded again, and the unique index of ADR-0026 stopped the second insert). Ingest pipeline and Reconciliation were also read in the browser. |
| `docker compose down` then `up` keeps dashboards and alerts | Passed: after `down` (0 containers) and `up`, 5 dashboards and 7 alert rules, all with provenance `file` |
| Prometheus `/targets` shows every target up | 8 of 8 up: prometheus, api, ops-exporter, traefik, alertmanager, grafana, loki, alloy |
| A Loki query by one documentId returns lines from the API and the worker | `{service=~".+"} \| documentId="<id>"` for the invoice returned 3 lines: `api` ("Stored document ..."), `worker-extract` ("Extracted document ... INV-8841") and `worker-match` ("Matched document ..."); the two worker lines share one trace id |
| Each alert rule exists in Grafana with a runbook link that resolves to a file | 7 rules read from Grafana's API, all evaluating (`inactive/ok`); every `runbook_url` path exists under `docs/runbooks`. Also automated in `ObservabilityConfigTests`. |
| Worker metrics arrive over OTLP | `settledesk_documents_processed_total` 3 per stage after the upload, `settledesk_documents_failed_total` 0, stage duration histogram, one series per execution environment |
| `idempotency-rejections-spike` has real data (issue #8) | The invoice's match message was sent again repeatedly; the match function dropped 8 deliveries, `settledesk_idempotency_rejections_total{stage="Match"}` read 8 (one per "Duplicate delivery" log line), the rule went to `firing`, and Alertmanager showed it with severity low, the summary and the RB-005 link |
| Tempo (profile `tracing`) | Started; traces from `api`, `worker-extract` and `worker-match`; one trace holds the `extract` and the `match` span |
| gitleaks | Passed, no leaks found (history, and the staged files in the pre-commit hook) |

**Not verified**

Checks that need the pinned LocalStack image and therefore a token. With `.env` in place
they are: `make up`, then `docker compose ps -a`.

- A full `docker compose up` of the committed file with `bootstrap` exiting 0, and every
  service healthy in one run. (`loki` and `tempo` have no healthcheck, ADR-0034.)
- Lambda deployment inside LocalStack (`create-function`, the event source mappings,
  `LAMBDA_DOCKER_NETWORK`, the `dotnet10` runtime), as in Phases 2 and 3.
- Functions started by LocalStack pushing OTLP metrics to `prometheus:9090`. Here the same
  zips did so from hand-started containers on the same network.
- Alloy picking up the logs of the containers LocalStack starts for the functions. The
  rule keeps containers whose name contains `-lambda-`; here the hand-started containers
  carried the compose project label instead.
- The other six alerts firing. Their expressions evaluate without error against real
  series; only `idempotency-rejections-spike` was driven over its threshold. Phase 5
  injects the failures.
- `EmfMetrics` in AWS (unit tests only).
- Runbook links open on GitHub only once this PR is merged to `main`.
- RB-002's redrive as one drill. `start-message-move-task`, `receive-message` with
  visibility timeout 0 and `get-queue-attributes` were each run against LocalStack 4.4.0
  on an empty dead-letter queue. The `lambda` commands in RB-004 were not run.
- The API and edge, Database and Lambda workers dashboards were checked by query, not by
  eye.
- Playwright end-to-end tests are still not written.

**Decisions made:** ADR-0031 to ADR-0038 in `docs/DECISIONS.md`.

**Problems hit and fixed**

- Grafana refused to start: an alert rule with `__dashboardUid__` must also have
  `__panelId__`. The rules now carry a plain `dashboard_url`.
- A counter that first appears at 1 is invisible to `increase()`, so the first duplicate
  would never have alerted. The functions report their counters at zero on cold start.
- The Loki and Tempo images have no shell, so no healthcheck is possible (ADR-0034).
- SQS has no "oldest message age" API; the age is read from the ledger (ADR-0033).

## Phase 5: Production support lab (2026-12-10)

Authorized by issue [#12](https://github.com/JorgeHCamara/SettleDesk/issues/12).

**Built**

- Lab flags (`ILabFlags`, DynamoDB table `settledesk-lab`, read at most every 2 s) behind
  `Lab:Enabled`, which is on in the local stack only.
- Six practice failures in `SettleDesk.FailureInjector`, served behind Traefik at `/lab-api`
  for the role Operator: poison message, Lambda timeout, slow SQL, queue backlog, duplicate
  delivery, bad deploy; plus dead-letter filling and a reset. A traffic generator calls the
  API while slow SQL or bad deploy is on, so there is something to measure.
- Admin endpoints under `/api/admin` (Operator): queue depths, dead-letter browse, redrive
  (confirmation word and run id, idempotent), rerun of one document, quarantine, and the
  ledger of one document. Every operator action is an attempt in the ledger with the
  operator's name; new ledger status `QUARANTINED`.
- A stage that runs out of time is recorded as a failed attempt ("Timeout: ...").
- Web: **Operator console** (`/operations`) and **Lab** (`/lab`, with the banner "This is a
  practice failure."), for the role Operator.
- `scripts/lab-*.sh`, `scripts/redrive-dlq.sh` and the Makefile targets `lab-*`.
- RB-001 to RB-006 rewritten in one template (alert, symptoms, dashboards to open, Loki
  queries, classification, actions, verification, closing notes) from what the drills showed.
- `docs/incidents/INC-017-corrupt-pdf-in-dlq.md` and `INC-018-settlement-desk-slow-sql.md`.
- Playwright end-to-end tests in `tests/e2e` (`make e2e`, `make e2e-docker`).

**Acceptance checks**

Still no `LOCALSTACK_AUTH_TOKEN`. As in Phase 4 the stack ran with
`localstack/localstack:4.4.0` (S3, SQS, DynamoDB, and its Lambda API for the event source
mappings the injector pauses) in place of the pinned image. The two packaged function zips
ran in `public.ecr.aws/lambda/dotnet:10` on the compose network, fed by a throwaway script
that polls the queue and honours the mapping's enabled state. Both functions had a timeout
of 30 s there, because the emulator's cold start alone took about 10 s; the deployed extract
function has 10 s. Every other service ran from `docker-compose.yml` as committed. All
times are UTC on 2026-12-10; the first run started 06:02, the second (fresh volumes) 06:48.

| Check | Result |
| --- | --- |
| `dotnet build` | Passed, 0 warnings, 0 errors |
| `dotnet test` (LocalStack 4.4.0 through `SETTLEDESK_TEST_AWS_ENDPOINT`) | Passed, 411 of 411, 0 skipped (9 m 57 s) |
| `ng build`, `ng test --watch=false` | Passed; 88 of 88 in 11 files |
| `sh -n` on every script, `docker compose config -q` (dummy values) | Passed |
| Playwright (`tests/e2e`, Playwright 1.65.2 image, fresh database) | 2 passed (52.5 s): the CTR-1042 flow from upload to released INV-8841 (49.6 s), and the operator console and lab page |
| gitleaks | Passed, no leaks found (history, and the staged files) |

Each failure, its signal and its alert. "Alertmanager" is the time the alert was listed as
active by `GET /api/v2/alerts`, with the text it carried.

| Failure | Switched on | Signal in Prometheus or Loki | Grafana rule | Alertmanager |
| --- | --- | --- | --- | --- |
| 1 Poison message | 06:03:59 | Extract failed on deliveries 2 and 3 with `DocumentUnreadableException` (delivery 1 was lost to a crash of the stand-in consumer); `ingest-dlq` depth 1 | `ingest-dlq-not-empty` pending 06:09:00, firing 06:13:57 | 06:14:16 "1 message(s) have been in ingest-dlq for 5 minutes." |
| 2 Lambda timeout (35 s delay, 30 s limit) | 06:49:23 | 4 documents, 3 failed deliveries each, "Timeout: the stage did not finish before the function's deadline." | `lambda-error-rate-high` pending 06:55:26 (Grafana's first evaluation, it started at 06:54:41), firing 06:57:23 | 06:57:43 "100% of the deliveries of the Extract stage failed in the last 10 minutes." |
| 3 Slow SQL (2000 ms) | 06:04:01 | `GET /api/invoices` 200 in 2010 ms; p95 2.425 s; one statement averaging 2.005 s | `api-p95-latency-high` pending 06:04:52, firing 06:09:57 | 06:10:17 "has been 2.429s for 5 minutes (threshold 1 s)" |
| 4 Queue backlog (5 documents) | 06:20:12 | `ingest-queue` depth 7, oldest unfinished document 371 s at 06:26:35, no worker log lines while paused | `queue-oldest-message-age-high` pending 06:26:06, firing 06:28:01 | 06:28:20 "waiting for ingest-queue for 7m 26s" |
| 5 Duplicate delivery (6 copies) | 06:06:02 | 6 "Duplicate delivery 1 ... dropped: matching already done" lines for one document; ledger unchanged | `idempotency-rejections-spike` pending 06:07:06, firing 06:08:03 | 06:08:03 "5 duplicate deliveries were dropped by the Match stage in 10 minutes." |
| 6 Bad deploy | 06:10:38 | `LabFaultException` on `/api/invoices`, 5xx share 78 percent at 06:13:06, `/api/health/ready` still 200 | `api-5xx-rate-high` pending 06:12:00, firing 06:13:57 | 06:13:57 "84.98% of API requests ended in a 5xx status over the last 5 minutes" |
| Dead-letter filling (3 corrupt PDFs) | 07:08:13 | `ingest-dlq` depth 3 at 07:12:24 | not waited for; the reset below followed at once | |

Notes on that table. The first backlog attempt (06:10:43) proved nothing because the
stand-in consumer did not honour the pause yet; the row is the second attempt. A single
poison document also fired `lambda-error-rate-high` in the first run (firing 06:08:03,
"66.67% of the deliveries of the Extract stage failed"). `match-dlq-not-empty` shares its
expression and runbook with the ingest rule and was not driven.

| Check | Result |
| --- | --- |
| RB-002 end to end drains the DLQ, ledger `COMPLETED`, no duplicate invoices | Second run, written up as INC-017. Timeout on, Priya's three CTR-1042 documents and one corrupt PDF all dead-lettered (depth 4). Cause removed 07:00:53, redrive run `7d1c0a52-...` 07:00:54 moved 4. The three documents were `COMPLETED` by 07:01:38; the corrupt PDF came back with `DocumentUnreadableException` and was quarantined 07:04:31 (file under `quarantine/`, ledger `QUARANTINED`). All four queues 0. `SELECT Reference, COUNT(*) FROM Invoices GROUP BY Reference` returned `INV-8841 1`. |
| Redrive clicked twice does not duplicate anything | Automated: `Redrive_clicked_twice_does_not_duplicate_anything` (LocalStack and SQL Server, through both handlers) and `AdminApiTests` (same run id twice over HTTP), plus unit tests in `OperatorActionsTests`. In the drill the same run id was sent three times: `moved 4`, then `moved 0, alreadyRun true` twice. |
| Incident reports from real output | INC-017 and INC-018 use only values read from the stack during the drills (lab log, ledger, Grafana rule states, Alertmanager, Prometheus, Loki, S3, SQL). |
| `make lab-reset` returns the system to green | `sh scripts/lab-reset.sh` (what the target runs). First run, 06:30:06 with one poison document dead-lettered: flags off, the document quarantined, queues 0; all 7 rules `inactive` and Alertmanager `[]` at 06:33:49. That run also showed the match consumer left disabled; fixed (ADR-0047), then reset twice in a row left both consumers enabled. Second run, 07:12:24 with 3 corrupt PDFs dead-lettered: "Flags off. Consumers running. 3 dead-lettered document(s) quarantined", queues 0; all 7 rules `inactive` and Alertmanager `[]` at 07:21:44, when the failures had left the 10 minute window of `lambda-error-rate-high`. |

**Not verified**

Checks that need the pinned LocalStack image and therefore a token. With `.env` in place:
`make up`, then the lab from the README section "Practise an incident".

- Everything listed under Phase 4 "Not verified" about the pinned image still stands: one
  `docker compose up` with `bootstrap` exiting 0, Lambda deployment inside LocalStack, OTLP
  from functions LocalStack starts, Alloy picking up their logs.
- The lab against functions deployed by `bootstrap.sh`: the timeout drill with the real 10 s
  limit (`make lab-timeout`, 15 s delay), and the backlog drill pausing the real event source
  mappings. Here the pause was applied to LocalStack 4.4.0 mappings on placeholder queues and
  read by the stand-in consumer.
- `Lab__Enabled` and `Aws__LabTable` reaching the functions through `bootstrap.sh` (set by
  hand on the emulator containers here).
- The `make` targets themselves: this machine has no GNU Make, so the scripts the targets
  call were run directly (`sh scripts/lab-*.sh`).
- The Lab page buttons were not clicked for each failure; the failures were switched with
  the scripts, which call the same `/lab-api` endpoints. Both pages were opened in a browser
  and by the Playwright test.
- `match-dlq-not-empty` firing, and a redrive of `match-dlq` outside the unit tests.
- The Loki query in RB-006 that counts 5xx by route and the per-document count in RB-005
  were run as instant queries; the others as log queries. RB-004's `awslocal lambda`
  commands were not run inside the pinned image.
- `EmfMetrics` in AWS (unit tests only), unchanged from Phase 4.

**Decisions made:** ADR-0039 to ADR-0047 in `docs/DECISIONS.md`.

**Problems hit and fixed**

- A new advisory (GHSA-jhxf-6qff-p2jg, published 2026-12-10) on a transitive package failed
  the restore; pinned in ADR-0044.
- Alertmanager dropped alerts that Grafana still showed firing: Grafana resent them only
  every hour. Now every 2 minutes (ADR-0046).
- The lab reset left the match consumer disabled in LocalStack 4.4.0; the consumer control
  now only updates a mapping in the other state (ADR-0047).
- The timeout drill showed that one slow document can get the function killed with other
  messages of its batch in flight. They lose a delivery without a ledger entry. Fixed after
  the drill, see "After the review" below.
- Grafana needed 6 minutes to start on a new volume in the second run; nothing is evaluated
  until then.

**After the review** (comment by JorgeHCamara on PR #13, 2026-12-10)

- Required fix: rerun is now idempotent on the server. `POST /api/admin/documents/{id}/rerun`
  needs an `Idempotency-Key` header, claims `rerun:<documentId>:<key>` before anything is
  sent, and answers a repeat with `alreadyRun: true` and the first run's queue. Redrive's run
  id moved from the body to the same header, so both job-triggering endpoints follow one rule
  (ADR-0043, extended). The operator console makes one key per click and keeps it while the
  outcome is unknown; `scripts/redrive-dlq.sh` sends the header.
- Tests: `Rerun_posted_twice_with_the_same_key_sends_one_message_and_writes_one_Rerun_attempt`
  and `Rerun_needs_an_idempotency_key` over HTTP, three more in `OperatorActionsTests` (same
  run id twice, a new run id, a failed rerun gives its run id back), two in the console spec.
- The README now lists the real admin and lab paths.
- Also done, not asked for: follow-up 2 of INC-017. Both workers start a message only with 3 s
  or more of the invocation left (`InvocationBudget`); otherwise the message goes back to the
  queue untouched. Unit tests and
  `A_message_is_not_started_when_the_invocation_is_almost_over`.

| Check | Result |
| --- | --- |
| `dotnet build` | Passed, 0 warnings, 0 errors |
| `dotnet test` | Passed, 424 of 424, 0 skipped |
| `ng build`, `ng test --watch=false` | Passed; 90 of 90 in 11 files |
| `sh -n` on the changed scripts | Passed |
| gitleaks (staged files) | Passed, no leaks found |

Not run again after these changes: the Playwright tests and the lab drills, so the new
header was not sent to a running stack by the console or by `scripts/redrive-dlq.sh`. The API
side is covered over HTTP by `AdminApiTests`, the console by its spec, and the script's
header expansion was checked in `sh`.

Two things about these runs. Docker Desktop restarted during the first attempt and killed
both suites; a first full .NET run after that failed all 8 LocalStack-backed tests at 0 ms
in their fixture, against the LocalStack container left over from the killed run. With that
container restarted the same tests passed, and the figures above are from the next full
run. The web tests needed `--cpus 4` on the container: with another project's containers
busy on the machine, three runs each lost one or more test files to "Failed to start forks
worker" while every test that ran passed.

## Phase 6: Nightly reconciliation, AWS IaC and CI/CD (2026-12-10)

Authorized by issue [#14](https://github.com/JorgeHCamara/SettleDesk/issues/14). Nothing was
applied to AWS and `deploy.yml` was never started: both wait for Jorge's approval.

**Plan**

Part A, local: a pure reconciler in the Domain, a runner in the Application, one reconcile
function with the actions reconcile, report and fail, a Step Functions definition shared by
LocalStack and AWS, a schedule and a manual trigger, and a reports page. Part B, AWS: the
Postgres provider for Aurora DSQL, secrets from SSM, the API on Lambda, Terraform in
`infra/aws`, the one-time OIDC bootstrap, `ci.yml`, `deploy.yml`, teardown and cost notes.

**Built**

- `Reconciler.FindLeftovers` (eight kinds of leftover) and `ReconciliationReport`; the
  report is one row with its leftovers as JSON (ADR-0048).
- `SettleDesk.Workers.Reconcile` and `infra/statemachine/reconcile.asl.json`: Reconcile,
  then Report, each retried twice, and a catch that records the failure (ADR-0049).
  `bootstrap.sh` creates the function, the state machine and the schedule
  `settledesk-nightly-reconcile` (`cron(0 6 * * ? *)`).
- `POST /api/admin/reconciliation/run` (Operator, `Idempotency-Key`), `GET
  /api/reconciliation/reports` and `/{id}` (Analyst, Operator), `make reconcile-run`.
- Web: **Reconciliation** page for the analyst and the operator; the operator can start a
  run. The web app sends the token in a second header and a body hash on HTTPS (ADR-0054).
- Postgres provider: hand-written SQL migrations with their own migrator, no foreign keys,
  and `ReferenceGuardInterceptor`, which checks references before a save (ADR-0050, 0051).
  Aurora DSQL through the official EF Core adapter (ADR-0052).
- Secrets from SSM Parameter Store at start-up (ADR-0053). The API also runs on Lambda;
  the migrate function is the same package with `SettleDesk__Mode=Migrate`.
- Ops-exporter gauges for the latest report and four new panels on the reconciliation
  dashboard (ADR-0060).
- `infra/aws`: modules storage, queues, data, compute, edge, observability and budget; one
  role per function; `infra/aws/bootstrap-oidc` (OIDC provider, deploy role, state
  bucket); `scripts/teardown-aws.sh`; `docs/cost.md` (ADR-0055 to 0058).
- `.github/workflows/ci.yml` and `deploy.yml` (manual, environment `production`, OIDC),
  `scripts/package-lambdas.sh`, `scripts/check-plan.sh`, `scripts/smoke-test.sh` (ADR-0059).
- `bootstrap.sh` takes `LAMBDA_RUNTIME` (default `dotnet10`), see the checks below.

**Acceptance checks**

Still no `LOCALSTACK_AUTH_TOKEN`, so LocalStack was `localstack/localstack:4.4.0` again.
New this time: that image got `LAMBDA_RUNTIME_IMAGE_MAPPING` from `dotnet8` to
`public.ecr.aws/lambda/dotnet:10` and the bootstrap ran with `LAMBDA_RUNTIME=dotnet8`, so
the committed compose file and `bootstrap.sh` ran as a whole, with the functions deployed
inside LocalStack. The two overrides (image and that mapping) were in a file outside the
repository. Everything ran in the pinned containers; this machine has no local SDKs.

| Check | Result |
| --- | --- |
| `dotnet build` | Passed, 0 warnings, 0 errors |
| `dotnet test` (LocalStack 4.4.0 through `SETTLEDESK_TEST_AWS_ENDPOINT`; SQL Server and PostgreSQL 16 in Testcontainers) | Passed, 480 of 480, 0 skipped (10 m 13 s). An earlier full run had 478 of 480, see "Problems hit and fixed" |
| `ng build`, `ng test --watch=false` | Passed; 132 of 132 in 15 files |
| `terraform fmt -check -recursive` (1.17.3) | Exit 0 |
| `terraform init -backend=false`, `terraform validate` | "Success! The configuration is valid." |
| `terraform plan` offline (`offline_plan=true`, dummy credentials) | Exit 0, 74 resources to add |
| `scripts/check-plan.sh` on `terraform show -json` | "No load balancer, NAT gateway, RDS, EC2, ECS, EKS or other always-on billable resource in the plan." |
| `infra/aws/bootstrap-oidc`: `init -backend=false`, `validate` | "Success! The configuration is valid." |
| `docker compose up -d` (all services) | Every service healthy; `db-migrate` and `bootstrap` exited 0. The bootstrap log ends with "created function settledesk-reconcile", "created state machine settledesk-reconcile", "created schedule settledesk-nightly-reconcile (cron(0 6 * * ? *))", "done" |
| Triggering the state machine produces a report | `sh scripts/reconcile-run.sh`: run `manual-bc09baa2-...`, `alreadyRun: false`; `describe-execution` says `SUCCEEDED`; the report is `Completed` with 4 deliveries checked and 1 leftover (the overdue CTR-1042 delivery of the seed data) |
| The UI shows the report | Signed in as Ana (Operator) at `http://localhost/reconciliation`: the run appears as `Completed` with its counts; "Show leftovers" opens it ("Nothing is left over. Every settlement, delivery and invoice agrees." after the Playwright flow had released INV-8841). "Run reconciliation now" answered "Reconciliation started." and a second completed run appeared after Refresh |
| The same run id again starts nothing | Second `reconcile-run.sh` with the same key: `alreadyRun: true`, same execution ARN. A key that is not a GUID is refused with 400 |
| Schedule | `aws scheduler get-schedule`: `ENABLED`, `cron(0 6 * * ? *)`, target the state machine |
| `bootstrap` a second time (compose re-ran it) | Exit 0; the log shows "updated function settledesk-extract", "updated function settledesk-match", "updated schedule settledesk-nightly-reconcile", "done" |
| Metrics | Prometheus: `settledesk_reconciliation_runs_total{outcome="completed"}` 2 (pushed by the function), `settledesk_reconciliation_leftovers` 0, `..._last_run_failed` 0, `..._last_run_age_seconds` 30 |
| Playwright (`tests/e2e`, 1.65.2 image, fresh database), asked for in #14 | 2 passed (42.4 s): the CTR-1042 flow from upload to released INV-8841 (35.5 s) through the extract and match functions deployed in LocalStack, and the operator console and lab page. The console and `scripts/redrive-dlq.sh` now send `Idempotency-Key`; the test does not click redrive. Three earlier attempts failed, see below |
| `sh scripts/package-lambdas.sh` (SDK container) | `api.zip` 32,675,260 bytes, `extract.zip` 32,269,278, `match.zip` 32,268,600, `reconcile.zip` 32,253,127; each holds its assembly and runtime config at the root |
| gitleaks (full history, and the staged files) | "20 commits scanned ... no leaks found"; staged: "no leaks found" |
| `docker compose --env-file .env.example config -q` with placeholder values for the two required variables | Exit 0 |
| `sh -n` on every script | Passed |
| `ci.yml` on PR #15 (run 48696379420) | Passed, 5 of 5 jobs: C# .NET build and tests, web build and tests, Lambda packages, Terraform fmt, validate and offline plan, secret scan with compose config and scripts |

The plan creates: 1 budget, 1 CloudFront distribution with 1 function and 2 origin access
controls, 6 log groups, 9 alarms, 1 DSQL cluster, 3 DynamoDB tables, 7 roles with 7
policies, 5 Lambda functions, 1 function URL, 2 event source mappings, 2 Lambda
permissions, 2 buckets with their settings, 1 schedule, 1 state machine, 1 SNS topic with
1 subscription, 4 queues with policy and redrive settings, 2 SSM parameters and 1 random
id. **No ALB, NAT Gateway, RDS, EC2, ECS, EKS or VPC is in it, and nothing in it is billed
while idle** apart from storage and the items `docs/cost.md` lists.

**Not verified**

- Anything that needs an AWS account: `terraform apply`, `deploy.yml`, the OIDC bootstrap,
  the smoke tests against CloudFront, teardown. The offline plan cannot tell whether AWS
  accepts every argument.
- Aurora DSQL itself. The Postgres provider is tested against PostgreSQL 16 in
  Testcontainers and the DSQL rules (no foreign keys, no sequences) by a test over the
  SQL; the IAM token, the admin role and the endpoint name
  `<identifier>.dsql.<region>.on.aws` are untested.
- The API on Lambda behind CloudFront: the second authorization header, the body hash for
  POST and PUT, and a multipart upload through it. The web spec covers the hash for JSON
  and for a form with text fields only.
- SSM secrets against real SSM (a stubbed client in tests) and `EmfMetrics` in AWS.
- `docs/cost.md`: prices are from the public price lists, not from a bill. The workers'
  EMF metrics may be more than the ten free custom metrics.
- The pinned LocalStack image (`2026.11.2`) with the real `dotnet10` runtime: still not
  run. What ran is the same compose file and bootstrap on 4.4.0 with the runtime mapped.
- The nightly schedule firing by itself; only its existence and target were read back.
- `make` targets: no GNU Make here, the commands behind them were run directly.
- A redrive from the console or from `scripts/redrive-dlq.sh` against a running stack with
  the `Idempotency-Key` header (Jorge's note in #14): the Playwright suite passed, but it
  opens the console without redriving, and no lab drill was repeated in this phase.
- The Reconciliation page was opened as the operator only, not as the analyst (the guard
  and the menu for the analyst are covered by specs).

**Decisions made:** ADR-0048 to ADR-0061 in `docs/DECISIONS.md`.

**Problems hit and fixed**

- `RejectionCounter` (a test helper) listened to a process-wide meter, so a test in another
  collection could add to its count. One full run failed on that
  (`The_same_SQS_message_twice...` counted 2). It now counts only measurements made in
  its own async flow.
- The payload hash treated an `ArrayBuffer` from another realm as an object and hashed
  `{}`. It now checks the tag.
- Playwright: the first three attempts failed. Twice the upload page waited 150 s while
  the functions inside LocalStack were still on their cold start (the documents did reach
  `COMPLETED` later), once `npm ci` lost the network. With the functions warm and
  `SETTLEDESK_PIPELINE_TIMEOUT_MS=600000` the suite passed in 42 s (ADR-0061).
- Docker Desktop stopped several times under load on this machine; runs it killed were
  repeated and only complete runs are reported.

## Phase 7: Polish for interviews (2026-12-10)

Authorized by issue [#16](https://github.com/JorgeHCamara/SettleDesk/issues/16), which also
brings in the scope of issue [#10](https://github.com/JorgeHCamara/SettleDesk/issues/10).
The AWS deploy is still not approved: no `terraform apply`, no OIDC bootstrap and no
`deploy.yml` run happened in this phase.

**Plan**

1. Switch the running example to Canadian canola (#10): names, units and amounts
   everywhere, then grade and dockage on the contract and the delivery, a
   `QualityAdjustment` discrepancy with a price adjustment per tonne, both migration sets,
   the web pages, the sample documents and the tests.
2. README (architecture diagram, why these choices, tradeoffs, badges, screenshots),
   `docs/demo-script.md`, `docs/resume-bullets.md`.
3. Final review for secrets, dead code, flaky tests and unpinned images.
4. Acceptance: time a fresh clone to a green desk, run the full suite with coverage, and
   rehearse the demo script end to end.

**Built**

- The example (ADR-0062). CTR-1042 is 400 tonnes of No. 1 Canada canola at CAD 720.00 per
  tonne (CAD 288,000.00), CPT Vancouver, by rail from Moose Jaw. Seller Wascana Plains
  Grain Co-operative, buyer Harbour and Grain Terminals Ltd., broker Northshore Grain
  Brokerage, carrier Bluewater Rail Logistics. Priya, Sofia, Marcus, Ana and Liam keep
  their sign-ins.
- Grade and dockage: `Contract.Grade` and `DockageAllowancePercent` (1.0 for CTR-1042),
  `Delivery.RealizedGrade` and `RealizedDockagePercent`, reported by the shipper on
  `PUT /api/deliveries/{id}/realize` and on the **Deliveries** page.
- `DiscrepancyType.QualityAdjustment` with `Discrepancy.PriceAdjustmentPerUnit`. Dockage
  above the allowance reduces the price by that share: 2.5 percent against 1.0 at
  CAD 720.00 is CAD -10.80 per tonne, CAD -4,320.00 on INV-8841. The invoice is `Held`
  until the analyst resolves and releases it. The quantity mismatch (392 of 400 tonnes) is
  kept as the second scenario.
- SQL Server migration `QualityTerms`, Postgres script `0003_quality_terms.sql`.
- Web: grade and dockage fields and a quality column on **Deliveries**, quality terms on
  **Contracts**, the quality adjustment with its price adjustment on the **Settlement desk**.
- Sample documents regenerated (rail bill of lading, invoice with grade and dockage
  allowance, packing list for bulk hopper cars); the corrupt PDF is byte for byte the same.
- The Playwright flow now runs the dockage scenario and, with `SETTLEDESK_SCREENSHOTS=1`,
  writes the four screenshots in `docs/screenshots` (`make screenshots-docker`).
- README rewritten: badges, screenshots, a Mermaid architecture diagram, "Why these
  choices", "Tradeoffs, honestly". `docs/demo-script.md` (90 seconds of talking time in two
  takes) and `docs/resume-bullets.md`. `make coverage-docker`.
- `CLAUDE.md`, RB-002 and INC-017 name the new example.

**Acceptance checks**

All run on 2026-12-11 UTC (the evening of 2026-12-10 local time) in pinned containers.

| Check | Result |
| --- | --- |
| Fresh clone to a green desk in under 15 minutes | **14 min 19 s.** `git clone` of this branch into an empty folder: 5 s. `docker compose build --no-cache`: 451 s. `docker compose up -d` returned at 836 s. Every service healthy, `db-migrate` and `bootstrap` exited 0, sign-in answered 200 and all 7 alert rules were inactive at 854 s. See "Not verified" for what differs from the README. |
| `dotnet build` | 0 warnings, 0 errors (warnings are errors). |
| `dotnet test --coverage --coverage-output-format cobertura` | **504 passed, 0 failed, 0 skipped** in 8 min 39 s (Domain, Application and Integration tests; SQL Server and PostgreSQL through Testcontainers, LocalStack 4.4.0 for S3, SQS and DynamoDB). |
| Coverage report | Three Cobertura files in `TestResults/`. Line coverage per test project: Domain tests 89.5 %, Application tests 75.3 %, Integration tests 80.5 % (these include test code and migrations). Merged over the three and counting only `src/` without migrations: **77.0 % of lines** (4,895 of 6,356). Domain 99.6 %, Contracts 99.2 %, Application 88.8 %, Infrastructure 82.6 %, Workers.Reconcile 79.5 %, Workers.Extract 76.4 %, Api 68.4 %, Workers.Match 51.8 %. `FailureInjector` and `OpsExporter` are at 0 %: no unit test loads them, they are exercised only by the running stack. There is no coverage threshold. |
| `ng build`, `ng test --watch=false` | Build passed. **131 tests in 15 files, 10 runs in a row, all passed** (after the review fix below). Before the fix a run reported 141 tests and passed, and CI on `ac9c3c9` failed. |
| Seeded canola contract settles on the happy path; dockage scenario gives a `QualityAdjustment` with the correct price adjustment and a `Held` invoice the analyst resolves and releases (#10) | `SettlementApiTests.Dockage_of_2_5_percent_holds_the_invoice_with_a_quality_adjustment_that_the_analyst_resolves_and_releases` (API, SQL Server, real extract and match handlers), `DeskHandlersTests.Dockage_above_the_allowance_...`, `QualityAdjustmentTests` (20 cases), all in the run above. |
| Playwright against the fresh stack | 3 passed (1.3 min): upload, 400 tonnes with 2.5 percent dockage, quality adjustment of CAD -10.80 per tonne resolved, INV-8841 released; the operator pages; the dashboard screenshot. |
| The demo script end to end | Ran on the same stack, see below. |
| Final review | `gitleaks git` over the history and the staged scan on each commit: no leaks. No image without a pinned tag, no `latest`, no action without a version, no skipped or focused test, no `Thread.Sleep` or fixed delay in tests, no TODO left in `src`, `web/src`, `scripts` or `infra`. |

The demo rehearsal, times in UTC:

| Time | Step |
| --- | --- |
| 03:06:28 | Green: all services healthy, 7 alert rules inactive, queues empty. |
| 03:07 | Three documents uploaded by the Playwright flow; all `COMPLETED`, INV-8841 matched, held for dockage, resolved and released. |
| 03:08 | Trace of the invoice document `01a26311-bdfd-7b6e-b62a-06fa28f7675c`: the Loki query `{service=~".+"} \| documentId="..."` returned lines from `api`, `worker-extract` and `worker-match`. |
| 03:08:44 | `scripts/lab-poison.sh`: corrupt PDF `01a26313-166e-7fce-8e88-9218b6721f9d`. |
| 03:08:49, 03:12:02, 03:15:18 | Extraction failed on delivery 1, 2 and 3 of 3. |
| 03:11:40 | `lambda-error-rate-high` firing. |
| about 03:18:20 | The message is in `ingest-dlq`, last error `DocumentUnreadableException: The file is not a readable PDF.` |
| 03:18:40, 03:23:45 | `ingest-dlq-not-empty` pending, then firing. |
| about 03:24:40 | Operator console as Ana: **Redrive ingest-dlq**, typed `REDRIVE`, **Redrive now**. "Redrive run c2128f8d-a7bc-4418-ab58-055553afa1e7: 1 message(s) moved out of ingest-dlq." |
| 03:34:16 | The document failed three more times and is back in `ingest-dlq`. |
| about 03:34:45 | **Quarantine** with a reason, **Quarantine now**: "Document ... quarantined. File moved to quarantine/...". All four queues at 0. |
| 03:35:45 | `ingest-dlq-not-empty` back to Normal. |
| 03:40:58 | `lambda-error-rate-high` back to Normal: all 7 rules inactive. |

Each delivery was 3 min 15 s after the last one because this run set the extract function
timeout to 30 s (visibility timeout 185 s). With the committed 10 s (65 s) the same steps
take a third of the time; `docs/demo-script.md` gives the times for the defaults and says so.

**Not verified**

- The fresh clone did not follow the README to the letter: this machine has no LocalStack
  token, so there was no `.env` and the stack ran with a local override (LocalStack 4.4.0,
  `LAMBDA_RUNTIME=dotnet8` mapped to the .NET 10 image, extract timeout 30 s; ADR-0061).
  Base images were already on the machine, so the 14 min 19 s exclude pulling them; the
  application images were built with `--no-cache`. On a faster machine or with a warm
  build cache it is much less; on a first-ever pull over a slow link it can be more.
- The pinned LocalStack image `2026.11.2`, still.
- The demo was rehearsed step by step by me (Playwright, scripts and the console in a
  browser), not spoken against a stopwatch. The 90 seconds are my estimate of the talking
  time. The wall clock with the default timeouts was not measured; it is derived from the
  65 s visibility timeout and the alert's 5 minutes.
- The dockage scenario in the browser by hand: it ran through Playwright only.
- The `Claude` extractor against the new documents: stubbed HTTP only, as before.
- The badges and the Mermaid diagram as GitHub renders them: checked after the PR is open.
- Everything that needs an AWS account (Phase 6, "Not verified"). Nothing was applied.
- `make` targets, including the two new ones: no GNU Make here; the commands behind them
  were run directly, except `coverage-docker` whose command ran with `--no-build` after a
  separate build.

**Decisions made:** ADR-0062 and ADR-0063 in `docs/DECISIONS.md`.

**Problems hit and fixed**

- The rename from the coffee example was scripted. It turned one C# identifier into
  `Moose Jaw` (a build error) and left five test expectations with coffee numbers or names
  (the 0.5 percent amount bounds, two issuer keys, one unit); the first full run showed
  499 of 504 passing and all five were stale expectations.
- A first draft of the README said Aurora DSQL has no foreign keys and no sequences.
  ADR-0009 records that it has both; what is true is that our DSQL schema is written
  without foreign keys (ADR-0050, ADR-0051). The README now says that.
- The demo script first said a poison message is dead-lettered after two and a half
  minutes. The rehearsal showed the real sequence (three deliveries, one visibility timeout
  after each), and that `lambda-error-rate-high` fires too. Both are in the script now.
- After a redrive the row leaves the console until the message returns, so **Quarantine**
  cannot follow at once. The script says how to handle that live.
- **Review of PR #17 (Jorge, 2026-12-11): the Angular job failed in CI** with "No test
  suite found in file .../documents.service.spec.ts". Root cause, confirmed by running the
  unfixed commit six times in a container: `upload.spec.ts` and `document-review.spec.ts`
  imported two fixtures from `documents.service.spec.ts`. Importing a spec evaluates its
  `describe` blocks inside the importer. So the five `DocumentsService` tests ran up to
  three times (the count moved between 131, 136 and 141 from run to run), and when an
  importer had loaded the module first in the same worker, the file itself had nothing left
  to register and failed. 2 of 6 runs failed, with no worker timeout involved; I had
  wrongly put the earlier local failure down to load. Fix: the fixtures moved to
  `web/src/app/testing/fixtures.ts` (excluded from the application build), and `ci.yml`
  fails when a spec imports another spec. After the fix: 10 of 10 runs passed, each with
  the same 131 tests. The real number of Angular tests is 131: the 141 reported above and
  the 132 reported in Phase 6 counted the five tests more than once.

## Open issues

- **LocalStack with the pinned image is unverified** (see Phase 2, "Not verified"). After
  adding `.env` with `LOCALSTACK_AUTH_TOKEN`, run `make up` and `docker compose ps -a`;
  `bootstrap` should exit 0 after logging the Lambda, the event source mapping and the S3
  notification. Then upload the samples as described in the README.
- The match Lambda has never been deployed by `bootstrap.sh` in LocalStack (see Phase 3,
  "Not verified"). If it cannot reach `sqlserver`, check `LAMBDA_DOCKER_NETWORK`.
- With the pinned image, also confirm the Phase 4 items: worker metrics in Prometheus
  (`settledesk_documents_processed_total` after an upload) and worker lines in Loki
  (`{service=~"worker-.+"}`). See Phase 4, "Not verified".
- With the pinned image, also run the lab once (Phase 5, "Not verified"): `make lab-timeout`
  against the deployed extract function (10 s limit) and `make lab-backlog` against the real
  event source mappings.
- The batch time budget (`InvocationBudget`, INC-017 follow-up 2) is covered by tests but the
  timeout drill was not repeated with it. A message that is not started still loses a
  delivery; only the function kill and the half-written ledger are gone.
- `match-dlq-not-empty` has never fired; it shares its expression with the ingest rule.
- Grafana needed 6 minutes to start on a new volume in one run (INC-017, follow-up 3).
- The Claude extractor has only run against a stubbed HTTP handler.
- An upload that fails at S3 leaves a `RECEIVED` document behind (ADR-0018).
- **Local tooling missing on Jorge's machine:** .NET 10 SDK, Node `^22.22.3` or
  `^24.15.0`, Terraform, gitleaks and GNU Make (optional). Everything so far runs through
  Docker.
- The Playwright tests need a running stack and a fresh database, so they are not part of
  `make verify` or of `ci.yml` (ADR-0059). On a slow machine set
  `SETTLEDESK_PIPELINE_TIMEOUT_MS`.
- **Waiting for Jorge:** approval before `terraform apply` or `deploy.yml`. Before the
  first deploy: apply `infra/aws/bootstrap-oidc` once, create the `production` environment
  with a required reviewer, and set the repository variables listed in `infra/aws/README.md`.
- Nothing in `infra/aws` has met a real AWS account, and Aurora DSQL has not been used
  (Phase 6, "Not verified").
- Without a LocalStack token the whole stack can now run on LocalStack 4.4.0 with
  `LAMBDA_RUNTIME=dotnet8` and an image mapping (ADR-0061); the pinned image is still
  unverified.
- `FailureInjector` and `OpsExporter` have no unit tests (Phase 7 coverage report); the
  running stack is their only check.
- `lambda-error-rate-high` fires on a single poison document when nothing else is being
  processed (Phase 7 rehearsal). That is by design of a rate over few deliveries; a minimum
  number of deliveries in the rule would stop it, and would also delay it on a quiet desk.
- The Angular unit tests once lost three files to a worker start timeout
  ("Failed to start forks worker") while other containers were running. That is separate
  from the spec import bug fixed in Phase 7 and has not been seen in CI.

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
