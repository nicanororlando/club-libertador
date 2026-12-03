variable "env" {
  description = "Environment name (n2a or prod)."
  type        = string

  validation {
    condition     = contains(["n2a", "prod"], var.env)
    error_message = "env must be n2a or prod (lean mode, DEC-004)."
  }
}

variable "resource_group_name" {
  description = "Resource group the budget watches (created by infra/bootstrap)."
  type        = string
}

variable "amount_usd" {
  description = "Monthly budget in USD (n2a 10, prod 30)."
  type        = number

  validation {
    condition     = var.amount_usd > 0
    error_message = "amount_usd must be positive."
  }
}

variable "contact_emails" {
  description = "Who gets the budget alerts."
  type        = list(string)

  validation {
    condition     = length(var.contact_emails) > 0
    error_message = "At least one contact email is required."
  }
}
