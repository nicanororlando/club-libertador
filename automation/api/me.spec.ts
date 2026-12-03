import { expect, test } from '../fixtures/test';

type Me = {
  id: string;
  email: string;
  emailVerified: boolean;
  displayName: string;
  isAdmin: boolean;
  plan: string | null;
  entitled: boolean;
  trialAvailable: boolean;
  subscription: object | null;
  complimentary: object | null;
};

test.describe('GET /api/v1/users/me', () => {
  test(
    'answers the signed-in member with the envelope',
    { tag: ['@smoke', '@readonly', '@backend'] },
    async ({ memberRequest }) => {
      const response = await memberRequest.get('v1/users/me');

      expect(response.status()).toBe(200);
      const body = (await response.json()) as { content: Me };
      expect(body).toEqual({
        content: {
          id: expect.any(String),
          email: expect.any(String),
          emailVerified: true,
          displayName: expect.any(String),
          isAdmin: false,
          plan: body.content.plan === null ? null : expect.stringMatching(/^(CUSTOMER|BUSINESS|PREMIUM)$/),
          entitled: expect.any(Boolean),
          trialAvailable: expect.any(Boolean),
          subscription:
            body.content.subscription === null ? null : expect.objectContaining({ status: expect.any(String) }),
          complimentary:
            body.content.complimentary === null ? null : expect.objectContaining({ plan: expect.any(String) }),
        },
        metadata: expect.objectContaining({ contentItemCount: 1 }),
        links: expect.any(Array),
      });
    },
  );

  test('answers 401 without a token', { tag: ['@smoke', '@readonly', '@backend'] }, async ({ request }) => {
    const response = await request.get('v1/users/me');

    expect(response.status()).toBe(401);
    expect(await response.json()).toEqual({
      errors: [expect.objectContaining({ code: 'unauthorized', description: expect.any(String) })],
    });
  });

  test('answers 401 with a forged token', { tag: ['@regression', '@readonly', '@backend'] }, async ({ request }) => {
    const response = await request.get('v1/users/me', { headers: { Authorization: 'Bearer auto.forged.token' } });

    expect(response.status()).toBe(401);
    expect(await response.json()).toEqual({ errors: [expect.objectContaining({ code: 'unauthorized' })] });
  });
});
