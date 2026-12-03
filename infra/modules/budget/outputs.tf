output "budget_id" {
  description = "Resource id of the monthly budget."
  value       = azurerm_consumption_budget_resource_group.this.id
}
