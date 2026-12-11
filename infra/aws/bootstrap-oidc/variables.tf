variable "name_prefix" {
  description = "Must match name_prefix of infra/aws: the deploy role is limited to resources with this prefix."
  type        = string
  default     = "settledesk"
}

variable "aws_region" {
  type    = string
  default = "ca-central-1"
}

variable "github_repository" {
  description = "owner/name of the only repository that may assume the deploy role."
  type        = string
  default     = "JorgeHCamara/SettleDesk"
}

variable "github_environment" {
  description = "GitHub environment that the deploy job must run in."
  type        = string
  default     = "production"
}

variable "create_oidc_provider" {
  description = "false when the account already has the GitHub OIDC provider (an account can hold only one per URL)."
  type        = bool
  default     = true
}
