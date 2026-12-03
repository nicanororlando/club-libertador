import { expect, test } from '../fixtures/test';

type AdminMemberSummary = { id: string; email: string; displayName: string; plan: string | null; entitled: boolean };
type AdminMemberDetail = AdminMemberSummary & { complimentary: { plan: string; until: string } | null };

// Spec 11 (admin members): the admin account (local: admin@club.local; n2a: AUTOMATION_ADMIN_* with OTP).
test.describe('admin members API', () => {
  test('answers 401 without a token', { tag: ['@regression', '@readonly', '@backend'] }, async ({ request }) => {
    const response = await request.get('v1/admin/members');

    expect(response.status()).toBe(401);
    expect(await response.json()).toEqual({ errors: [expect.objectContaining({ code: 'unauthorized' })] });
  });

  test(
    'answers 403 to a member who is not an admin',
    { tag: ['@regression', '@readonly', '@backend'] },
    async ({ memberRequest }) => {
      for (const path of ['v1/admin/members', 'v1/admin/stats/members']) {
        const response = await memberRequest.get(path);

        expect(response.status(), path).toBe(403);
        expect(await response.json()).toEqual({ errors: [expect.objectContaining({ code: 'admin_required' })] });
      }
    },
  );

  test('reports the member stats', { tag: ['@regression', '@backend'] }, async ({ adminRequest }) => {
    const response = await adminRequest.get('v1/admin/stats/members');

    expect(response.status()).toBe(200);
    expect(((await response.json()) as { content: unknown }).content).toEqual({
      totalMembers: expect.any(Number),
      entitledMembers: expect.any(Number),
      payingMembers: expect.any(Number),
      complimentaryMembers: expect.any(Number),
    });
  });

  test('answers 404 for an unknown member', { tag: ['@regression', '@backend'] }, async ({ adminRequest }) => {
    const response = await adminRequest.get('v1/admin/members/auto-missing-member');

    expect(response.status()).toBe(404);
    expect(await response.json()).toEqual({ errors: [expect.objectContaining({ code: 'member_not_found' })] });
  });

  test(
    'finds a member, grants and ends complimentary access',
    { tag: ['@regression', '@backend'] },
    async ({ adminRequest, dataFactory }) => {
      const member = await dataFactory.member();

      const search = await adminRequest.get('v1/admin/members', { params: { q: member.email, limit: 10 } });
      expect(search.status()).toBe(200);
      const found = (await search.json()) as { content: AdminMemberSummary[]; metadata: { pagination: object } };
      expect(found.content).toEqual([expect.objectContaining({ id: member.id, email: member.email, entitled: false })]);
      expect(found.metadata.pagination).toMatchObject({ offset: 0, limit: 10, total: 1 });

      const granted = await adminRequest.post(`v1/admin/members/${member.id}/complimentary`, {
        data: { months: 1, plan: 'CUSTOMER' },
      });
      expect(granted.status()).toBe(200);
      const detail = ((await granted.json()) as { content: AdminMemberDetail }).content;
      expect(detail).toMatchObject({ id: member.id, entitled: true, complimentary: { plan: 'CUSTOMER' } });
      const me = await member.request.get('v1/users/me');
      expect(((await me.json()) as { content: object }).content).toMatchObject({
        entitled: true,
        complimentary: { plan: 'CUSTOMER' },
      });

      const ended = await adminRequest.delete(`v1/admin/members/${member.id}/complimentary`);
      expect(ended.status()).toBe(204);
      const after = await adminRequest.get(`v1/admin/members/${member.id}`);
      expect(((await after.json()) as { content: AdminMemberDetail }).content).toMatchObject({
        entitled: false,
        complimentary: null,
      });
    },
  );

  test('rejects an invalid grant', { tag: ['@regression', '@backend'] }, async ({ adminRequest }) => {
    // Nothing is written: the admin's own record, with an out-of-range number of months.
    const me = await adminRequest.get('v1/users/me');
    const { id } = ((await me.json()) as { content: { id: string } }).content;

    const response = await adminRequest.post(`v1/admin/members/${id}/complimentary`, {
      data: { months: 25, plan: 'CUSTOMER' },
    });

    expect(response.status()).toBe(400);
    expect(await response.json()).toEqual({ errors: [expect.objectContaining({ field: expect.any(String) })] });
  });
});
