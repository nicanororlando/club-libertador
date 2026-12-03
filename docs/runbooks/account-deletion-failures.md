# Alert: account-deletion-failures

**Meaning:** a member's self-service account deletion (spec 10) is stuck: the outbox gave up on `MemberDeletionRequested` (metric `club_api.outbox.handler_failures{event.type="MemberDeletionRequested"}`), or the nightly members retention job logged `Account deletion incomplete for more than 24 hours` (re-published) or `Account deletion overdue` (requested over 30 days ago, purged now). Ley 25.326 requires deletion requests to be answered in time; the member already gets 401 `account_deleted`, but their data still exists. Severity: ticket (same day).

**Dashboard:** `club-api (<env>)` → "Outbox handler failures by event"; logs `{service_name="club-api"} |~ "Account deletion|MemberDeletionRequested"` (member ids only).

## First checks and recovery

Follow the procedure in [`services/club-api/docs/runbooks/account-deletion.md`](../../services/club-api/docs/runbooks/account-deletion.md): find the `memberDeletions` record and its finished `steps`, the outbox message's `lastError`, then the failing dependency (Mercado Pago for `billing`, Cloudinary for `catalog`, the Auth0 Management API for `auth0`: `AUTH0_MGMT_DOMAIN`, `AUTH0_MGMT_CLIENT_ID`, `auth0-mgmt-client-secret`).

## Mitigation

- Fix the cause, then re-queue the message as the club-api runbook shows (finished steps are skipped). The members retention job also re-publishes deletions incomplete after 24 hours every night.
- Prod database access is break-glass: record it in `decisions.md`.
- Never delete the `memberDeletions` record by hand: it is the proof of deletion (kept 400 days).
- Backups still hold the deleted data until the last snapshot that contains it expires (`security.md` §3: FLEX 8 days, M10 at most 28 days); restoring a backup must re-apply completed deletions ([go-live](go-live.md) › Restore drill).
