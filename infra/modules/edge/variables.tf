variable "env" {
  description = "Environment name (n2a or prod)."
  type        = string

  validation {
    condition     = contains(["n2a", "prod"], var.env)
    error_message = "env must be n2a or prod (lean mode, DEC-004)."
  }
}

variable "account_id" {
  description = "Cloudflare account id (CLOUDFLARE_ACCOUNT_ID)."
  type        = string

  validation {
    condition     = can(regex("^[0-9a-f]{32}$", var.account_id))
    error_message = "account_id must be the 32-character Cloudflare account id."
  }
}

variable "zone_name" {
  description = "Cloudflare zone (the bought domain)."
  type        = string
  default     = "clublibertador.com"
}

variable "host" {
  description = "Public host of the environment: n2a.clublibertador.com or clublibertador.com."
  type        = string

  validation {
    condition     = can(regex("^([a-z0-9-]+\\.)+[a-z]{2,}$", var.host))
    error_message = "host must be a lowercase DNS name without scheme or path (HTTPS only, served by the edge)."
  }
}

variable "pages_project_name" {
  description = "Cloudflare Pages project of the web app."
  type        = string
}

variable "origin_host" {
  description = "Container App FQDN behind /api/*; empty while the environment's backend is disabled (the Worker answers 404)."
  type        = string
  default     = ""
}

variable "origin_secret" {
  description = "Current origin shared secret the Worker sends as X-Origin-Secret."
  type        = string
  default     = ""
  sensitive   = true
}

variable "worker_compatibility_date" {
  description = "Workers runtime compatibility date of api-proxy."
  type        = string
  default     = "2026-11-01"
}

variable "auth0_custom_domain" {
  description = "Auth0 custom domain to point at Auth0 (auth.<host>), or empty without a custom domain."
  type        = string
  default     = ""
}

variable "auth0_cname_target" {
  description = "Auth0's CNAME target for the custom domain (known after Auth0 creates the domain)."
  type        = string
  default     = ""
}

variable "access" {
  description = "Cloudflare Access for non-production: allowed emails (one-time PIN), service token header, public bypass paths."
  type = object({
    enabled              = bool
    emails               = optional(list(string), [])
    session_duration     = optional(string, "24h")
    service_token_header = optional(string, "X-Edge-Access-Token")
    bypass_paths         = optional(list(string), [])
  })

  validation {
    condition     = alltrue([for path in var.access.bypass_paths : !startswith(path, "/")])
    error_message = "bypass_paths are relative to the host, without a leading slash."
  }
}
