# modules/runtime

club-api on Azure Container Apps (consumption): Log Analytics workspace, Container Apps environment and the `club-api-<env>` app (external ingress on 8080 behind the Worker, HTTPS only, startup/liveness on `/api/health/live`, readiness on `/api/health/ready`, HTTP scaling between `min_replicas` and `max_replicas`). Secrets are Key Vault references read with the user-assigned identity `id-club-api-<env>` created by `infra/bootstrap`. The image is set only at creation; the pipeline deploys versions by digest (`infra/scripts/deploy-api.sh`).

`env_vars` and `secret_env` reject the local substitutes of DEC-010 (`DevAuth:*`, `MercadoPago:Mode=Fake`, `Media:Mode=Local`, `Seed:OnStartup`, `ASPNETCORE_ENVIRONMENT=Development`, in `__` or `:` form): club-api would refuse to start with them, and the plan fails first (`tests/runtime.tftest.hcl`).
