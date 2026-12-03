output "container_app_name" {
  description = "Name of the club-api Container App (deploys run `az containerapp update -n <name>`)."
  value       = azurerm_container_app.club_api.name
}

output "container_app_fqdn" {
  description = "Direct FQDN of the Container App: the Worker's origin; direct calls get 403 (ORIGIN_DIRECT_URL)."
  value       = azurerm_container_app.club_api.ingress[0].fqdn
}

output "log_analytics_workspace_id" {
  description = "Log Analytics workspace of the Container Apps environment."
  value       = azurerm_log_analytics_workspace.this.id
}
