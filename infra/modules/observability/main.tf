locals {
  # OpenTelemetry resource attributes from club-api (TelemetryRegistration.cs): service.name=club-api → job,
  # deployment.environment → deployment_environment (promoted by Grafana Cloud's OTLP gateway). Logs reach Loki with
  # the labels service_name and deployment_environment.
  selector     = "job=\"club-api\", deployment_environment=\"${var.env}\""
  requests     = "http_server_request_duration_seconds_count{${local.selector}}"
  errors       = "http_server_request_duration_seconds_count{${local.selector}, http_response_status_code=~\"5..\"}"
  buckets      = "http_server_request_duration_seconds_bucket{${local.selector}}"
  error_budget = 1 - var.availability_slo
  logs         = "{service_name=\"club-api\", deployment_environment=\"${var.env}\"}"

  # The retention metrics tag the retention job as `retention.job` (renamed from `job`, which collided with the Prometheus
  # `job` label derived from service.name), so they carry the service's own labels like every other club-api metric.
  retention_selector = local.selector

  # POST /api/v1/redemptions (spec 18: verify the credential and record the redemption) and
  # POST /api/v1/users/me/credential (spec 17: issue a live credential).
  verify     = "${local.selector}, http_route=~\"${var.redemption_verify_route_regex}\", http_request_method=\"POST\""
  credential = "${local.selector}, http_route=~\"${var.credential_route_regex}\", http_request_method=\"POST\""

  burn = {
    for window in ["5m", "30m", "1h", "6h"] : window =>
    "(sum(rate(${local.errors}[${window}])) or vector(0)) / clamp_min(sum(rate(${local.requests}[${window}])), 1e-9) / ${local.error_budget}"
  }

  # 5xx ratio and 5xx count of one route over 10 minutes (route alerts need both: a ratio over a few requests is noise).
  route_errors = {
    for name, filter in { verify = local.verify, credential = local.credential } : name => {
      ratio                      = "(sum(increase(http_server_request_duration_seconds_count{${filter}, http_response_status_code=~\"5..\"}[10m])) or vector(0)) / clamp_min(sum(increase(http_server_request_duration_seconds_count{${filter}}[10m])), 1)"
      count                      = "sum(increase(http_server_request_duration_seconds_count{${filter}, http_response_status_code=~\"5..\"}[10m])) or vector(0)"
    }
  }

  # name => rule definition; every rule links its runbook in docs/runbooks/<name>.md. Queries run on Prometheus
  # (`prom`) or Loki (`logs`); the condition `C` is the math expression.
  rules = {
    "slo-burn-rate-fast" = {
      summary  = "club-api ${var.env}: error budget burning fast (14.4x over 1h and 5m)"
      queries  = tomap({ A = { ds = "prom", expr = local.burn["1h"] }, B = { ds = "prom", expr = local.burn["5m"] } })
      math     = "$A > 14.4 && $B > 14.4"
      pending  = "2m"
      severity = "page"
    }
    "slo-burn-rate-slow" = {
      summary  = "club-api ${var.env}: error budget burning (6x over 6h and 30m)"
      queries  = tomap({ A = { ds = "prom", expr = local.burn["6h"] }, B = { ds = "prom", expr = local.burn["30m"] } })
      math     = "$A > 6 && $B > 6"
      pending  = "15m"
      severity = "page"
    }
    "api-latency-p95" = {
      summary  = "club-api ${var.env}: p95 latency above ${var.latency_p95_seconds * 1000} ms"
      queries  = tomap({ A = { ds = "prom", expr = "histogram_quantile(0.95, sum by (le) (rate(${local.buckets}[10m])))" } })
      math     = "$A > ${var.latency_p95_seconds}"
      pending  = "10m"
      severity = "ticket"
    }
    "redemption-verify-latency" = {
      summary  = "club-api ${var.env}: redemption verify p95 above ${var.redemption_verify_p95_seconds * 1000} ms"
      queries  = tomap({ A = { ds = "prom", expr = "histogram_quantile(0.95, sum by (le) (rate(http_server_request_duration_seconds_bucket{${local.verify}}[10m])))" } })
      math     = "$A > ${var.redemption_verify_p95_seconds}"
      pending  = "10m"
      severity = "ticket"
    }
    "redemption-errors" = {
      summary  = "club-api ${var.env}: redemptions failing with 5xx (above ${var.route_error_ratio * 100}% over 10 minutes)"
      queries  = tomap({ A = { ds = "prom", expr = local.route_errors.verify.ratio }, B = { ds = "prom", expr = local.route_errors.verify.count } })
      math     = "$A > ${var.route_error_ratio} && $B >= ${var.route_error_min_count}"
      pending  = "5m"
      severity = "page"
    }
    "redemption-invalid-credentials-spike" = {
      summary  = "club-api ${var.env}: spike of credential_invalid redemptions (possible forged or tampered QR codes)"
      queries  = tomap({ A = { ds = "prom", expr = "sum(increase(club_api_redemptions_total{${local.selector}, result=\"credential_invalid\"}[10m])) or vector(0)" } })
      math     = "$A >= ${var.invalid_credentials_threshold}"
      pending  = "0m"
      severity = "ticket"
    }
    "credential-issuance-errors" = {
      summary  = "club-api ${var.env}: live credentials failing with 5xx (above ${var.route_error_ratio * 100}% over 10 minutes)"
      queries  = tomap({ A = { ds = "prom", expr = local.route_errors.credential.ratio }, B = { ds = "prom", expr = local.route_errors.credential.count } })
      math     = "$A > ${var.route_error_ratio} && $B >= ${var.route_error_min_count}"
      pending  = "5m"
      severity = "page"
    }
    "push-send-failures" = {
      summary = "club-api ${var.env}: web push sends failing (above ${var.push_failure_ratio * 100}% over 1 hour)"
      queries = tomap({
        A = { ds = "prom", expr = "sum(increase(club_api_notifications_push_total{${local.selector}, outcome=\"failed\"}[1h])) or vector(0)" }
        B = { ds = "prom", expr = "sum(increase(club_api_notifications_push_total{${local.selector}, outcome=~\"delivered|failed\"}[1h])) or vector(0)" }
      })
      math     = "$A >= ${var.push_failure_min_count} && $A / $B > ${var.push_failure_ratio}"
      pending  = "0m"
      severity = "ticket"
    }
    "mercadopago-webhook-failures" = {
      summary  = "club-api ${var.env}: Mercado Pago webhooks failing"
      queries  = tomap({ A = { ds = "prom", expr = "sum(increase(http_server_request_duration_seconds_count{${local.selector}, http_route=~\"${var.webhook_route_regex}\", http_response_status_code!~\"2..\"}[15m])) or vector(0)" } })
      math     = "$A >= ${var.webhook_failure_threshold}"
      pending  = "0m"
      severity = "page"
    }
    "billing-webhook-signature-failures" = {
      summary  = "club-api ${var.env}: Mercado Pago webhooks with an invalid x-signature (wrong secret or forged requests)"
      queries  = tomap({ A = { ds = "prom", expr = "sum(increase(club_api_billing_webhooks_total{${local.selector}, result=\"invalid_signature\"}[15m])) or vector(0)" } })
      math     = "$A >= ${var.webhook_signature_failure_threshold}"
      pending  = "0m"
      severity = "ticket"
    }
    "mercadopago-api-errors" = {
      summary  = "club-api ${var.env}: Mercado Pago API calls failing or timing out"
      queries  = tomap({ A = { ds = "prom", expr = "sum(increase(club_api_billing_mp_errors_total{${local.selector}}[15m])) or vector(0)" } })
      math     = "$A >= ${var.mercadopago_error_threshold}"
      pending  = "0m"
      severity = "ticket"
    }
    "auth-denials-spike" = {
      summary  = "club-api ${var.env}: spike of 401/403/429 responses"
      queries  = tomap({ A = { ds = "prom", expr = "sum(increase(http_server_request_duration_seconds_count{${local.selector}, http_response_status_code=~\"401|403|429\"}[10m])) or vector(0)" } })
      math     = "$A > ${var.auth_denials_threshold}"
      pending  = "5m"
      severity = "ticket"
    }
    "retention-job-failures" = {
      summary = "club-api ${var.env}: a nightly retention job failed (security.md §3 periods at risk)"
      queries = tomap({
        A = { ds = "prom", expr = "sum(increase(retention_job_failures_total{${local.retention_selector}}[26h])) or vector(0)" }
        B = { ds = "logs", expr = "sum(count_over_time(${local.logs} |~ \"Retention (job|run) failed\" [26h])) or vector(0)" }
      })
      math     = "$A > 0 || $B > 0"
      pending  = "0m"
      severity = "ticket"
    }
    "account-deletion-failures" = {
      summary = "club-api ${var.env}: an account deletion gave up or is incomplete after 24 hours (Ley 25.326)"
      queries = tomap({
        A = { ds = "prom", expr = "sum(increase(club_api_outbox_handler_failures_total{${local.selector}, event_type=\"MemberDeletionRequested\"}[26h])) or vector(0)" }
        B = { ds = "logs", expr = "sum(count_over_time(${local.logs} |~ \"Account deletion (incomplete for more than 24 hours|overdue)\" [26h])) or vector(0)" }
      })
      math     = "$A > 0 || $B > 0"
      pending  = "0m"
      severity = "ticket"
    }
    "outbox-backlog" = {
      summary = "club-api ${var.env}: outbox events piling up (dispatcher failing, handlers retrying or giving up)"
      queries = tomap({
        A = { ds = "prom", expr = "sum(increase(club_api_outbox_handler_failures_total{${local.selector}}[1h])) or vector(0)" }
        B = { ds = "logs", expr = "sum(count_over_time(${local.logs} |= \"Outbox dispatch pass failed\" [15m])) or vector(0)" }
        D = { ds = "logs", expr = "sum(count_over_time(${local.logs} |= \"Outbox handler failed, will retry\" [15m])) or vector(0)" }
      })
      math     = "$A > 0 || $B >= 3 || $D >= ${var.outbox_retry_threshold}"
      pending  = "5m"
      severity = "page"
    }
  }

  datasources = {
    prom = { uid = var.prometheus_datasource_uid, from = 21600 }
    logs = { uid = var.loki_datasource_uid, from = 93600 }
  }
}

resource "grafana_folder" "this" {
  title = "club-libertador ${var.env}"
}

resource "grafana_apps_notifications_receiver_v1beta1" "owner" {
  metadata {
    uid = "owner-email-${var.env}"
  }

  spec {
    title = "owner-email-${var.env}"

    email_v1 {
      uid                     = "owner-email-${var.env}"
      addresses               = var.contact_emails
      single_email            = true
      subject                 = "[club-libertador ${var.env}] {{ .CommonLabels.alertname }}"
      disable_resolve_message = false
    }
  }
}

resource "grafana_dashboard" "club_api" {
  folder      = grafana_folder.this.uid
  overwrite   = true
  config_json = jsonencode(local.dashboard)
}

resource "grafana_rule_group" "club_api" {
  name             = "club-api-${var.env}"
  folder_uid       = grafana_folder.this.uid
  interval_seconds = 60

  dynamic "rule" {
    for_each = local.rules

    content {
      name           = rule.key
      condition      = "C"
      for            = rule.value.pending
      no_data_state  = "OK"
      exec_err_state = "Error"
      is_paused      = var.alerts_paused

      labels = {
        env      = var.env
        service  = "club-api"
        severity = rule.value.severity
      }

      annotations = {
        summary     = rule.value.summary
        runbook_url = "${var.runbook_base_url}/${rule.key}.md"
      }

      dynamic "data" {
        for_each = rule.value.queries

        content {
          ref_id         = data.key
          datasource_uid = local.datasources[data.value.ds].uid

          relative_time_range {
            from = local.datasources[data.value.ds].from
            to   = 0
          }

          model = (
            data.value.ds == "logs"
            ? jsonencode({ refId = data.key, expr = data.value.expr, queryType = "instant" })
            : jsonencode({ refId = data.key, expr = data.value.expr, instant = true })
          )
        }
      }

      data {
        ref_id         = "C"
        datasource_uid = "__expr__"

        relative_time_range {
          from = 0
          to   = 0
        }

        model = jsonencode({
          refId      = "C"
          type       = "math"
          expression = rule.value.math
        })
      }

      notification_settings {
        contact_point = grafana_apps_notifications_receiver_v1beta1.owner.spec.title
        group_by      = ["alertname", "env"]
      }
    }
  }
}
