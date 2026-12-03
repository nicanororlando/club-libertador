# Alert: slo-burn-rate-fast

**Meaning:** `club-api` 5xx responses are consuming the 99.9% availability error budget at more than 14.4× the sustainable rate over both the last hour and the last 5 minutes (about 2% of the monthly budget per hour). Users are seeing errors now. Severity: page.

**Dashboard:** `club-api (<env>)` → "5xx ratio" and "Requests per second" (by status); check the deploy markers.

## First checks

1. Did it start right after a deploy marker? If yes, [roll back](rollback.md) prod to the previous version first, investigate after.
2. `GET https://clublibertador.com/api/health` — 200 with the expected `version`? A 5xx or timeout points to the Container App (Azure Portal → `club-api-prod` → Revisions and replicas, Log stream).
3. Logs: errors grouped by route and correlation id (Grafana Explore, `service_name="club-api"`, level `Error`).
4. Dependencies: MongoDB Atlas (Atlas UI → cluster metrics, M0 throughput/connection limits), Auth0 status, Mercado Pago status, Cloudinary status. A failing optional dependency should degrade one feature, not return 5xx everywhere.
5. Readiness probe failing (`/api/health/ready` checks MongoDB) → replicas restart in a loop: look at Atlas first.

## Mitigation

- Bad release → [rollback](rollback.md).
- Atlas limits reached → see `delivery.md` › Progressive scaling (Flex/M10 is a reviewed PR to `atlas_instance_size`).
- Capacity → raise `api_max_replicas` in `infra/envs/prod/prod.auto.tfvars` with a PR.

Close with a short note in the incident's PR or issue: cause, fix, follow-up.
