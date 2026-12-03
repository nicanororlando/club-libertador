import {
  businessDate,
  contentOf,
  errorOf,
  expectRedeemed,
  issueCredential,
  publish,
  redeem,
  tokenOf,
  untilCounterReady,
} from '../fixtures/counter';
import { expect, test, type APIRequestContext } from '../fixtures/test';

type Counts = { today: number; last7Days: number; last30Days: number };

type BusinessAnalytics = {
  promotion: { id: string; title: string; viewCount: number; status: string } | null;
  redemptions: Counts & { currentPromotionTotal: number };
  daily: { date: string; count: number }[];
};

type AdminRedemption = {
  id: string;
  redeemedAt: string;
  businessId: string;
  businessName: string;
  promotionTitle: string;
  memberId: string;
  memberDisplayName: string;
  method: 'QR' | 'WORDS';
};

const analyticsPath = 'v1/businesses/me/analytics';
const reportPath = 'v1/admin/redemptions';
const exportPath = `${reportPath}/export`;
const statsPath = 'v1/admin/stats/redemptions';
const dayMs = 24 * 60 * 60_000;

async function analyticsOf(owner: APIRequestContext): Promise<BusinessAnalytics> {
  const response = await owner.get(analyticsPath);
  expect(response.status(), `GET ${analyticsPath}`).toBe(200);
  return contentOf<BusinessAnalytics>(response);
}

async function statsOf(admin: APIRequestContext): Promise<Counts> {
  const response = await admin.get(statsPath);
  expect(response.status(), `GET ${statsPath}`).toBe(200);
  return contentOf<Counts>(response);
}

// Spec 19 (redemption insights): a throwaway business owner redeems their own credentials (a BUSINESS plan is entitled)
// on a paired synthetic counter phone; the owner's analytics count exactly those, and the admin report filters by the
// business. Local and n2a; never in prod (it writes redemptions). Other tests redeem at the same time, so the platform
// stats only grow.
test.describe('redemption insights API', () => {
  test(
    'answers 401 without a token and 403 to a member without the role',
    { tag: ['@regression', '@readonly', '@backend'] },
    async ({ request, memberRequest }) => {
      for (const path of [analyticsPath, reportPath, exportPath, statsPath]) {
        await errorOf(await request.get(path), 401, 'unauthorized');
      }
      await errorOf(await memberRequest.get(analyticsPath), 403, 'business_plan_required');
      for (const path of [reportPath, exportPath, statsPath]) {
        await errorOf(await memberRequest.get(path), 403, 'admin_required');
      }
    },
  );

  test('validates the report filters', { tag: ['@regression', '@readonly', '@backend'] }, async ({ adminRequest }) => {
    const today = businessDate();
    const yesterday = businessDate(Date.now() - dayMs);
    const longAgo = businessDate(Date.now() - 400 * dayMs);
    for (const path of [reportPath, exportPath]) {
      expect((await adminRequest.get(path, { params: { from: today, to: yesterday } })).status(), path).toBe(400);
      expect((await adminRequest.get(path, { params: { from: longAgo, to: today } })).status(), path).toBe(400);
      expect((await adminRequest.get(path, { params: { from: '02/12/2026' } })).status(), path).toBe(400);
    }
    expect((await adminRequest.get(reportPath, { params: { limit: 101 } })).status()).toBe(400);
  });

  test(
    'counts a business redemptions for its owner and lists and exports them for the admin',
    { tag: ['@smoke', '@regression', '@backend'] },
    async ({ adminRequest, dataFactory }) => {
      test.slow();
      const owner = await dataFactory.businessOwner(adminRequest);
      // A title like "-20%" starts a spreadsheet formula: the CSV must escape it.
      const title = `-20% en la caja ${tokenOf(owner)}`;
      // Before publishing: no promotion, nothing redeemed.
      expect(await analyticsOf(owner.request)).toMatchObject({
        promotion: null,
        redemptions: { today: 0, last7Days: 0, last30Days: 0, currentPromotionTotal: 0 },
      });
      const promotionId = await publish(owner, title);
      const device = await dataFactory.counterDevice(owner);
      await untilCounterReady(device, title);
      const statsBefore = await statsOf(adminRequest);

      const before = await analyticsOf(owner.request);
      const today = businessDate();
      expect(before).toEqual({
        promotion: { id: promotionId, title, viewCount: expect.any(Number), status: 'ACTIVE' },
        redemptions: { today: 0, last7Days: 0, last30Days: 0, currentPromotionTotal: 0 },
        daily: expect.any(Array),
      });
      // The last 30 business days, zero-filled, ending today in Buenos Aires.
      expect(before.daily).toHaveLength(30);
      expect(before.daily.at(-1)).toEqual({ date: today, count: 0 });
      expect(before.daily.at(0)?.date).toBe(businessDate(Date.now() - 29 * dayMs));
      expect(before.daily.every((day) => day.count === 0)).toBe(true);

      const expected = { memberDisplayName: owner.displayName, promotionTitle: title };
      const byQr = await issueCredential(owner.request);
      await expectRedeemed(await redeem(device.request, { token: byQr.token }), { ...expected, method: 'QR' });
      const byWords = await issueCredential(owner.request);
      await expectRedeemed(await redeem(device.request, { words: byWords.words }), { ...expected, method: 'WORDS' });

      const after = await analyticsOf(owner.request);
      expect(after.redemptions).toEqual({ today: 2, last7Days: 2, last30Days: 2, currentPromotionTotal: 2 });
      expect(after.daily.at(-1)).toEqual({ date: today, count: 2 });
      // Counts only: owners never see who redeemed.
      expect(JSON.stringify(after)).not.toContain(owner.displayName);

      const stats = await statsOf(adminRequest);
      expect(stats.today).toBeGreaterThanOrEqual(statsBefore.today + 2);
      expect(stats.last7Days).toBeGreaterThanOrEqual(stats.today);
      expect(stats.last30Days).toBeGreaterThanOrEqual(stats.last7Days);

      const filters = { businessId: owner.business.id, from: today, to: today };
      const report = await adminRequest.get(reportPath, { params: filters });
      expect(report.status()).toBe(200);
      const body = (await report.json()) as { content: AdminRedemption[]; metadata: { pagination: { total: number } } };
      expect(body.metadata.pagination.total).toBe(2);
      const row = {
        id: expect.any(String),
        redeemedAt: expect.any(String),
        businessId: owner.business.id,
        businessName: owner.business.name,
        promotionTitle: title,
        memberId: owner.id,
        memberDisplayName: owner.displayName,
      };
      // Newest first.
      expect(body.content).toEqual([
        { ...row, method: 'WORDS' },
        { ...row, method: 'QR' },
      ]);
      const yesterday = businessDate(Date.now() - dayMs);
      const none = await adminRequest.get(reportPath, { params: { ...filters, from: yesterday, to: yesterday } });
      expect(((await none.json()) as { content: unknown[] }).content).toEqual([]);

      const csv = await adminRequest.get(exportPath, { params: filters });
      expect(csv.status()).toBe(200);
      expect(csv.headers()['content-type']).toMatch(/^text\/csv; charset=utf-8/i);
      expect(csv.headers()['content-disposition']).toMatch(
        new RegExp(`^attachment; filename="?canjes-${today}-${today}\\.csv"?`),
      );
      const bytes = await csv.body();
      // A BOM, so Spanish Excel reads it as UTF-8.
      expect([...bytes.subarray(0, 3)]).toEqual([0xef, 0xbb, 0xbf]);
      const lines = bytes.subarray(3).toString('utf8').trim().split(/\r?\n/);
      expect(lines[0]).toBe('Fecha;Comercio;Promoción;Socio;Método');
      expect(lines).toHaveLength(3);
      for (const line of lines.slice(1)) {
        expect(line).toContain(`;${owner.business.name};`);
        expect(line).toContain(`'${title}`);
        expect(line).toContain(owner.displayName);
      }
    },
  );
});
