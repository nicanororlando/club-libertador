variable "env" {
  description = "Environment name (n2a or prod)."
  type        = string

  validation {
    condition     = contains(["n2a", "prod"], var.env)
    error_message = "env must be n2a or prod (lean mode, DEC-004)."
  }
}

variable "host" {
  description = "Public host of the environment's web app (callbacks are https://<host>/callback)."
  type        = string

  validation {
    condition     = can(regex("^([a-z0-9-]+\\.)+[a-z]{2,}$", var.host))
    error_message = "host must be a lowercase DNS name without scheme: the web app's URLs are always HTTPS."
  }
}

variable "tenant_domain" {
  description = "Canonical tenant domain, for example clublibertador-n2a.us.auth0.com (AUTH0_MGMT_DOMAIN)."
  type        = string

  validation {
    condition     = can(regex("^[a-z0-9-]+(\\.[a-z]{2})?\\.auth0\\.com$", var.tenant_domain))
    error_message = "tenant_domain must be the <tenant>[.<region>].auth0.com domain."
  }
}

variable "custom_domain" {
  description = "Auth0 custom domain (auth.<host>), or empty to use the tenant domain."
  type        = string
  default     = ""
}

variable "custom_domain_dns_record_id" {
  description = "Id of the CNAME the edge module creates for the custom domain; verification waits for it."
  type        = string
  default     = null
}

variable "support_email" {
  description = "Support email shown on Universal Login."
  type        = string
}

variable "logo_url" {
  description = "HTTPS URL of the logo shown on Universal Login and the consent screens."
  type        = string

  validation {
    condition     = startswith(var.logo_url, "https://")
    error_message = "logo_url must be HTTPS."
  }
}

variable "brand_colors" {
  description = "Universal Login colors (design-system.md tokens primary and surface-subtle)."
  type = object({
    primary         = string
    page_background = string
  })
  default = {
    primary         = "#165a3c"
    page_background = "#f8f9f7"
  }
}

variable "breached_password_detection" {
  description = "Breached-password detection (needs a plan that includes it; on for the prod tenant at go-live)."
  type        = bool
  default     = false
}

variable "local_app_enabled" {
  description = "Create the web-local application (only the n2a tenant serves local development)."
  type        = bool
  default     = false
}

variable "local_origins" {
  description = "Origins of the web-local application (the Vite dev server)."
  type        = list(string)
  default     = ["http://localhost:5173"]
}

variable "automation_management_client_enabled" {
  description = "Create the automation-management M2M client (n2a only: throwaway test users)."
  type        = bool
  default     = false
}

variable "automation_users" {
  description = "Synthetic automation accounts by key (email + password users with generated passwords)."
  type = map(object({
    email = string
    name  = string
  }))
  default = {}
}

variable "google_client_id" {
  description = "Google OAuth client id; empty keeps the google-oauth2 connection disabled (not created)."
  type        = string
  default     = ""
}

variable "google_client_secret" {
  description = "Google OAuth client secret (AUTH0_GOOGLE_CLIENT_SECRET); write-only, never stored in state."
  type        = string
  default     = ""
  sensitive   = true
  ephemeral   = true
}

variable "google_client_secret_version" {
  description = "Bump to push a new Google client secret."
  type        = number
  default     = 1
}

variable "email_provider" {
  description = "Custom email provider (name, from address, optional domain/region), or null for Auth0's test sender."
  type = object({
    name                 = string
    default_from_address = string
    domain               = optional(string)
    region               = optional(string)
  })
  default = null
}

variable "email_provider_api_key" {
  description = "API key of the custom email provider (AUTH0_EMAIL_PROVIDER_API_KEY)."
  type        = string
  default     = ""
  sensitive   = true
}

variable "automation_password_version" {
  description = "Bump to generate and push new automation passwords (then copy them again, docs/runbooks/automation-accounts.md)."
  type        = number
  default     = 1
}
