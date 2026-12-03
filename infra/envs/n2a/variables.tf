# Non-secret values live in <env>.auto.tfvars; account ids come from repository variables (TF_VAR_*), secrets only
# from the pipeline's environment (TF_VAR_* from GitHub secrets). Note: *.auto.tfvars beats TF_VAR_*, so values the
# pipeline decides (backend_enabled on prod, initial_image) are passed with -var.

variable "env" {
  description = "Environment name (n2a or prod; lean mode, DEC-004)."
  type        = string

  validation {
    condition     = contains(["n2a", "prod"], var.env)
    error_message = "env must be n2a or prod."
  }
}

variable "backend_enabled" {
  description = "Create the backend (runtime, data, secrets, Auth0, observability). prod: false until go-live (PROD_BACKEND_ENABLED)."
  type        = bool

  validation {
    condition     = var.env != "n2a" || var.backend_enabled
    error_message = "n2a always runs the full stack."
  }
}

variable "host" {
  description = "Public host: n2a.clublibertador.com or clublibertador.com."
  type        = string
}

variable "zone_name" {
  description = "Cloudflare zone."
  type        = string
  default     = "clublibertador.com"
}

variable "location" {
  description = "Azure region (DEC-006)."
  type        = string
  default     = "brazilsouth"
}

variable "owner" {
  description = "Owner tag value."
  type        = string
  default     = "nicanororlando"
}

variable "owner_email" {
  description = "Receives budget alerts, Grafana alerts and is the Auth0 support email."
  type        = string

  validation {
    condition     = can(regex("^[^@\\s]+@[^@\\s]+\\.[^@\\s]+$", var.owner_email))
    error_message = "owner_email must be an email address."
  }
}

variable "cloudflare_account_id" {
  description = "Cloudflare account id (repository variable CLOUDFLARE_ACCOUNT_ID → TF_VAR_cloudflare_account_id)."
  type        = string
}

variable "atlas_org_id" {
  description = "Atlas organization id (repository variable ATLAS_ORG_ID → TF_VAR_atlas_org_id)."
  type        = string
}

variable "access" {
  description = "Cloudflare Access (non-production only): emails allowed with a one-time PIN, service-token header, bypass paths."
  type = object({
    enabled              = bool
    emails               = optional(list(string), [])
    session_duration     = optional(string, "24h")
    service_token_header = optional(string, "X-Edge-Access-Token")
    bypass_paths         = optional(list(string), [])
  })

  validation {
    condition     = var.access.enabled ? length(var.access.emails) > 0 : true
    error_message = "Access needs at least one allowed email."
  }
}

variable "budget_usd" {
  description = "Monthly Azure budget of the environment in USD."
  type        = number
}

variable "deletion_protection" {
  description = "Atlas termination protection and Key Vault purge protection (prod)."
  type        = bool
}

variable "key_vault_soft_delete_retention_days" {
  description = "Days a deleted Key Vault or secret stays recoverable (security.md §3: 90 in prod, 7 on n2a). Azure doesn't let it change once the vault exists."
  type        = number
  default     = 7

  validation {
    condition     = !var.deletion_protection || var.key_vault_soft_delete_retention_days == 90
    error_message = "With deletion protection (prod), Key Vault keeps deleted secrets 90 days."
  }
}

variable "atlas_instance_size" {
  description = "Atlas tier (delivery.md › Progressive scaling): M0 while building and on n2a, FLEX in prod at go-live (daily snapshots), M10+ the next step (continuous backup with point-in-time restore)."
  type        = string
  default     = "M0"
}

variable "api_cpu" {
  description = "club-api vCPU per replica."
  type        = number
  default     = 0.5
}

variable "api_memory" {
  description = "club-api memory per replica."
  type        = string
  default     = "1Gi"
}

variable "api_min_replicas" {
  description = "club-api minimum replicas (n2a 0, prod 1)."
  type        = number
}

variable "api_max_replicas" {
  description = "club-api maximum replicas."
  type        = number
  default     = 3
}

variable "initial_image" {
  description = "Image used only when the Container App is created (the pipeline passes the image it just built)."
  type        = string
  default     = "mcr.microsoft.com/dotnet/samples:aspnetapp"
}

variable "ghcr_username" {
  description = "GHCR user for private packages (the token is the ghcr-pull-token Key Vault secret); empty for public packages."
  type        = string
  default     = ""
}

variable "aspnetcore_environment" {
  description = "ASPNETCORE_ENVIRONMENT of club-api (N2a or Production)."
  type        = string

  validation {
    condition     = contains(["N2a", "Production"], var.aspnetcore_environment)
    error_message = "aspnetcore_environment must be N2a or Production (local substitutes only run in Development, DEC-010)."
  }
}

variable "external_secret_env" {
  description = "club-api secrets whose values the owner sets in Key Vault: environment variable => secret name."
  type        = map(string)
  default     = {}

  validation {
    condition = alltrue([
      for name in keys(var.external_secret_env) : contains(
        ["MERCADOPAGO_ACCESS_TOKEN", "MERCADOPAGO_WEBHOOK_SECRET", "CLOUDINARY_URL", "VAPID_PRIVATE_KEY", "OTEL_EXPORTER_OTLP_HEADERS"],
        name,
      )
    ])
    error_message = "external_secret_env only maps the owner-set club-api secrets (delivery.md › Variables & secrets); settings, and the local substitutes of DEC-010, never go here."
  }
}

variable "otel_exporter_otlp_endpoint" {
  description = "Grafana Cloud OTLP endpoint (OTEL_EXPORTER_OTLP_ENDPOINT); empty disables export."
  type        = string
  default     = ""

  validation {
    condition     = var.otel_exporter_otlp_endpoint == "" || startswith(var.otel_exporter_otlp_endpoint, "https://")
    error_message = "The OTLP endpoint must be HTTPS."
  }
}

variable "vapid_public_key" {
  description = "Web push VAPID public key (public by design; base64url uncompressed P-256 point). Set it only after vapid-private-key holds the matching private key in Key Vault."
  type        = string
  default     = ""

  # club-api refuses to start with a public key and no matching private key, so the private key goes first.
  validation {
    condition     = var.vapid_public_key == "" || (var.vapid_private_key_in_key_vault && contains(keys(var.external_secret_env), "VAPID_PRIVATE_KEY") && can(regex("^B[A-Za-z0-9_-]{86}$", var.vapid_public_key)))
    error_message = "vapid_public_key must be a base64url P-256 public key (87 characters, starting with B), and needs VAPID_PRIVATE_KEY in external_secret_env and vapid_private_key_in_key_vault = true (set vapid-private-key in Key Vault first)."
  }
}

variable "vapid_private_key_in_key_vault" {
  description = "Set to true once the owner has written the matching private key to the vapid-private-key Key Vault secret."
  type        = bool
  default     = false
}

variable "vapid_subject" {
  description = "Web push VAPID subject (mailto: or https: URL)."
  type        = string
  default     = ""

  validation {
    condition     = var.vapid_subject == "" || can(regex("^(mailto:[^@\\s]+@[^@\\s]+|https://\\S+)$", var.vapid_subject))
    error_message = "vapid_subject must be a mailto: address or an https: URL."
  }
}

variable "bootstrap_admin_email" {
  description = "BOOTSTRAP_ADMIN_EMAIL for the first admin; remove after first use."
  type        = string
  default     = ""
}

variable "auth0_tenant_domain" {
  description = "Canonical Auth0 tenant domain (AUTH0_MGMT_DOMAIN)."
  type        = string
}

variable "auth0_custom_domain" {
  description = "Auth0 custom domain (empty to use the tenant domain)."
  type        = string
  default     = ""
}

variable "auth0_breached_password_detection" {
  description = "Auth0 breached-password detection (needs a plan that includes it)."
  type        = bool
  default     = false
}

variable "auth0_local_app_enabled" {
  description = "Create the web-local application (n2a tenant only)."
  type        = bool
  default     = false
}

variable "auth0_automation_management_client_enabled" {
  description = "Create the automation-management M2M client (n2a only)."
  type        = bool
  default     = false
}

variable "automation_users" {
  description = "Synthetic automation accounts by key."
  type = map(object({
    email = string
    name  = string
  }))
  default = {}
}

variable "google_client_id" {
  description = "Google OAuth client id; empty keeps the google-oauth2 connection out (docs/runbooks/auth0-setup.md)."
  type        = string
  default     = ""
}

variable "google_client_secret" {
  description = "Google OAuth client secret (secret AUTH0_GOOGLE_CLIENT_SECRET → TF_VAR_google_client_secret)."
  type        = string
  default     = ""
  sensitive   = true
  ephemeral   = true
}

variable "google_client_secret_version" {
  description = "Bump to push a rotated Google client secret."
  type        = number
  default     = 1
}

variable "auth0_email_provider" {
  description = "Custom Auth0 email provider (null = Auth0's test sender)."
  type = object({
    name                 = string
    default_from_address = string
    domain               = optional(string)
    region               = optional(string)
  })
  default = null
}

variable "auth0_email_provider_api_key" {
  description = "API key of the email provider (secret AUTH0_EMAIL_PROVIDER_API_KEY → TF_VAR_auth0_email_provider_api_key)."
  type        = string
  default     = ""
  sensitive   = true
}

variable "grafana_url" {
  description = "Grafana Cloud stack URL (the service-account token is GRAFANA_AUTH from GRAFANA_CLOUD_TOKEN)."
  type        = string

  validation {
    condition     = startswith(var.grafana_url, "https://")
    error_message = "grafana_url must be HTTPS."
  }
}

variable "alerts_paused" {
  description = "Create the Grafana alert rules paused (n2a)."
  type        = bool
  default     = false
}

variable "automation_password_version" {
  description = "Bump to rotate the automation passwords (docs/runbooks/automation-accounts.md)."
  type        = number
  default     = 1
}
