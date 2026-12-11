# Resume bullets for SettleDesk

Suggestions for Jorge's resume and LinkedIn. Pick three or four for a resume and keep the
rest for interviews. Every number is from this repository; the source is in brackets so it
can be checked before it is used. Nothing here claims a production deployment: the cloud
side is designed, written in Terraform and validated in CI, and has not been applied.

## Short form (one line each)

- Built SettleDesk, an event-driven trade settlement platform in C# .NET 10 and Angular 22
  that ingests trade documents, extracts fields with an AI step, matches invoices against
  contracts and deliveries, and routes exceptions to an analyst.
- Designed an idempotent document pipeline on S3, SQS and Lambda with dead-letter queues
  and partial batch responses, where a message delivered twice can never create a second
  invoice.
- Modelled grain settlement rules (quantity tolerance, grade and dockage adjustments) as
  pure domain functions with property-based and scenario tests.
- Ran production support as a first-class feature: 7 alerts, 6 runbooks, 5 Grafana
  dashboards and a failure lab that injects 6 kinds of incident on demand.
- Wrote the AWS deployment in Terraform with no always-on cost (no load balancer, no NAT
  gateway, no instance) and a CI gate that rejects forbidden resource types in every plan.

## Long form (resume project section)

**SettleDesk: trade settlement and document reconciliation desk** (C# .NET 10, Angular 22,
AWS Lambda, SQS, S3, DynamoDB, SQL Server, Aurora DSQL, Terraform, Grafana)

- Architected and built a full settlement workflow end to end: document upload, AI field
  extraction, contract and delivery matching, discrepancy resolution and invoice release,
  with five roles and a complete audit trail.
- Put money in a relational database and pipeline state in DynamoDB on purpose: invoice
  release, settlement line and audit entry commit in one transaction, while the processing
  ledger and idempotency keys use conditional writes and TTL. Proved the race with a test
  in which eight workers insert the same invoice and exactly one wins.
  [`SettlementApiTests`]
- Made every stage of the pipeline idempotent and observable: each document carries one
  id through the API and both workers, every attempt is recorded with its delivery number,
  and duplicates are rejected and counted. [ADR-0025, ADR-0026]
- Implemented grain quality settlement: dockage above the contract allowance produces a
  price adjustment per tonne (2.5 percent against 1.0 at CAD 720.00 gives CAD -10.80) and
  holds the invoice until an analyst resolves it. [ADR-0062, `QualityAdjustmentTests`]
- Kept the AI step replaceable and testable: structured field extraction behind one
  interface, with a deterministic parser for offline runs and CI and Claude Haiku behind a
  configuration value, both validated by the same rules. No test or CI job makes a billed
  call. [ADR-0024]
- Built the operations side most portfolio projects skip: an operator console with safe
  redrive, rerun and quarantine, a failure lab with six injectable incidents, seven Grafana
  alerts each linked to a runbook, and two incident reports written from real drills.
  [`docs/runbooks`, `docs/incidents`]
- Ran one codebase in two environments: Kestrel, SQL Server and LocalStack locally from a
  single `docker compose up`; Lambda function URL behind CloudFront with Aurora DSQL in
  the Terraform for AWS, behind a database provider switch with two migration sets and a
  test that keeps them in step. [ADR-0050]
- Designed the cloud deployment to cost nothing while idle and enforced it: a CI job plans
  the Terraform offline on every pull request and fails if the plan contains a load
  balancer, NAT gateway, RDS, EKS, ECS or EC2 resource. Deployment is a manual, approved
  GitHub Actions workflow with OIDC and no stored AWS keys. [`scripts/check-plan.sh`,
  `docs/cost.md`]
- Held the project to engineering discipline throughout: warnings as errors, architecture
  tests that enforce the dependency direction, more than 630 automated tests (504 C# .NET,
  131 Angular, a Playwright end-to-end flow), 77 percent line coverage of `src/` with the
  domain at 99 percent, a secret scan on every commit, pinned image tags, and 63
  architecture decision records. [`docs/PROGRESS.md` Phase 7, `docs/DECISIONS.md`]

## How to talk about it

- Lead with the failure story, not the happy path: "I can break it on purpose, the alert
  fires, the runbook tells me what to do, and the fix is safe to repeat."
- Be exact about the cloud: "The AWS side is Terraform that validates and plans in CI. I
  have not applied it, and here is the list of what that leaves unverified." That answer
  is stronger than a vague "it runs on AWS".
- Know the tradeoffs section of the README: cold starts, Aurora DSQL against SQL Server,
  no SSH box, LocalStack gaps. Naming the weak points first is what a senior engineer does.
- Say "structured field extraction", not "RAG". There is no retrieval in this system.
