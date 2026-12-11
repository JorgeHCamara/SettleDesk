# Versions were checked against the Terraform releases page and the Terraform Registry
# on 2026-12-10. The provider versions are pinned exactly; .terraform.lock.hcl holds
# their checksums.
terraform {
  required_version = "~> 1.17.0"

  required_providers {
    aws = {
      source  = "hashicorp/aws"
      version = "= 6.75.0"
    }
    random = {
      source  = "hashicorp/random"
      version = "= 3.9.1"
    }
  }

  # No backend block on purpose: state is local by default.
  # The deploy workflow adds an S3 backend override file (backend_override.tf) at run
  # time. It points at the state bucket that infra/aws/bootstrap-oidc creates.
}
