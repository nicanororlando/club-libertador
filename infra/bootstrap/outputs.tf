output "azure_tenant_id" {
  description = "Entra tenant id (AZURE_TENANT_ID)."
  value       = data.azuread_client_config.current.tenant_id
}

output "azure_subscription_id" {
  description = "Subscription id (AZURE_SUBSCRIPTION_ID)."
  value       = var.azure_subscription_id
}

output "apply_client_ids" {
  description = "Client id of each environment's apply identity (AZURE_CLIENT_ID in the GitHub environment)."
  value       = { for env, app in azuread_application.apply : env => app.client_id }
}


output "resource_groups" {
  description = "Resource group per environment."
  value       = { for env, rg in azurerm_resource_group.env : env => rg.name }
}

output "club_api_identities" {
  description = "club-api user-assigned identity per environment."
  value       = { for env, identity in azurerm_user_assigned_identity.club_api : env => identity.name }
}

output "hcp_workspaces" {
  description = "HCP Terraform workspaces (local execution)."
  value       = { for env, ws in tfe_workspace.env : env => ws.name }
}

output "cloudflare_zone_id" {
  description = "Zone id of clublibertador.com."
  value       = data.cloudflare_zone.this.zone_id
}
