# Plans the data module with a mocked Atlas provider: the tier plan (M0 → FLEX → M10), the backup bounds of
# security.md §3 and the password rotation. The random provider is the real one (it needs no credentials): a mock
# wouldn't regenerate the password when its rotation period changes.
mock_provider "mongodbatlas" {
  mock_resource "mongodbatlas_advanced_cluster" {
    defaults = {
      connection_strings = {
        standard_srv = "mongodb+srv://club-prod.example.mongodb.net"
      }
    }
  }
}

variables {
  env                            = "prod"
  org_id                         = "0123456789abcdef01234567"
  tags                           = { app = "clublibertador", env = "prod" }
  termination_protection_enabled = true
  password_rotation_period       = 8107
}

# DEC-007: the password is the only factor in front of an internet-reachable database, so it rotates with the other
# generated secrets. The user and the cluster stay (plan-guard blocks replacing them); only the password changes.
run "the_database_password_is_created_for_its_rotation_period" {
  command = apply

  assert {
    condition     = random_password.db_user.keepers == tomap({ period = "8107" })
    error_message = "The database password is tied to the rotation period."
  }
}

run "the_database_password_stays_within_a_period" {
  command = apply

  assert {
    condition     = output.connection_string == run.the_database_password_is_created_for_its_rotation_period.connection_string
    error_message = "Another apply in the same period keeps the password."
  }
}

run "the_database_password_rotates_with_the_period" {
  command = apply

  variables {
    password_rotation_period = 8108
  }

  assert {
    condition     = output.connection_string != run.the_database_password_is_created_for_its_rotation_period.connection_string
    error_message = "A new period generates a new password (and so a new MONGODB_URI)."
  }

  assert {
    condition = (
      mongodbatlas_database_user.club_api.username == "club-api"
      && output.cluster_name == run.the_database_password_is_created_for_its_rotation_period.cluster_name
      && output.project_id == run.the_database_password_is_created_for_its_rotation_period.project_id
    )
    error_message = "Rotation keeps the same user, cluster and project."
  }
}

run "m0_has_no_backups" {
  command = plan

  variables {
    instance_size = "M0"
  }

  assert {
    condition     = mongodbatlas_advanced_cluster.this.replication_specs[0].region_configs[0].provider_name == "TENANT" && length(mongodbatlas_cloud_backup_schedule.this) == 0
    error_message = "M0 is a tenant cluster without a backup schedule."
  }

  assert {
    condition     = output.backup == "none"
    error_message = "M0 has no backups."
  }
}

run "flex_keeps_atlas_managed_daily_snapshots" {
  command = plan

  variables {
    instance_size = "FLEX"
  }

  assert {
    condition = (
      mongodbatlas_advanced_cluster.this.replication_specs[0].region_configs[0].provider_name == "FLEX"
      && mongodbatlas_advanced_cluster.this.replication_specs[0].region_configs[0].backing_provider_name == "AWS"
      && length(mongodbatlas_cloud_backup_schedule.this) == 0
    )
    error_message = "FLEX is a FLEX/AWS cluster without a custom backup schedule."
  }

  assert {
    condition     = output.backup == "daily-snapshots-8"
    error_message = "FLEX keeps Atlas-managed daily snapshots."
  }
}

run "m10_has_point_in_time_restore_with_bounded_retention" {
  command = plan

  variables {
    instance_size = "M10"
  }

  assert {
    condition = (
      mongodbatlas_advanced_cluster.this.replication_specs[0].region_configs[0].provider_name == "AWS"
      && mongodbatlas_advanced_cluster.this.replication_specs[0].region_configs[0].electable_specs.node_count == 3
      && mongodbatlas_advanced_cluster.this.backup_enabled
      && mongodbatlas_advanced_cluster.this.pit_enabled
    )
    error_message = "M10 is a three-node AWS replica set with cloud backup and point-in-time restore."
  }

  assert {
    condition = (
      mongodbatlas_cloud_backup_schedule.this[0].restore_window_days == 2
      && mongodbatlas_cloud_backup_schedule.this[0].policy_item_daily[0].retention_value == 7
      && mongodbatlas_cloud_backup_schedule.this[0].policy_item_weekly[0].retention_value == 4
    )
    error_message = "The default schedule keeps 2 days of point-in-time, 7 daily and 4 weekly snapshots."
  }
}

run "rejects_backups_longer_than_security_allows" {
  command = plan

  variables {
    instance_size = "M10"
    backup        = { weekly_retention_weeks = 8 }
  }

  expect_failures = [var.backup]
}

run "rejects_retired_shared_tiers" {
  command = plan

  variables {
    instance_size = "M2"
  }

  expect_failures = [var.instance_size]
}
