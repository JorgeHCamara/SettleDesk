# Progress

## Phase status

| Phase | Scope | Status | Issue | PR |
| --- | --- | --- | --- | --- |
| 0 | Foundations | PR open, awaiting review | none (first phase) | [#1](https://github.com/JorgeHCamara/SettleDesk/pull/1) |
| 1 | Local compose skeleton running | Not started | | |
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

## Open issues

- **Local tooling missing on Jorge's machine:** .NET 10 SDK (8.0.425 and 9.0.318 are
  installed), Node `^22.22.3` or `^24.15.0` (22.22.2 is installed), Terraform (needed in
  Phase 6), gitleaks and GNU Make (both optional, Docker covers them). Everything in
  Phase 0 works through Docker without them.
- Code coverage tooling for Microsoft.Testing.Platform is not wired yet. It is added in
  Phase 1 with the first real code.
- The secret scan runs as an opt-in pre-commit hook. The CI scan arrives with `ci.yml` in
  Phase 6.
- Aurora DSQL limitations must be researched and recorded before the schema design in
  Phase 1.

## How to resume

```sh
git checkout main && git pull
gh issue list --repo JorgeHCamara/SettleDesk --state open --json number,title,author,updatedAt
gh pr list --repo JorgeHCamara/SettleDesk --state open
make hooks      # once per clone
make verify     # Phase 0 acceptance checks in containers
```

Watch state lives in `.claude/watch-state.json` (git-ignored). If it is missing, rebuild it
from the open issues, the open PRs and this file.
