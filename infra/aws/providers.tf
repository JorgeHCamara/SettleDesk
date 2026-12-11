provider "aws" {
  region = var.aws_region

  # offline_plan = true lets CI run `terraform plan` with no AWS account at all.
  # The provider then skips every call it would make at start-up and uses dummy keys.
  # Never apply with offline_plan = true.
  access_key                  = var.offline_plan ? "offline" : null
  secret_key                  = var.offline_plan ? "offline" : null
  skip_credentials_validation = var.offline_plan
  skip_requesting_account_id  = var.offline_plan
  skip_metadata_api_check     = var.offline_plan
  skip_region_validation      = var.offline_plan

  default_tags {
    tags = {
      Project   = "SettleDesk"
      ManagedBy = "terraform"
    }
  }
}
