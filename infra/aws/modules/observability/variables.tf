variable "name_prefix" {
  type = string
}

variable "email" {
  type = string
}

variable "extra_alarms" {
  type = bool
}

variable "dead_letter_queue_names" {
  description = "Dead-letter queue names by short key (ingest, match)."
  type        = map(string)
}

variable "source_queue_names" {
  description = "Work queue names by short key (ingest, match)."
  type        = map(string)
}

variable "function_names" {
  description = "All function names by key."
  type        = map(string)
}

variable "worker_function_names" {
  type = list(string)
}

variable "api_function_name" {
  type = string
}

variable "state_machine_arn" {
  type = string
}
