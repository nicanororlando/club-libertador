output "key_vault_id" {
  description = "Resource id of the environment's Key Vault."
  value       = azurerm_key_vault.this.id
}

output "key_vault_name" {
  description = "Name of the environment's Key Vault (used by `az keyvault secret set`)."
  value       = azurerm_key_vault.this.name
}

output "secret_ids" {
  description = "Versionless Key Vault secret ids by secret name, for Container App Key Vault references."
  value = merge(
    { for name, secret in azurerm_key_vault_secret.generated : name => secret.versionless_id },
    { for name, secret in azurerm_key_vault_secret.managed : name => secret.versionless_id },
    { for name, secret in azurerm_key_vault_secret.external : name => secret.versionless_id },
  )
}

output "origin_secret" {
  description = "Current origin shared secret, for the edge Worker binding."
  value       = local.generated["origin-shared-secret"]
  sensitive   = true
}

output "rotation_version" {
  description = "Changes when the rotating secrets change, so the runtime restarts and reads the new values."
  value       = local.quarter
}
