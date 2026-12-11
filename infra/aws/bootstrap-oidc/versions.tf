# Applied once by the owner from a terminal, with the owner's own credentials.
# State is local and stays on the owner's machine (*.tfstate is git-ignored).
terraform {
  required_version = "~> 1.17.0"

  required_providers {
    aws = {
      source  = "hashicorp/aws"
      version = "= 6.75.0"
    }
  }
}

provider "aws" {
  region = var.aws_region

  default_tags {
    tags = {
      Project   = "SettleDesk"
      ManagedBy = "terraform"
    }
  }
}
