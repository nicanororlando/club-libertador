# Plans the observability module with a mocked Grafana provider: every alert links an existing runbook, route
# regexes select exactly the intended routes, and log-based alerts query Loki.
mock_provider "grafana" {}

variables {
  env            = "prod"
  contact_emails = ["owner@example.com"]
}

run "every_alert_links_an_existing_runbook" {
  command = plan

  assert {
    condition     = length(grafana_rule_group.club_api.rule) == 15
    error_message = "Expected the 15 club-api alert rules."
  }

  assert {
    condition     = alltrue([for rule in grafana_rule_group.club_api.rule : fileexists("${path.module}/../../../docs/runbooks/${rule.name}.md")])
    error_message = "Every alert rule needs docs/runbooks/<rule>.md."
  }

  assert {
    condition     = alltrue([for rule in grafana_rule_group.club_api.rule : rule.annotations.runbook_url == "${var.runbook_base_url}/${rule.name}.md" && !rule.is_paused])
    error_message = "Rules link their runbook and run unpaused in prod."
  }
}

run "route_regexes_match_only_their_routes" {
  command = plan

  assert {
    condition = (
      can(regex("^(?:${var.redemption_verify_route_regex})$", "/api/v1/redemptions"))
      && !can(regex("^(?:${var.redemption_verify_route_regex})$", "/api/v1/admin/redemptions"))
      && !can(regex("^(?:${var.redemption_verify_route_regex})$", "/api/v1/admin/redemptions/export"))
    )
    error_message = "The verify regex must match POST /api/v1/redemptions only, not the admin report."
  }

  assert {
    condition = (
      can(regex("^(?:${var.credential_route_regex})$", "/api/v1/users/me/credential"))
      && !can(regex("^(?:${var.credential_route_regex})$", "/api/v1/users/me"))
    )
    error_message = "The credential regex must match /api/v1/users/me/credential only."
  }
}

run "log_based_alerts_query_loki" {
  command = plan

  assert {
    condition = alltrue([
      for rule in grafana_rule_group.club_api.rule : contains([for query in rule.data : query.datasource_uid], var.loki_datasource_uid)
      if contains(["retention-job-failures", "account-deletion-failures", "outbox-backlog"], rule.name)
    ])
    error_message = "Retention, account deletion and outbox alerts also read club-api's logs."
  }
}

run "n2a_rules_are_paused" {
  command = plan

  variables {
    env           = "n2a"
    alerts_paused = true
  }

  assert {
    condition     = alltrue([for rule in grafana_rule_group.club_api.rule : rule.is_paused])
    error_message = "n2a rules are created paused."
  }
}
