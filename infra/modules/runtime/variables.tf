variable "env" {
  description = "Environment name (n2a or prod)."
  type        = string

  validation {
    condition     = contains(["n2a", "prod"], var.env)
    error_message = "env must be n2a or prod (lean mode, DEC-004)."
  }
}

variable "location" {
  description = "Azure region (Brazil South, DEC-006)."
  type        = string
}

variable "resource_group_name" {
  description = "Resource group created by infra/bootstrap."
  type        = string
}

variable "tags" {
  description = "Tags every resource gets (app, env, owner, cost-center)."
  type        = map(string)
}

variable "identity_name" {
  description = "User-assigned identity of club-api (created by infra/bootstrap, Key Vault Secrets User on the resource group)."
  type        = string
}

variable "log_retention_days" {
  description = "Log Analytics retention in days."
  type        = number
  default     = 30

  validation {
    condition     = var.log_retention_days >= 30 && var.log_retention_days <= 730
    error_message = "log_retention_days must be between 30 and 730."
  }
}

variable "log_daily_quota_gb" {
  description = "Daily ingestion cap in GB (-1 = unlimited); keeps the bill bounded, OpenTelemetry goes to Grafana Cloud."
  type        = number
  default     = 0.5
}

variable "initial_image" {
  description = "Image used only when the Container App is created; later versions are deployed by the pipeline."
  type        = string
  default     = "mcr.microsoft.com/dotnet/samples:aspnetapp"
}

variable "cpu" {
  description = "vCPU per replica (consumption plan pairs: 0.25/0.5Gi, 0.5/1Gi, 1/2Gi)."
  type        = number
  default     = 0.5
}

variable "memory" {
  description = "Memory per replica, for example 1Gi."
  type        = string
  default     = "1Gi"

  validation {
    condition     = can(regex("^[0-9.]+Gi$", var.memory))
    error_message = "memory must look like 1Gi."
  }
}

variable "min_replicas" {
  description = "Minimum replicas: 0 on n2a (scale to zero), 1 on prod."
  type        = number

  validation {
    condition     = var.min_replicas >= 0 && var.min_replicas <= 3
    error_message = "min_replicas must be between 0 and 3."
  }
}

variable "max_replicas" {
  description = "Maximum replicas (rate limits are shared through MongoDB, so scaling out is safe)."
  type        = number
  default     = 3

  validation {
    condition     = var.max_replicas >= 1 && var.max_replicas <= 10
    error_message = "max_replicas must be between 1 and 10."
  }
}

variable "concurrent_requests_per_replica" {
  description = "HTTP concurrency that triggers another replica."
  type        = number
  default     = 50
}

variable "env_vars" {
  description = "Plain (non-secret) environment variables of club-api."
  type        = map(string)
  default     = {}

  # DEC-010: the local substitutes (DevAuth, fake Mercado Pago, local media, startup seed) and the Development
  # environment never reach a deployed revision; club-api would refuse to start anyway.
  validation {
    condition = alltrue([
      for name, value in var.env_vars : !can(regex("(?i)^(DevAuth(__|:)|Seed(__|:)OnStartup$)", name))
      && !(can(regex("(?i)^MercadoPago(__|:)Mode$", name)) && lower(value) == "fake")
      && !(can(regex("(?i)^Media(__|:)Mode$", name)) && lower(value) == "local")
      && !(upper(name) == "ASPNETCORE_ENVIRONMENT" && lower(value) == "development")
    ])
    error_message = "Local substitutes (DevAuth:*, MercadoPago:Mode=Fake, Media:Mode=Local, Seed:OnStartup, ASPNETCORE_ENVIRONMENT=Development) are Development only (DEC-010)."
  }
}

variable "secret_env" {
  description = "Secret environment variables: variable name => Key Vault secret name."
  type        = map(string)
  default     = {}

  validation {
    condition     = alltrue([for name in keys(var.secret_env) : !can(regex("(?i)^(DevAuth|Seed|MercadoPago(__|:)Mode|Media(__|:)Mode|ASPNETCORE_ENVIRONMENT)", name))])
    error_message = "Local substitute settings are never secrets and never deployed (DEC-010)."
  }
}

variable "key_vault_secret_ids" {
  description = "Versionless Key Vault secret ids by secret name (from the secrets module)."
  type        = map(string)
}

variable "secrets_version" {
  description = "Changes when rotating secrets change, so a new revision reads them."
  type        = number
}

variable "registry_server" {
  description = "Container registry of the club-api image."
  type        = string
  default     = "ghcr.io"
}

variable "registry_username" {
  description = "Registry user for private GHCR packages; empty when the package is public."
  type        = string
  default     = ""
}

variable "registry_password_secret" {
  description = "Key Vault secret name holding the GHCR read:packages token (GHCR_PULL_TOKEN)."
  type        = string
  default     = "ghcr-pull-token"
}
