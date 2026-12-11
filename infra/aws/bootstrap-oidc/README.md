# bootstrap-oidc

A small Terraform root that the owner applies **once, from a terminal**. The deploy
workflow cannot create these things for itself, because it needs them to sign in.

It creates:

- the GitHub Actions OIDC provider (`token.actions.githubusercontent.com`),
- the role `settledesk-github-deploy`. Only a job of the repository
  `JorgeHCamara/SettleDesk` that runs in the GitHub environment `production` can assume
  it (`sub` = `repo:JorgeHCamara/SettleDesk:environment:production`). No access keys exist.
- two policies for that role. They are limited to resources whose name starts with the
  prefix, where AWS allows that,
- the S3 bucket `settledesk-tfstate-<account id>` for the Terraform state of `infra/aws`.
  It is versioned, encrypted (SSE-S3), closed to the public and refuses plain HTTP.
  Only the deploy workflow uses it.

Nothing here costs money, apart from a few cents for the state bucket.

## One-time steps

Applying needs approval from Jorge. It changes AWS.

1. Sign in to the AWS account in a terminal as an administrator (for example
   `aws sso login`). Check the account: `aws sts get-caller-identity`.
2. In this folder:

   ```sh
   terraform init
   terraform plan
   terraform apply
   ```

   Without a local Terraform 1.17.x, use the pinned image:

   ```sh
   MSYS_NO_PATHCONV=1 docker run --rm -it -v "$PWD:/work" -w /work \
     -v "$HOME/.aws:/root/.aws:ro" -e AWS_PROFILE -e AWS_REGION \
     hashicorp/terraform:1.17.3 apply
   ```

   If the account already has the GitHub OIDC provider, add
   `-var create_oidc_provider=false`. An account can hold only one.
3. Copy the outputs into GitHub (Settings, then Environments, then `production`,
   then Variables):

   | Output | Variable |
   | --- | --- |
   | `deploy_role_arn` | `AWS_DEPLOY_ROLE_ARN` |
   | `state_bucket` | `TF_STATE_BUCKET` |
   | `aws_region` | `AWS_REGION` |

   Also set `BUDGET_EMAIL` there. None of these are secrets.
4. Protect the `production` environment in GitHub: add a required reviewer. The role
   trusts the environment name, so the environment is the gate.
5. Keep the local state file of this folder (`terraform.tfstate`, git-ignored). You need
   it to change or remove these resources later.

The deploy workflow then writes a backend override file next to `infra/aws/versions.tf`
before `terraform init`:

```hcl
terraform {
  backend "s3" {
    bucket       = "<TF_STATE_BUCKET>"
    key          = "settledesk/terraform.tfstate"
    region       = "ca-central-1"
    encrypt      = true
    use_lockfile = true
  }
}
```

The key must be `<name_prefix>/terraform.tfstate`. The role may only read and write that
object and its lock file.

## Removing it

Run `scripts/teardown-aws.sh` first. Then empty the state bucket (all versions) and run
`terraform destroy` here.

## Not verified

- The two policies were written from the list of resources in `infra/aws`. They have
  never been used against a real account. The first deploy can fail with
  `AccessDenied` on an action that is missing. Add that action here and apply again.
- The role may create roles named `settledesk-*` and pass them to Lambda, Step Functions
  and EventBridge Scheduler. Someone who can change the workflow in the `production`
  environment could use that to gain more rights. A permissions boundary would close
  this. It is not in place.
- Whether the tag conditions on the Aurora DSQL actions work as written.
