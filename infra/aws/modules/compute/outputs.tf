output "function_names" {
  description = "Function names by key: api, migrate, extract, match, reconcile."
  value       = local.function_names
}

output "worker_function_names" {
  value = [for key, _ in local.workers : local.function_names[key]]
}

output "api_function_name" {
  value = aws_lambda_function.api.function_name
}

output "api_function_url" {
  value = aws_lambda_function_url.api.function_url
}

output "migrate_function_name" {
  value = aws_lambda_function.migrate.function_name
}

output "state_machine_arn" {
  value = aws_sfn_state_machine.reconcile.arn
}
