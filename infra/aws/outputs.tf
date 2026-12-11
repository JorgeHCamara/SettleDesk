output "cloudfront_url" {
  description = "Where the app is served."
  value       = "https://${module.edge.domain_name}"
}

output "cloudfront_distribution_id" {
  value = module.edge.distribution_id
}

output "web_bucket" {
  description = "Sync the Angular bundle here."
  value       = module.storage.web_bucket_name
}

output "documents_bucket" {
  value = module.storage.documents_bucket_name
}

output "api_function_name" {
  value = module.compute.api_function_name
}

output "migrate_function_name" {
  description = "Invoke once per deploy: it migrates the database and seeds the demo data."
  value       = module.compute.migrate_function_name
}

output "state_machine_arn" {
  value = module.compute.state_machine_arn
}

output "dsql_endpoint" {
  value = module.data.dsql_endpoint
}
