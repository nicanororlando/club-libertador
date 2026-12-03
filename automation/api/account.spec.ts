import { expect, test } from '../fixtures/test';

// Spec 10 (account and legal): export and self-service deletion, only on a throwaway member from dataFactory.member()
// (local: the local identity provider; n2a: the automation Management API client). Never in prod.
test.describe('account', () => {
  test(
    'exports the personal data, then deletes the account',
    { tag: ['@regression', '@backend'] },
    async ({ dataFactory }) => {
      const member = await dataFactory.member();

      const exported = await member.request.get('v1/users/me/export');
      expect(exported.status()).toBe(200);
      expect(exported.headers()['content-disposition']).toMatch(
        /^attachment;\s*filename="?club-libertador-datos\.json"?/,
      );
      const data = (await exported.json()) as unknown;
      expect(JSON.stringify(data)).toContain(member.email);

      const unconfirmed = await member.request.delete('v1/users/me', { data: {} });
      expect(unconfirmed.status()).toBe(400);
      expect(await unconfirmed.json()).toEqual({
        errors: [expect.objectContaining({ code: 'confirmation_required' })],
      });

      const deletion = await member.request.delete('v1/users/me', { data: { confirm: 'ELIMINAR' } });
      expect(deletion.status()).toBe(202);

      const afterwards = await member.request.get('v1/users/me');
      expect(afterwards.status()).toBe(401);
      expect(await afterwards.json()).toEqual({ errors: [expect.objectContaining({ code: 'account_deleted' })] });
    },
  );

  test('the export needs a token', { tag: ['@regression', '@readonly', '@backend'] }, async ({ request }) => {
    const response = await request.get('v1/users/me/export');

    expect(response.status()).toBe(401);
    expect(await response.json()).toEqual({ errors: [expect.objectContaining({ code: 'unauthorized' })] });
  });

  test('the deletion needs a token', { tag: ['@regression', '@backend'] }, async ({ request }) => {
    const response = await request.delete('v1/users/me', { data: { confirm: 'ELIMINAR' } });

    expect(response.status()).toBe(401);
    expect(await response.json()).toEqual({ errors: [expect.objectContaining({ code: 'unauthorized' })] });
  });
});
