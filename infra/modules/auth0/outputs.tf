output "issuer_domain" {
  description = "Domain the tokens are issued from (AUTH0_DOMAIN for club-api and /config.json): the custom domain when set."
  value       = local.custom_domain_enabled ? var.custom_domain : var.tenant_domain
}

output "audience" {
  description = "API identifier (AUTH0_AUDIENCE)."
  value       = auth0_resource_server.api.identifier
}

output "spa_client_id" {
  description = "Client id of the web SPA (AUTH0_SPA_CLIENT_ID in /config.json)."
  value       = auth0_client.web.client_id
}

output "local_client_id" {
  description = "Client id of web-local, for apps/web local config (null when not created)."
  value       = one(auth0_client.web_local[*].client_id)
}

output "management_client_id" {
  description = "AUTH0_MGMT_CLIENT_ID for club-api."
  value       = auth0_client.management.client_id
}

output "management_client_secret" {
  description = "AUTH0_MGMT_CLIENT_SECRET for club-api (written to Key Vault)."
  value       = auth0_client_credentials.management.client_secret
  sensitive   = true
}

output "automation_management_client_id" {
  description = "AUTOMATION_AUTH0_MGMT_CLIENT_ID (n2a only)."
  value       = one(auth0_client.automation_management[*].client_id)
}

output "automation_management_client_secret" {
  description = "AUTOMATION_AUTH0_MGMT_CLIENT_SECRET (n2a only)."
  value       = one(auth0_client_credentials.automation_management[*].client_secret)
  sensitive   = true
}

output "custom_domain_cname" {
  description = "CNAME the edge module creates for the custom domain (name and Auth0 target), or null."
  value = local.custom_domain_enabled ? {
    name   = var.custom_domain
    target = auth0_custom_domain.this[0].verification[0].methods[0].record
  } : null
}

output "automation_users" {
  description = "Automation account emails by key (AUTOMATION_USER, AUTOMATION_ADMIN_USER)."
  value       = { for key, user in auth0_user.automation : key => user.email }
}

output "automation_passwords" {
  description = "Generated automation passwords by key; copied once into the automation-<env> GitHub environment."
  value       = { for key, password in random_password.automation : key => password.result }
  sensitive   = true
}

output "google_enabled" {
  description = "Whether the google-oauth2 connection exists."
  value       = local.google_enabled
}
