import { businessDate, contentOf, errorOf } from '../fixtures/counter';
import { expect, test, type APIRequestContext, type APIResponse } from '../fixtures/test';

type RetentionJob = { job: string; counts: { action: string; count: number }[]; failed: boolean };
type AdminRedemption = {
  businessName: string;
  promotionTitle: string;
  memberId: string;
  memberDisplayName: string;
  redeemedAt: string;
};

const seedPath = 'v1/admin/seed';
const runPath = 'v1/admin/retention/run';
const dayMs = 24 * 60 * 60_000;
// The retention profile's back-dated records (club-api SeedProfiles.RetentionRecords per data set).
const retentionRecords = 3;
const retentionBusiness = 'Comercio de prueba de retención';
// Anonymized redemptions keep business, promotion and time; the member becomes this (RedemptionDocument.Anonymized).
const anonymized = 'deleted';
// The actions of the back-dated data sets (members' deletion retries depend on other runs, so they aren't asserted).
const backDatedActions: Record<string, string[]> = {
  billing: ['payments_deleted', 'subscriptions_deleted'],
  catalog: ['promotions_deleted', 'images_deleted'],
  notifications: ['idle_subscriptions_deleted'],
  redemption: ['anonymized'],
};

/** `POST /admin/retention/run`; one run at a time (409 retention_in_progress while the nightly one holds the lock). */
async function runRetention(admin: APIRequestContext): Promise<RetentionJob[]> {
  let response: APIResponse | undefined;
  await expect.poll(async () => (response = await admin.post(runPath)).status(), { timeout: 60_000 }).not.toBe(409);
  expect(response!.status(), `POST ${runPath}`).toBe(200);
  return (await contentOf<{ jobs: RetentionJob[] }>(response!)).jobs;
}

function countOf(jobs: RetentionJob[], job: string, action: string): number | undefined {
  return jobs.find((item) => item.job === job)?.counts.find((count) => count.action === action)?.count;
}

/** The business date `months` calendar months before today (Buenos Aires). */
function monthsAgo(months: number, extraDays = 0): string {
  const [year = 0, month = 1, day = 1] = businessDate().split('-').map(Number);
  return new Date(Date.UTC(year, month - 1 - months, day - extraDays)).toISOString().slice(0, 10);
}

// Spec 22 (data retention), task 2: the back-dated seed (`?profile=retention`) and the on-demand run of the nightly jobs
// (`POST /admin/retention/run`). Both routes exist only in Development and N2a and aren't in the contract, so this runs
// on local and n2a; never in prod (not @readonly, and there the routes answer 404). The seed creates its records once per
// database (seedRuns marker), so the first run here may process them or a previous run already did: either way, after a
// run nothing back-dated is left and the redemptions keep their aggregates without a member.
test.describe('data retention', () => {
  test(
    'the seed and run routes need an admin, and the seed knows only its profiles',
    { tag: ['@regression', '@backend'] },
    async ({ request, memberRequest, adminRequest }) => {
      await errorOf(await request.post(runPath), 401, 'unauthorized');
      await errorOf(await memberRequest.post(runPath), 403, 'admin_required');
      await errorOf(await memberRequest.post(`${seedPath}?profile=retention`), 403, 'admin_required');
      const unknown = await adminRequest.post(`${seedPath}?profile=auto-desconocido`);
      expect(unknown.status()).toBe(400);
      expect(await unknown.json()).toEqual({
        errors: [expect.objectContaining({ code: 'invalid_field', field: 'profile' })],
      });
    },
  );

  test(
    'anonymizes redemptions after 24 months and deletes the other back-dated records, leaving nothing for a second run',
    { tag: ['@regression', '@backend'] },
    async ({ adminRequest }) => {
      const seeded = await adminRequest.post(`${seedPath}?profile=retention`);
      expect(seeded.status()).toBe(200);
      const { contributors } = await contentOf<{ contributors: { name: string; created: number }[] }>(seeded);
      expect(contributors.map((contributor) => contributor.name).sort()).toEqual([
        'retention-billing',
        'retention-catalog',
        'retention-notifications',
        'retention-redemption',
      ]);

      const first = await runRetention(adminRequest);
      expect(first.map((job) => job.job)).toEqual([
        'billing',
        'catalog',
        'catalog-uploads',
        'members',
        'notifications',
        'redemption',
      ]);
      expect(first.filter((job) => job.failed)).toEqual([]);
      if (contributors.every(({ created }) => created > 0)) {
        // Fresh records (created once per database, 0 when an earlier run seeded them): this run processed each set.
        expect(countOf(first, 'redemption', 'anonymized')).toBeGreaterThanOrEqual(retentionRecords);
        expect(countOf(first, 'catalog', 'promotions_deleted')).toBeGreaterThanOrEqual(retentionRecords);
        expect(countOf(first, 'notifications', 'idle_subscriptions_deleted')).toBeGreaterThanOrEqual(retentionRecords);
        expect(countOf(first, 'billing', 'payments_deleted')).toBeGreaterThanOrEqual(retentionRecords);
      }

      // The admin report around the records' date (25 months ago): still counted, business, promotion and time kept,
      // no member identity left.
      const report = await adminRequest.get('v1/admin/redemptions', {
        params: { from: monthsAgo(25, 60), to: monthsAgo(24, 1), limit: 100 },
      });
      expect(report.status()).toBe(200);
      const old = (await contentOf<AdminRedemption[]>(report)).filter((row) => row.businessName === retentionBusiness);
      expect(old).toHaveLength(retentionRecords);
      for (const row of old) {
        expect(row).toMatchObject({
          promotionTitle: 'Promoción vencida',
          memberId: anonymized,
          memberDisplayName: anonymized,
        });
        expect(Date.now() - Date.parse(row.redeemedAt)).toBeGreaterThan(24 * 30 * dayMs);
      }

      // Idempotent: the back-dated records are gone or anonymized, so the next run finds none of them.
      const second = await runRetention(adminRequest);
      expect(second.filter((job) => job.failed)).toEqual([]);
      for (const [job, actions] of Object.entries(backDatedActions)) {
        for (const action of actions) {
          expect(countOf(second, job, action), `${job} ${action}`).toBe(0);
        }
      }
    },
  );
});
