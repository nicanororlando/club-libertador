variable "env" {
  description = "Environment name (n2a or prod)."
  type        = string

  validation {
    condition     = contains(["n2a", "prod"], var.env)
    error_message = "env must be n2a or prod (lean mode, DEC-004)."
  }
}

variable "location" {
  description = "Azure region of the Key Vault."
  type        = string
}

variable "resource_group_name" {
  description = "Resource group (created by infra/bootstrap) that holds the Key Vault."
  type        = string
}

variable "tags" {
  description = "Tags every resource gets (app, env, owner, cost-center)."
  type        = map(string)
}

variable "purge_protection_enabled" {
  description = "Purge protection for the vault; on in prod (deletion protection for secrets)."
  type        = bool
}

variable "soft_delete_retention_days" {
  description = "Days a deleted vault or secret can be recovered (7-90)."
  type        = number
  default     = 7

  validation {
    condition     = var.soft_delete_retention_days >= 7 && var.soft_delete_retention_days <= 90
    error_message = "soft_delete_retention_days must be between 7 and 90."
  }
}

variable "managed_secret_names" {
  description = "Names of the secrets whose values Terraform computes elsewhere (for example mongodb-uri)."
  type        = set(string)
  default     = []
}

variable "managed_values" {
  description = "Values for managed_secret_names, by name."
  type        = map(string)
  default     = {}
  sensitive   = true
}

variable "external_secret_names" {
  description = "Names of the secrets set by the owner outside Terraform (created once with a placeholder)."
  type        = set(string)
  default     = []

  validation {
    condition     = alltrue([for name in var.external_secret_names : can(regex("^[a-z0-9-]{1,127}$", name))])
    error_message = "Key Vault secret names use lowercase letters, digits and dashes."
  }
}
