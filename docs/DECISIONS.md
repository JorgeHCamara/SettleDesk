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

Not yet verified (deferred to the phase that first uses them): compose image tags for
Traefik, SQL Server, LocalStack, nginx and the observability stack (Phases 1 and 4), the
Aurora DSQL limitations (before the schema design in Phase 1), the Terraform and provider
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
