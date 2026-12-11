variable "name_prefix" {
  type = string
}

variable "extract_timeout_seconds" {
  description = "Timeout of the function that consumes the ingest queue."
  type        = number
}

variable "match_timeout_seconds" {
  description = "Timeout of the function that consumes the match queue."
  type        = number
}

variable "max_receive_count" {
  type    = number
  default = 3
}
