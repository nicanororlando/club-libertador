locals {
  username = "club-api"

  # Tiers (delivery.md › Progressive scaling): M0 shared (no backups), FLEX (Atlas-managed daily snapshots, last 8
  # kept), M10+ dedicated (continuous cloud backup, point-in-time restore, the schedule below). Tier changes are
  # in-place upgrades (M0 → FLEX → M10); the provider applies only the upgrade in that run.
  tier      = var.instance_size == "M0" ? "tenant" : var.instance_size == "FLEX" ? "flex" : "dedicated"
  dedicated = local.tier == "dedicated"
}

resource "mongodbatlas_project" "this" {
  name   = "clublibertador-${var.env}"
  org_id = var.org_id
  tags   = var.tags
}

resource "mongodbatlas_advanced_cluster" "this" {
  project_id                     = mongodbatlas_project.this.id
  name                           = "club-${var.env}"
  cluster_type                   = "REPLICASET"
  termination_protection_enabled = var.termination_protection_enabled
  backup_enabled                 = local.dedicated ? true : null
  pit_enabled                    = local.dedicated ? true : null
  tags                           = var.tags

  replication_specs = [{
    region_configs = [{
      provider_name         = { tenant = "TENANT", flex = "FLEX", dedicated = "AWS" }[local.tier]
      backing_provider_name = local.dedicated ? null : "AWS"
      region_name           = var.region
      priority              = 7
      electable_specs = local.tier == "flex" ? null : {
        instance_size = var.instance_size
        node_count    = local.dedicated ? 3 : null
      }
    }]
  }]
}

# Dedicated tiers only (FLEX snapshots are Atlas-managed and not configurable). Retention stays short so data deleted
# by the retention jobs or an account deletion leaves the backups within the bound in security.md §3.
resource "mongodbatlas_cloud_backup_schedule" "this" {
  count = local.dedicated ? 1 : 0

  project_id            = mongodbatlas_project.this.id
  cluster_name          = mongodbatlas_advanced_cluster.this.name
  restore_window_days   = var.backup.restore_window_days
  reference_hour_of_day = 6 # 03:00 in Buenos Aires, after the nightly retention jobs (02:30)

  policy_item_daily {
    frequency_interval = 1
    retention_unit     = "days"
    retention_value    = var.backup.daily_retention_days
  }

  policy_item_weekly {
    frequency_interval = 7
    retention_unit     = "weeks"
    retention_value    = var.backup.weekly_retention_weeks
  }
}

# 32 characters without symbols: safe inside the connection string, scoped to one database (DEC-007). It is the only
# factor in front of an internet-reachable database (Atlas M0 and FLEX can't alert on failed authentications), so it
# rotates with the other generated secrets: a new rotation period regenerates it at the first apply of the calendar
# quarter. The user below is updated in place (never replaced: plan-guard.sh blocks that), the new MONGODB_URI goes to
# Key Vault and the runtime starts a revision that reads it in the same apply.
resource "random_password" "db_user" {
  length  = 32
  special = false

  keepers = {
    period = var.password_rotation_period
  }
}

resource "mongodbatlas_database_user" "club_api" {
  project_id         = mongodbatlas_project.this.id
  username           = local.username
  password           = random_password.db_user.result
  auth_database_name = "admin"
  description        = "club-api (${var.env})"

  roles {
    role_name     = "readWrite"
    database_name = var.database_name
  }

  scopes {
    name = mongodbatlas_advanced_cluster.this.name
    type = "CLUSTER"
  }
}

# DEC-007 (accepted risk, expires 2027-06-01): Container Apps on the consumption plan have no static egress IP and
# M0/Flex have no private endpoints, so the list is open; TLS and the scoped, generated, quarterly rotated password
# mitigate it.
resource "mongodbatlas_project_ip_access_list" "this" {
  for_each = toset(var.access_list_cidrs)

  project_id = mongodbatlas_project.this.id
  cidr_block = each.value
  comment    = each.value == "0.0.0.0/0" ? "DEC-007 accepted risk, review by 2027-06-01" : "club-api egress"
}
