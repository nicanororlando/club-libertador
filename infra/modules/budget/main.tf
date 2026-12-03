data "azurerm_resource_group" "this" {
  name = var.resource_group_name
}

resource "azurerm_consumption_budget_resource_group" "this" {
  name              = "budget-clublibertador-${var.env}"
  resource_group_id = data.azurerm_resource_group.this.id
  amount            = var.amount_usd
  time_grain        = "Monthly"

  time_period {
    # Azure only accepts a start in the current month or later, so it's the month of the first apply.
    start_date = formatdate("YYYY-MM-01'T'00:00:00Z", plantimestamp())
  }

  notification {
    enabled        = true
    threshold      = 80
    operator       = "GreaterThanOrEqualTo"
    threshold_type = "Actual"
    contact_emails = var.contact_emails
  }

  notification {
    enabled        = true
    threshold      = 100
    operator       = "GreaterThanOrEqualTo"
    threshold_type = "Forecasted"
    contact_emails = var.contact_emails
  }

  lifecycle {
    ignore_changes = [time_period]
  }
}
