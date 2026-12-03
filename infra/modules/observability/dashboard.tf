locals {
  datasource = { type = "prometheus", uid = var.prometheus_datasource_uid }

  panel_specs = [
    { title = "Requests per second", unit = "reqps", x = 0, y = 0, legend = "{{http_response_status_code}}", expr = "sum by (http_response_status_code) (rate(${local.requests}[$__rate_interval]))" },
    { title = "5xx ratio (SLO ${var.availability_slo * 100}%)", unit = "percentunit", x = 12, y = 0, legend = "5xx", expr = "sum(rate(${local.errors}[$__rate_interval])) / clamp_min(sum(rate(${local.requests}[$__rate_interval])), 1e-9)" },
    { title = "p95 latency by route", unit = "s", x = 0, y = 8, legend = "{{http_route}}", expr = "histogram_quantile(0.95, sum by (le, http_route) (rate(${local.buckets}[$__rate_interval])))" },
    { title = "401 / 403 / 429", unit = "short", x = 12, y = 8, legend = "{{http_response_status_code}}", expr = "sum by (http_response_status_code) (increase(http_server_request_duration_seconds_count{${local.selector}, http_response_status_code=~\"401|403|429\"}[$__rate_interval]))" },
    { title = "Denials by code (club_api.auth.denied)", unit = "short", x = 0, y = 16, legend = "{{code}}", expr = "sum by (code) (increase(club_api_auth_denied_total{${local.selector}}[$__rate_interval]))" },
    { title = "Outbox handler failures by event", unit = "short", x = 12, y = 16, legend = "{{event_type}}", expr = "sum by (event_type) (increase(club_api_outbox_handler_failures_total{${local.selector}}[$__rate_interval]))" },
    { title = "Members created", unit = "short", x = 0, y = 24, legend = "members", expr = "sum(increase(club_api_members_created_total{${local.selector}}[$__rate_interval]))" },
    { title = "Running version", unit = "short", x = 12, y = 24, legend = "{{service_version}}", expr = "count by (service_version) (target_info{${local.selector}})" },
    { title = "Redemptions by result", unit = "short", x = 0, y = 32, legend = "{{method}} {{result}}", expr = "sum by (method, result) (increase(club_api_redemptions_total{${local.selector}}[$__rate_interval]))" },
    { title = "Redemption verify p95 (SLO ${var.redemption_verify_p95_seconds * 1000} ms)", unit = "s", x = 12, y = 32, legend = "p95", expr = "histogram_quantile(0.95, sum by (le) (rate(http_server_request_duration_seconds_bucket{${local.verify}}[$__rate_interval])))" },
    { title = "Live credentials issued", unit = "short", x = 0, y = 40, legend = "issued", expr = "sum(increase(club_api_credentials_issued_total{${local.selector}}[$__rate_interval]))" },
    { title = "Credential and redemption 5xx", unit = "short", x = 12, y = 40, legend = "{{http_route}}", expr = "sum by (http_route) (increase(http_server_request_duration_seconds_count{${local.selector}, http_route=~\"${var.redemption_verify_route_regex}|${var.credential_route_regex}\", http_response_status_code=~\"5..\"}[$__rate_interval]))" },
    { title = "Web push sends by outcome", unit = "short", x = 0, y = 48, legend = "{{outcome}}", expr = "sum by (outcome) (increase(club_api_notifications_push_total{${local.selector}}[$__rate_interval]))" },
    { title = "Mercado Pago webhooks by result", unit = "short", x = 12, y = 48, legend = "{{result}}", expr = "sum by (result) (increase(club_api_billing_webhooks_total{${local.selector}}[$__rate_interval]))" },
    { title = "Mercado Pago API errors and rejected charges", unit = "short", x = 0, y = 56, legend = "{{__name__}}", expr = "sum by (__name__) (increase({__name__=~\"club_api_billing_(mp_errors|payment_failed)_total\", ${local.selector}}[$__rate_interval]))" },
    { title = "Retention: records processed and job failures", unit = "short", x = 12, y = 56, legend = "{{__name__}} {{action}}", expr = "sum by (__name__, action) (increase({__name__=~\"retention_(processed|job_failures)_total\", ${local.retention_selector}}[$__rate_interval]))" },
  ]

  dashboard = {
    uid           = "club-api-${var.env}"
    title         = "club-api (${var.env})"
    tags          = ["club-libertador", var.env]
    timezone      = "America/Argentina/Buenos_Aires"
    schemaVersion = 39
    refresh       = "1m"
    time          = { from = "now-6h", to = "now" }

    annotations = {
      list = [{
        name       = "Deploys"
        datasource = { type = "grafana", uid = "-- Grafana --" }
        enable     = true
        iconColor  = "#46be7d"
        target     = { type = "tags", tags = ["deploy", var.env], limit = 100, matchAny = false }
      }]
    }

    panels = [
      for index, panel in local.panel_specs : {
        id         = index + 1
        type       = "timeseries"
        title      = panel.title
        datasource = local.datasource
        gridPos    = { h = 8, w = 12, x = panel.x, y = panel.y }
        fieldConfig = {
          defaults  = { unit = panel.unit }
          overrides = []
        }
        targets = [{
          refId        = "A"
          datasource   = local.datasource
          expr         = panel.expr
          legendFormat = panel.legend
        }]
      }
    ]
  }
}
