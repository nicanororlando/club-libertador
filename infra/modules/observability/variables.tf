variable "env" {
  description = "Environment name (n2a or prod)."
  type        = string

  validation {
    condition     = contains(["n2a", "prod"], var.env)
    error_message = "env must be n2a or prod (lean mode, DEC-004)."
  }
}

variable "contact_emails" {
  description = "Alert recipients (delivery.md: nicanororlando@gmail.com)."
  type        = list(string)

  validation {
    condition     = length(var.contact_emails) > 0
    error_message = "At least one alert recipient is required."
  }
}

variable "prometheus_datasource_uid" {
  description = "UID of the stack's Prometheus (Mimir) data source; grafanacloud-prom on Grafana Cloud."
  type        = string
  default     = "grafanacloud-prom"
}

variable "alerts_paused" {
  description = "Create the alert rules paused (n2a: low traffic makes burn rates noisy; unpause to test them)."
  type        = bool
  default     = false
}

variable "availability_slo" {
  description = "Availability SLO of /api (delivery.md: 99.9%)."
  type        = number
  default     = 0.999

  validation {
    condition     = var.availability_slo > 0.9 && var.availability_slo < 1
    error_message = "availability_slo must be between 0.9 and 1."
  }
}

variable "latency_p95_seconds" {
  description = "p95 latency objective of /api in seconds (500 ms)."
  type        = number
  default     = 0.5
}

variable "redemption_verify_p95_seconds" {
  description = "p95 objective of the redemption verify route in seconds (300 ms)."
  type        = number
  default     = 0.3
}

variable "redemption_verify_route_regex" {
  description = "http_route regex of the redemption verify endpoint (spec 18: POST /api/v1/redemptions; Prometheus regexes are anchored, so the admin report routes don't match)."
  type        = string
  default     = "/?api/v1/redemptions"
}

variable "credential_route_regex" {
  description = "http_route regex of the live credential endpoint (spec 17: POST /api/v1/users/me/credential)."
  type        = string
  default     = "/?api/v1/users/me/credential"
}

variable "route_error_ratio" {
  description = "5xx ratio of the redemption or credential route over 10 minutes that alerts (1%, the k6 error threshold)."
  type        = number
  default     = 0.01

  validation {
    condition     = var.route_error_ratio > 0 && var.route_error_ratio < 1
    error_message = "route_error_ratio must be between 0 and 1."
  }
}

variable "route_error_min_count" {
  description = "Minimum 5xx responses of the route within 10 minutes before the ratio alerts (avoids paging on one request)."
  type        = number
  default     = 3
}

variable "invalid_credentials_threshold" {
  description = "credential_invalid redemption attempts within 10 minutes that count as a spike (possible forged QR codes)."
  type        = number
  default     = 30
}

variable "push_failure_ratio" {
  description = "Share of failed web push sends (failed / (delivered + failed)) over 1 hour that alerts."
  type        = number
  default     = 0.2

  validation {
    condition     = var.push_failure_ratio > 0 && var.push_failure_ratio < 1
    error_message = "push_failure_ratio must be between 0 and 1."
  }
}

variable "push_failure_min_count" {
  description = "Minimum failed web push sends within 1 hour before the ratio alerts."
  type        = number
  default     = 20
}

variable "webhook_signature_failure_threshold" {
  description = "Mercado Pago webhooks with an invalid x-signature within 15 minutes that alert."
  type        = number
  default     = 3
}

variable "mercadopago_error_threshold" {
  description = "Mercado Pago API calls that failed or timed out within 15 minutes that alert."
  type        = number
  default     = 5
}

variable "outbox_retry_threshold" {
  description = "Outbox handler retries (warning logs) within 15 minutes that count as a backlog building up."
  type        = number
  default     = 50
}

variable "loki_datasource_uid" {
  description = "UID of the stack's Loki data source (logs-based alerts); grafanacloud-logs on Grafana Cloud."
  type        = string
  default     = "grafanacloud-logs"
}

variable "webhook_route_regex" {
  description = "http_route regex of the Mercado Pago webhook endpoint."
  type        = string
  default     = ".*/billing/webhooks/mercadopago"
}

variable "webhook_failure_threshold" {
  description = "Failed webhook deliveries within 15 minutes that alert."
  type        = number
  default     = 3
}

variable "auth_denials_threshold" {
  description = "401/403/429 responses within 10 minutes that count as a spike."
  type        = number
  default     = 200
}

variable "runbook_base_url" {
  description = "Base URL of docs/runbooks/ (each alert links <base>/<alert>.md)."
  type        = string
  default     = "https://github.com/nicanororlando/club-libertador/blob/main/docs/runbooks"

  validation {
    condition     = startswith(var.runbook_base_url, "https://")
    error_message = "runbook_base_url must be an HTTPS URL."
  }
}
