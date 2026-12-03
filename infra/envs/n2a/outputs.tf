output "url" {
  description = "Public URL of the environment."
  value       = module.edge.url
}

output "pages_project_name" {
  description = "Cloudflare Pages project (`wrangler pages deploy --project-name`)."
  value       = module.edge.pages_project_name
}

output "resource_group_name" {
  description = "Azure resource group of the environment."
  value       = local.resource_group_name
}

output "container_app_name" {
  description = "club-api Container App (empty while the backend is disabled)."
  value       = try(module.runtime[0].container_app_name, "")
}

output "origin_direct_url" {
  description = "Direct Container App URL for the origin check (ORIGIN_DIRECT_URL); must answer 403."
  value       = try("https://${module.runtime[0].container_app_fqdn}", "")
}

output "key_vault_name" {
  description = "Key Vault where the owner sets external secret values."
  value       = try(module.secrets[0].key_vault_name, "")
}

output "atlas_backup" {
  description = "Backup mode of the Atlas tier (none on M0; daily snapshots on FLEX; point-in-time on M10+); empty while the backend is disabled."
  value       = try(module.data[0].backup, "")
}

output "web_config" {
  description = "Runtime settings the pipeline writes to /config.json (launchMode is added by the workflow)."
  value = {
    auth0Domain   = try(module.auth0[0].issuer_domain, "")
    auth0ClientId = try(module.auth0[0].spa_client_id, "")
    auth0Audience = try(module.auth0[0].audience, "")
    environment   = var.env
  }
}

output "auth0_local_client_id" {
  description = "Client id of web-local (n2a): apps/web local config when using the real tenant."
  value       = try(module.auth0[0].local_client_id, null)
}

output "auth0_google_enabled" {
  description = "Whether the google-oauth2 connection exists."
  value       = try(module.auth0[0].google_enabled, false)
}

output "automation_users" {
  description = "Automation account emails (AUTOMATION_USER, AUTOMATION_ADMIN_USER)."
  value       = try(module.auth0[0].automation_users, {})
}

output "automation_passwords" {
  description = "Generated automation passwords; the owner copies them once to automation-<env> (docs/runbooks/automation-accounts.md)."
  value       = try(module.auth0[0].automation_passwords, {})
  sensitive   = true
}

output "automation_management_client_id" {
  description = "AUTOMATION_AUTH0_MGMT_CLIENT_ID (n2a)."
  value       = try(module.auth0[0].automation_management_client_id, null)
}

output "automation_management_client_secret" {
  description = "AUTOMATION_AUTH0_MGMT_CLIENT_SECRET (n2a)."
  value       = try(module.auth0[0].automation_management_client_secret, null)
  sensitive   = true
}

output "edge_access_header" {
  description = "EDGE_ACCESS_HEADER for automation and ZAP (null without Access)."
  value       = module.edge.access_service_token_header
}

output "edge_access_token" {
  description = "EDGE_ACCESS_TOKEN: the service-token JSON Access reads from the single header."
  sensitive   = true
  value = module.edge.access_service_token_client_id == null ? null : jsonencode({
    "cf-access-client-id"     = module.edge.access_service_token_client_id
    "cf-access-client-secret" = module.edge.access_service_token_client_secret
  })
}
