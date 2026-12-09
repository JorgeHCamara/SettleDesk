# Progress

## Phase status

| Phase | Scope | Status | Issue | PR |
| --- | --- | --- | --- | --- |
| 0 | Foundations | Merged 2026-12-09 | none (first phase) | [#1](https://github.com/JorgeHCamara/SettleDesk/pull/1) |
| 1 | Local compose skeleton running | PR open, awaiting review | [#2](https://github.com/JorgeHCamara/SettleDesk/issues/2) | [#3](https://github.com/JorgeHCamara/SettleDesk/pull/3) |
| 2 | Upload pipeline with S3, SQS, DLQ and Lambda | Not started | | |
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

**Decisions made:** ADR-0009 to ADR-0014 in `docs/DECISIONS.md`.

**Reviewer notes from issue #2**

- `web/tsconfig.json` now sets `"strict": true` and `"strictTemplates": true` explicitly.
- The README tells anyone cloning the repo to run `make hooks`.
- Aurora DSQL limitations are recorded in ADR-0009.

## Open issues

- **LocalStack is unverified.** `localstack` and `bootstrap` have not been started because
  there is no `LOCALSTACK_AUTH_TOKEN` on this machine. After adding `.env`, run `make up`
  and `docker compose ps -a`; `bootstrap` should exit 0 after creating the
  `settledesk-documents` bucket.
- **`.env.example` is out of date by two optional variables.** `.claude/settings.json`
  denies `Read(./.env.*)`, which also blocks Claude Code from editing `.env.example`.
  Jorge needs to add `SEED_USER_PASSWORD` and `JWT_SIGNING_KEY` (text in the Phase 1 PR),
  or narrow that rule so `.env.example` is writable.
- **Local tooling missing on Jorge's machine:** .NET 10 SDK, Node `^22.22.3` or
  `^24.15.0`, Terraform (Phase 6), gitleaks and GNU Make (optional). Everything so far
  runs through Docker.
- Playwright end-to-end tests are not written yet. The login flow was checked by hand in
  a browser and is covered by API integration tests and Angular unit tests.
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
