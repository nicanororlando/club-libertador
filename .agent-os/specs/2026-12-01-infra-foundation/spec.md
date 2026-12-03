# Spec: Infrastructure Foundation

> Created: 2026-12-01 · Status: Planning · Order: 04 · Model: per task (strong: 1, 2 · standard: 3 · light: 4) · Roadmap: Phase 0 › Infrastructure: infra (infra-terraform)

## Overview

Create the `infra` component with Terraform for Cloudflare, Azure Container Apps and MongoDB Atlas, apply the n2a environment, and write (plan only) prod, so the pipeline (spec 06) has somewhere to deploy.

## User Stories

### A real n2a

As the developer, I want `https://n2a.clublibertador.com` to serve the web app and route `/api` to the API behind an access gate, so that every merge can be tested on a production-like stack.

## Scope

1. **Bootstrap** - one-time root `infra/bootstrap`: resource groups, GitHub OIDC identities, HCP Terraform workspaces, documented in `delivery.md`.
2. **Modules** - edge (zone records, Pages project and domain, `/api` Worker, Access, headers), runtime (Container Apps environment and app), data (Atlas project, cluster, user), secrets, observability hook, budget.
3. **Environments** - `envs/n2a` applied in full; `envs/prod` with `backend_enabled = false` (lean start): only the edge (DNS, Pages, headers) is applied, by `promote.yml` (spec 06); runtime, data and identity resources are planned but created only at go-live (spec 23).
4. **CI** - `infra-ci.yml` from the profile's `ci.yml` (plan per environment on PRs) and a manual `infra-apply.yml` (`workflow_dispatch`, environment `n2a`) for applying n2a from a spec branch before merge.

## Out of Scope

- Auth0 tenant resources (spec 07), Grafana dashboards and alerts (spec 06), deploying the app (spec 06), applying prod (spec 23).

## Expected Deliverable

1. After running `infra-apply.yml`, `https://n2a.clublibertador.com` asks for the Cloudflare Access email PIN; behind it, `/api/health` reaches the Container App (placeholder image) and returns 200 with HSTS, `noindex` and the origin secret enforced (a direct call to the Container App FQDN → 403).
2. `terraform -chdir=infra/envs/prod plan` with `backend_enabled = false` lists only edge resources; with `true` it lists the full stack.
3. The infra gate passes locally and in `infra-ci.yml`.
