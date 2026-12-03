output "zone_id" {
  description = "Cloudflare zone id."
  value       = data.cloudflare_zone.this.zone_id
}

output "pages_project_name" {
  description = "Pages project the pipeline deploys to (`wrangler pages deploy --project-name`)."
  value       = cloudflare_pages_project.web.name
}

output "url" {
  description = "Public URL of the environment."
  value       = "https://${var.host}"
}

output "auth0_cname_record_id" {
  description = "Id of the Auth0 custom-domain CNAME (the Auth0 module verifies the domain after it exists)."
  value       = one(cloudflare_dns_record.auth0[*].id)
}

output "access_service_token_client_id" {
  description = "Client id of the automation service token (part of EDGE_ACCESS_TOKEN)."
  value       = one(cloudflare_zero_trust_access_service_token.automation[*].client_id)
}

output "access_service_token_client_secret" {
  description = "Client secret of the automation service token (part of EDGE_ACCESS_TOKEN); copy it to automation-n2a once."
  value       = one(cloudflare_zero_trust_access_service_token.automation[*].client_secret)
  sensitive   = true
}

output "access_service_token_header" {
  description = "Header name automation and ZAP send (EDGE_ACCESS_HEADER), or null without Access."
  value       = var.access.enabled ? var.access.service_token_header : null
}
