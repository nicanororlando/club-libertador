variable "env" {
  description = "Environment name (n2a or prod)."
  type        = string

  validation {
    condition     = contains(["n2a", "prod"], var.env)
    error_message = "env must be n2a or prod (lean mode, DEC-004)."
  }
}

variable "org_id" {
  description = "Atlas organization id (ATLAS_ORG_ID)."
  type        = string
}

variable "tags" {
  description = "Tags every resource gets (app, env, owner, cost-center)."
  type        = map(string)
}

variable "region" {
  description = "Atlas region (AWS São Paulo, DEC-006)."
  type        = string
  default     = "SA_EAST_1"
}

variable "instance_size" {
  description = "Cluster tier: M0 while building and on n2a (DEC-006), FLEX in prod from go-live (spec 23), M10+ the progressive-scaling step (delivery.md)."
  type        = string
  default     = "M0"

  validation {
    condition     = var.instance_size == "FLEX" || can(regex("^M(0|[1-9][0-9]+)$", var.instance_size))
    error_message = "instance_size must be M0, FLEX or a dedicated tier such as M10."
  }

  validation {
    condition     = !contains(["M2", "M5"], var.instance_size)
    error_message = "M2 and M5 were replaced by FLEX."
  }
}

variable "backup" {
  description = "Backup policy of dedicated tiers (M10+): point-in-time window, daily and weekly snapshot retention. Bounded by security.md §3: deleted data leaves the backups within 28 days."
  type = object({
    restore_window_days    = optional(number, 2)
    daily_retention_days   = optional(number, 7)
    weekly_retention_weeks = optional(number, 4)
  })
  default = {}

  validation {
    condition = (
      var.backup.restore_window_days >= 1 && var.backup.restore_window_days <= var.backup.daily_retention_days
      && var.backup.daily_retention_days >= 1 && var.backup.daily_retention_days <= 28
      && var.backup.weekly_retention_weeks >= 0 && var.backup.weekly_retention_weeks <= 4
    )
    error_message = "Backups keep deleted personal data at most 28 days (security.md §3): daily ≤ 28 days, weekly ≤ 4 weeks, the point-in-time window within the daily retention."
  }
}

variable "termination_protection_enabled" {
  description = "Blocks deleting the cluster; on in prod."
  type        = bool
}

variable "database_name" {
  description = "Database club-api reads and writes (the user gets readWrite on it only)."
  type        = string
  default     = "club-libertador"
}

variable "password_rotation_period" {
  description = "Rotation period of the generated secrets (modules/secrets `rotation_version`, one per calendar quarter): the database user's password is regenerated when it changes."
  type        = number

  validation {
    condition     = var.password_rotation_period >= 0 && floor(var.password_rotation_period) == var.password_rotation_period
    error_message = "password_rotation_period must be a whole, non-negative number."
  }
}

variable "access_list_cidrs" {
  description = "Atlas IP access list (DEC-007: 0.0.0.0/0 until a static egress exists)."
  type        = list(string)
  default     = ["0.0.0.0/0"]

  validation {
    condition     = length(var.access_list_cidrs) > 0 && alltrue([for cidr in var.access_list_cidrs : can(cidrhost(cidr, 0))])
    error_message = "access_list_cidrs must be a non-empty list of CIDR blocks."
  }
}
