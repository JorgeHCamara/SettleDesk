# infra/aws

Terraform for SettleDesk in AWS, in `ca-central-1`. It is serverless end to end:
CloudFront, S3, Lambda with a function URL, SQS, DynamoDB, Aurora DSQL, Step Functions
and EventBridge Scheduler. There is no VPC, no load balancer, no NAT gateway and no
instance of any kind. Nothing bills while idle. The cost math is in `docs/cost.md`.

**Applying needs approval from Jorge.** `fmt`, `validate` and `plan` are always fine.

## What each module creates

| Module | Creates |
| --- | --- |
| `storage` | The documents bucket (`incoming/`, `processed/`, `quarantine/`; private, SSE-S3, `quarantine/` expires after 30 days) and the web bucket for the Angular bundle (private). |
| `queues` | `ingest-queue` and `match-queue`, each with a dead-letter queue. A message moves there after 3 receives. Visibility timeout is 6 x the function timeout + 5 s. Dead letters are kept 14 days. |
| `data` | The DynamoDB tables `ledger`, `idempotency` and `events` (on-demand; same keys as `infra/local/bootstrap/bootstrap.sh`) and one single-Region Aurora DSQL cluster. |
| `compute` | Five C# .NET functions on the `dotnet10` runtime (`api`, `migrate`, `extract`, `match`, `reconcile`), each with its own role and log group. The API function URL (IAM auth). The two SQS event source mappings. The `reconcile` state machine and the nightly schedule. |
| `edge` | The CloudFront distribution: the web bucket by default, `/api/*` to the function URL. Both origins use origin access control, so neither can be reached directly. A CloudFront Function sends Angular routes to `/index.html`. |
| `observability` | The SNS topic `alarms` with an email subscription, and 9 CloudWatch alarms (14 with `extra_alarms = true`). |
| `budget` | One monthly cost budget with emails at 80 % actual and 100 % forecast. |

The root module adds what joins them: the random bucket suffix, the S3 notification from
`incoming/` to the ingest queue, and the two secrets in SSM Parameter Store.

All names start with `name_prefix` (default `settledesk`). Every resource that can carry
tags gets `Project = SettleDesk` and `ManagedBy = terraform`.

## Variables

Only `budget_email` has no default. See `variables.tf` and `terraform.tfvars.example`.

`worker_reserved_concurrency` (default 2) caps the three workers. Lambda keeps 100 units
of concurrency unreserved. A new AWS account can have a quota so low that nothing can be
reserved, and the apply fails. Use `-var worker_reserved_concurrency=-1` there. The SQS
mappings still limit extract and match to 2 at a time.

## Secrets

The JWT signing key and the seed user password are made by Terraform during apply and
stored as SecureString parameters:

- `/settledesk/jwt-signing-key`
- `/settledesk/seed-user-password`

They are `ephemeral` values written through the write-only argument `value_wo`. They are
not in the plan, not in the state and not in the repository. To rotate them, raise
`secrets_version` in `main.tf` and apply. To read the seed password:
`aws ssm get-parameter --name /settledesk/seed-user-password --with-decryption`.

For `extraction_provider = "Claude"`, create `/settledesk/anthropic-api-key` yourself as a
SecureString. Terraform does not manage it, so the key never passes through Terraform.

## Running Terraform

There is no need for a local Terraform. Use the pinned image from the repository root
(Git Bash syntax):

```sh
TF="docker run --rm -v $(pwd -W 2>/dev/null || pwd):/work -w /work/infra/aws hashicorp/terraform:1.17.3"
export MSYS_NO_PATHCONV=1

$TF fmt -check -recursive
$TF init -backend=false
$TF validate
$TF plan -input=false -lock=false -var offline_plan=true -var budget_email=ci@example.invalid
```

On Linux or macOS use `-v "$PWD:/work"`.

On Windows the provider binary is slow to load from a bind mount (`init` and `validate`
can hang for many minutes). Keep Terraform's working data in a Docker volume instead:
add `-v sd-tfdata-aws:/tfdata -e TF_DATA_DIR=/tfdata` to the `docker run` line.

The plan reads `api.zip`, `extract.zip`, `match.zip` and `reconcile.zip` from
`lambda_package_dir` (default `../../artifacts/lambda`, git-ignored). CI builds them. For
a plan on a fresh clone, any zip files with those names are enough.

### The offline plan

`-var offline_plan=true` makes the provider skip every call to AWS and use dummy keys.
CI uses it to prove that the configuration plans, with no account at all. No data source
in this configuration calls AWS, which is why it works. **Never apply with
`offline_plan=true`.**

### State

State is local by default. There is no `backend` block in this folder. The deploy
workflow writes a `backend_override.tf` at run time that points at the S3 state bucket
from `bootstrap-oidc` (key `settledesk/terraform.tfstate`). Local state files are
git-ignored. Do not mix the two: a stack deployed by the workflow must be changed or
destroyed with the S3 state.

## Deploy order

1. **Once:** apply `bootstrap-oidc` from a terminal and set the GitHub variables. See
   `bootstrap-oidc/README.md`.
2. **Deploy workflow** (GitHub Actions, environment `production`): builds the four zips,
   assumes the deploy role through OIDC, runs `terraform apply` here.
3. **Invoke migrate:** `aws lambda invoke --function-name settledesk-migrate out.json`.
   It migrates the Aurora DSQL schema and seeds the demo data. Run it on every deploy.
4. **Sync the web bucket:** `aws s3 sync web/dist/<app>/browser s3://<web_bucket> --delete`.
5. **Invalidate:** `aws cloudfront create-invalidation --distribution-id <id> --paths "/*"`.
6. Open the `cloudfront_url` output. Confirm the SNS subscription email, or no alarm
   email will arrive.

To remove everything: `scripts/teardown-aws.sh`.

## What the web app must do behind CloudFront

CloudFront signs every request to the function URL (origin access control, `always`).
Two things follow. Both are already handled in `web/src/app/core`:

- CloudFront replaces the `Authorization` header with its own signature. The token
  travels in `X-SettleDesk-Authorization` as well, and the API reads it from there.
- For `POST`, `PUT` and `PATCH`, the browser must send the SHA-256 of the body in
  `x-amz-content-sha256`. Lambda rejects the request without it.

## Grafana Cloud (manual steps)

Terraform creates no credentials for Grafana. Do this by hand if you want dashboards in
Grafana Cloud. Remove it again when you no longer use it.

1. In Grafana Cloud, add a **CloudWatch** data source. Choose the authentication it
   offers for AWS: prefer **Assume role**. Grafana shows an account id and an external id.
2. In IAM, create a role named `settledesk-grafana-cloudwatch-read`. Trust the Grafana
   account id from step 1 and require the external id. Tag it `Project = SettleDesk`.
3. Give the role a read-only policy: `cloudwatch:DescribeAlarms`,
   `cloudwatch:DescribeAlarmsForMetric`, `cloudwatch:GetMetricData`,
   `cloudwatch:ListMetrics`, `logs:DescribeLogGroups`, `logs:GetLogEvents`,
   `logs:GetLogGroupFields`, `logs:GetQueryResults`, `logs:StartQuery`, `logs:StopQuery`,
   `tag:GetResources`. No write action.
4. Put the role ARN in the data source. Set the default Region to `ca-central-1`. Save
   and test.
5. Only if your Grafana plan cannot assume a role: create an IAM user with the same
   policy and one access key, and paste the key into Grafana only. Never into this
   repository, `.env` or a workflow. Delete the user when you stop.
6. Build panels from the namespaces `AWS/Lambda`, `AWS/SQS`, `AWS/States` and
   `SettleDesk` (the application metrics, written as embedded metric format).

Each `GetMetricData` call from Grafana is billed by CloudWatch. Keep refresh intervals
long. See `docs/cost.md`.

## Not verified

Nothing here has been applied. There is no AWS account on the machine that wrote it.
`validate` and an offline `plan` pass. These points can only be checked in a real account:

- **The apply itself.** A plan does not prove that AWS accepts every value.
- **`dotnet10` on Lambda in `ca-central-1`**, and that the handlers start. The zips
  used for the plan were placeholders.
- **Aurora DSQL in `ca-central-1`** and the endpoint name. The provider does not export
  the endpoint, so the output builds it as `<identifier>.dsql.<region>.on.aws`, the
  format in the Aurora DSQL user guide.
- **The IAM policies.** They list the actions the code calls today. A missing action
  shows up as `AccessDenied` in the function logs. In particular: reading SecureString
  parameters with the AWS managed key `aws/ssm` without a `kms:Decrypt` statement, the
  resource form for `ssm:GetParametersByPath`, and `lambda:UpdateEventSourceMapping`
  limited to the two mapping ARNs.
- **The account id trick.** Roles for Step Functions and EventBridge Scheduler limit
  their trust to this account. The id is cut out of a log group ARN, because the usual
  data source does not work offline.
- **Write-only secrets.** That SSM receives the generated values, and that nothing
  about them appears in a real state file.
- **CloudFront to the function URL**: the two Lambda permissions, the signed requests,
  and uploads through `/api/*` with the body hash header. Request bodies through a
  function URL are limited by Lambda's payload size.
- **The S3 notification** reaching the ingest queue, and the nightly schedule starting
  the state machine.
- **Reserved concurrency** on the target account (see Variables).
- **The alarms**: that each metric and dimension name matches what AWS publishes,
  `Url5xxCount` above all.
- **The deploy role's policies** in `bootstrap-oidc`.
- **`scripts/teardown-aws.sh`** has only been syntax-checked and tested for refusing to
  run without the word `TEARDOWN`.
