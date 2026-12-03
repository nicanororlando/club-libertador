variable "zone_id" {
  description = "Cloudflare zone id of clublibertador.com."
  type        = string
}

variable "noindex_hosts" {
  description = "Hosts that get X-Robots-Tag: noindex, nofollow (every non-production host)."
  type        = list(string)

  validation {
    condition     = length(var.noindex_hosts) > 0
    error_message = "List at least one non-production host."
  }
}

variable "hsts_max_age" {
  description = "HSTS max-age in seconds (one year)."
  type        = number
  default     = 31536000

  validation {
    condition     = var.hsts_max_age >= 15552000
    error_message = "hsts_max_age must be at least 180 days."
  }
}
