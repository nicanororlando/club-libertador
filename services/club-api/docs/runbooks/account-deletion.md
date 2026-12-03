# Runbook: account deletion

Self-service deletion (spec 10, `DELETE /api/v1/users/me`) is asynchronous: the request marks the member (`members.deletionRequestedAt`,
401 `account_deleted` from then on), inserts a `memberDeletions` record and publishes `MemberDeletionRequested` in one transaction.
`MemberDeletionRequestedHandler` (members module) then runs, in order, recording each finished step in `memberDeletions.steps`:

1. One step per `IPersonalDataSource`, by name: `billing` (cancels open Mercado Pago preapprovals, anonymizes subscriptions and payments),
   `catalog` (deletes the member's business), `members`, and `redemption` once its specs add it.
2. `auth0`: deletes the identity-provider user (Auth0 Management API; the local identity provider with `DevAuth`). A user that is already
   gone counts as done.
3. `member`: in one transaction, the `deletedSubjects` tombstone (31 days), the member document is deleted, `completedAt` is set, the
   identity subject is removed from the `memberDeletions` record (it is kept only while the deletion runs, for the retries) and
   `MemberDeleted` is published.

A failing step throws; the outbox retries the handler with exponential backoff (up to 5 minutes between attempts) and skips the steps
already recorded. After 10 attempts it gives up.

## Alert

- Signal: the error log `Outbox handler gave up; ... Type=MemberDeletionRequested` and the counter
  `club_api.outbox.handler_failures{event.type="MemberDeletionRequested"}`.
- Stuck deletions without a give-up: `memberDeletions` with `completedAt: null` and `requestedAt` older than one day (index
  `completedAt_requestedAt`).

## Diagnose

1. Find the record: `db.memberDeletions.find({ memberId: "<id>" })`; `steps` shows what finished.
2. Find the outbox message: `db.outbox.find({ type: "MemberDeletionRequested", "payload.memberId": "<id>" })`; `handlers[].lastError`
   has the exception type (never personal data).
3. Check the failing dependency: Mercado Pago (billing step), Cloudinary (catalog step), Auth0 Management API (`auth0` step, 503
   `identity_unavailable` in the logs).

## Recover

1. Fix the cause (credentials, provider outage, a bug).
2. Re-queue the message (finished steps are skipped):

   ```js
   db.outbox.updateOne(
     { _id: ObjectId("<id>") },
     { $set: { failedAt: null, nextAttemptAt: new Date(), "handlers.$[h].failedAt": null, "handlers.$[h].attempts": 0 } },
     { arrayFilters: [{ "h.name": "ClubLibertador.Api.Modules.Members.Features.Account.MemberDeletionRequestedHandler" }] })
   ```
3. Confirm `memberDeletions.completedAt` is set and the member no longer appears in `GET /api/v1/admin/members`.

Never delete the `memberDeletions` record by hand: it is the proof of deletion (kept 400 days after completion, with the member id and the
dates but without the identity subject).
