# Alert: retention-job-failures

**Meaning:** a nightly retention job (02:30 Buenos Aires, `RetentionScheduler`, spec 22) failed in the last 26 hours: metric `retention_job_failures_total` or the error logs `Retention job failed; Job=…` / `Retention run failed`. Personal data may be kept past the periods in `security.md` §3 (redemptions anonymized after 24 months, payments deleted after 10 years, promotions after 12 months, idle push subscriptions after 180 days, overdue account purges). Severity: ticket. The alert stays firing for 26 hours after the failure; a successful run the next night doesn't clear it sooner.

**Dashboard:** `club-api (<env>)` → "Retention: records processed and job failures"; logs `{service_name="club-api"} |= "Retention job"` (job names, counts and durations, no personal data).

## First checks

1. Which job? The log line carries `Job=` (`redemption`, `billing`, `catalog`, `notifications`, `members`). Note: the metric's `job` attribute collides with Prometheus' `job` label, so use the logs to tell jobs apart.
2. The exception type in the log: MongoDB (Atlas status, connections), Cloudinary (catalog job deletes images), Auth0 (members job purges accounts through the deletion handler).
3. Did the run hold the `retention` job lock? With several replicas only one runs; a lost lock stops the pass and the next night resumes.

## Mitigation

- Jobs are idempotent and select by age, so the next night resumes where this one stopped; a transient failure needs no action beyond confirming the next run (`Retention job ran; Job=…`).
- Persistent failure: fix the cause (PR) and, on n2a, re-run with `POST /api/v1/admin/retention/run` (admin; Development and N2a only). In prod wait for the next night after the fix.
- A period missed by more than a few days is a data-protection issue: record it in `decisions.md` (incident) and check the account-deletion obligations ([account-deletion-failures](account-deletion-failures.md)).
