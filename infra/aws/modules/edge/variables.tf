variable "name_prefix" {
  type = string
}

variable "web_bucket_name" {
  type = string
}

variable "web_bucket_arn" {
  type = string
}

variable "web_bucket_regional_domain_name" {
  type = string
}

variable "api_function_name" {
  type = string
}

variable "api_function_url" {
  description = "The function URL, for example https://abc123.lambda-url.ca-central-1.on.aws/"
  type        = string
}
