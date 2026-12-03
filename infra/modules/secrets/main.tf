data "azurerm_client_config" "current" {}

locals {
  # Rotation by calendar quarter (about every 90 days), at the first apply after the quarter starts. Two slots
  # alternate: slot "a" regenerates at the start of even quarters, slot "b" at odd ones, so the newest slot is the
  # current value and the other one is the previous value, still accepted by club-api during the rotation.
  now           = plantimestamp()
  quarter       = tonumber(formatdate("YYYY", local.now)) * 4 + floor((tonumber(formatdate("M", local.now)) - 1) / 3)
  a_is_current  = local.quarter % 2 == 0
  slot_a_period = floor(local.quarter / 2)
  slot_b_period = floor((local.quarter + 1) / 2)

  rotating = toset(["origin-shared-secret", "credential-signing-key"])
  slots = {
    for pair in setproduct(local.rotating, ["a", "b"]) : "${pair[0]}-${pair[1]}" => {
      name = pair[0]
      slot = pair[1]
    }
  }

  # Placeholders must pass club-api's startup validation (ValidateOnStart), so the first revision starts before the
  # owner sets the real values: CLOUDINARY_URL must parse as cloudinary://key:secret@cloud and
  # OTEL_EXPORTER_OTLP_HEADERS as key=value. The integrations answer 503 until the real values are set.
  placeholders = {
    cloudinary-url             = "cloudinary://pending-owner:pending-owner@pending-owner"
    otel-exporter-otlp-headers = "X-Pending-Owner=true"
  }

  generated_names = setunion(local.rotating, [for name in local.rotating : "${name}-previous"])
  generated = merge(
    { for name in local.rotating : name => random_password.rotating["${name}-${local.a_is_current ? "a" : "b"}"].result },
    { for name in local.rotating : "${name}-previous" => random_password.rotating["${name}-${local.a_is_current ? "b" : "a"}"].result },
  )
}

resource "random_string" "suffix" {
  length  = 4
  special = false
  upper   = false
}

resource "random_password" "rotating" {
  for_each = local.slots

  length  = 48
  special = false

  keepers = {
    period = each.value.slot == "a" ? local.slot_a_period : local.slot_b_period
  }
}

# Public network access stays on: Container Apps on the consumption plan have no VNet or static egress and the
# deploy runners are GitHub-hosted. Access is RBAC only (no access policies), per identity, per resource group.
#trivy:ignore:AVD-AZU-0013
resource "azurerm_key_vault" "this" {
  name                       = "kv-clublib-${var.env}-${random_string.suffix.result}"
  location                   = var.location
  resource_group_name        = var.resource_group_name
  tenant_id                  = data.azurerm_client_config.current.tenant_id
  sku_name                   = "standard"
  rbac_authorization_enabled = true
  purge_protection_enabled   = var.purge_protection_enabled
  soft_delete_retention_days = var.soft_delete_retention_days
  tags                       = merge(var.tags, { component = "secrets" })
}

resource "azurerm_key_vault_secret" "generated" {
  for_each = local.generated_names

  name         = each.key
  value        = local.generated[each.key]
  key_vault_id = azurerm_key_vault.this.id
  content_type = "generated"
  tags         = merge(var.tags, { component = "secrets", rotation = "quarterly" })
}

resource "azurerm_key_vault_secret" "managed" {
  for_each = var.managed_secret_names

  name         = each.key
  value        = var.managed_values[each.key]
  key_vault_id = azurerm_key_vault.this.id
  content_type = "terraform"
  tags         = merge(var.tags, { component = "secrets" })
}

# Values that come from outside Terraform (Mercado Pago, Cloudinary, VAPID, OTLP headers, GHCR): Terraform creates
# the secret with a placeholder once (write-only, never in state); the owner sets the real value with
# `az keyvault secret set` (docs/runbooks/go-live-owner-checklist.md) and Terraform never reads or reverts it.
resource "azurerm_key_vault_secret" "external" {
  for_each = var.external_secret_names

  name             = each.key
  value_wo         = lookup(local.placeholders, each.key, "pending-owner")
  value_wo_version = 1
  key_vault_id     = azurerm_key_vault.this.id
  content_type     = "external"
  tags             = merge(var.tags, { component = "secrets" })
}
