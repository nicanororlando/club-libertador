data "azuread_client_config" "current" {}

resource "azurerm_resource_group" "env" {
  for_each = var.environments

  name     = "rg-clublibertador-${each.key}"
  location = var.location
  tags     = merge(var.tags, { env = each.key, component = "platform" })
}

# club-api's runtime identity: reads its environment's Key Vault secrets, nothing else.
resource "azurerm_user_assigned_identity" "club_api" {
  for_each = var.environments

  name                = "id-club-api-${each.key}"
  location            = var.location
  resource_group_name = azurerm_resource_group.env[each.key].name
  tags                = merge(var.tags, { env = each.key, component = "club-api" })
}

resource "azurerm_role_assignment" "club_api_secrets" {
  for_each = var.environments

  scope                = azurerm_resource_group.env[each.key].id
  role_definition_name = "Key Vault Secrets User"
  principal_id         = azurerm_user_assigned_identity.club_api[each.key].principal_id
  principal_type       = "ServicePrincipal"
}

# --- GitHub Actions identities (OIDC, no client secrets) ---
# One per environment, trusted only for jobs of that GitHub environment (prod: reviewer, main only). There is no
# identity for pull requests or for jobs without an environment: a plan reads Key Vault and Container App secrets, so
# it runs inside its environment like an apply (infra-ci.yml: n2a plans on PRs, prod plans from main).

resource "azuread_application" "apply" {
  for_each = var.environments

  display_name = "github-clublibertador-${each.key}"
  owners       = [data.azuread_client_config.current.object_id]
  notes        = "Terraform apply and deploys for ${each.key} (GitHub environment ${each.key})."
}

resource "azuread_service_principal" "apply" {
  for_each = var.environments

  client_id = azuread_application.apply[each.key].client_id
  owners    = [data.azuread_client_config.current.object_id]
}

resource "azuread_application_federated_identity_credential" "apply" {
  for_each = var.environments

  application_id = azuread_application.apply[each.key].id
  display_name   = "github-environment-${each.key}"
  issuer         = local.oidc_issuer
  audiences      = local.oidc_audience
  subject        = "repo:${local.repo}:environment:${each.key}"
}

resource "azurerm_role_assignment" "apply_contributor" {
  for_each = var.environments

  scope                = azurerm_resource_group.env[each.key].id
  role_definition_name = "Contributor"
  principal_id         = azuread_service_principal.apply[each.key].object_id
  principal_type       = "ServicePrincipal"
}

resource "azurerm_role_assignment" "apply_secrets" {
  for_each = var.environments

  scope                = azurerm_resource_group.env[each.key].id
  role_definition_name = "Key Vault Secrets Officer"
  principal_id         = azuread_service_principal.apply[each.key].object_id
  principal_type       = "ServicePrincipal"
}
