import type { Environment } from '../config/environments';
import type { SyntheticMember } from '../fixtures/dataFactory';
import { expect, test, type APIRequestContext, type APIResponse } from '../fixtures/test';

type PlanCode = 'CUSTOMER' | 'BUSINESS' | 'PREMIUM';

type Plan = { code: PlanCode; priceArs: number; freeMonths: number };

type Subscription = {
  status: string;
  plan: PlanCode;
  trialEndsAt: string | null;
  pausedUntil: string | null;
  paidThrough: string | null;
  accessUntil: string | null;
};

type Me = {
  plan: PlanCode | null;
  entitled: boolean;
  trialAvailable: boolean;
  subscription: Subscription | null;
};

type Checkout = { checkoutId: string; checkoutUrl: string };

type Payment = { id: string; amountArs: number; status: string; plan: PlanCode; paidAt: string };

// The subscription reaches the member a few seconds after Mercado Pago confirms it (billing events through the outbox).
const memberUpdate = { timeout: 30_000 };

async function contentOf<T>(response: APIResponse): Promise<T> {
  return ((await response.json()) as { content: T }).content;
}

async function errorOf(response: APIResponse, status: number, code: string): Promise<void> {
  expect(response.status()).toBe(status);
  expect(await response.json()).toEqual({ errors: [expect.objectContaining({ code })] });
}

async function me(request: APIRequestContext): Promise<Me> {
  const response = await request.get('v1/users/me');
  expect(response.status()).toBe(200);
  return contentOf<Me>(response);
}

async function plan(request: APIRequestContext, code: PlanCode): Promise<Plan> {
  const plans = await contentOf<Plan[]>(await request.get('v1/plans'));
  const found = plans.find((candidate) => candidate.code === code);
  expect(found, `plan ${code}`).toBeDefined();
  return found as Plan;
}

async function checkout(member: SyntheticMember, code: PlanCode): Promise<Checkout> {
  const response = await member.request.post('v1/users/me/subscription/checkout', { data: { plan: code } });
  expect(response.status()).toBe(201);
  return contentOf<Checkout>(response);
}

/**
 * Local stack only (DEC-010): the member pays or cancels on the fake Mercado Pago checkout, which runs the same
 * processing as a verified webhook. The preapproval id is the last segment of the checkout URL.
 */
function localCheckout(env: Environment, member: SyntheticMember, { checkoutUrl }: Checkout) {
  const path = `dev/mercado-pago/preapprovals/${encodeURIComponent(checkoutUrl.split('/').pop() ?? '')}`;
  // The dev routes check Origin on writes, like the web would send it.
  const headers = { Origin: env.web };
  return {
    read: () => member.request.get(path),
    authorize: () => member.request.post(`${path}/authorize`, { headers }),
    reject: () => member.request.post(`${path}/reject`, { headers }),
  };
}

async function subscription(member: SyntheticMember): Promise<Subscription | null> {
  return (await me(member.request)).subscription;
}

// Spec 09 (Mercado Pago subscriptions). Locally the fake Mercado Pago (DEC-010) completes the checkout; on n2a the paid
// checkout is the owner's manual sandbox checklist (tasks.md 4.2), so only the start of the checkout runs there.
test.describe('subscription API', () => {
  test('answers 401 without a token', { tag: ['@regression', '@readonly', '@backend'] }, async ({ request }) => {
    await errorOf(await request.get('v1/users/me/payments'), 401, 'unauthorized');
  });

  test('the checkout needs a token', { tag: ['@regression', '@backend'] }, async ({ request }) => {
    const response = await request.post('v1/users/me/subscription/checkout', { data: { plan: 'CUSTOMER' } });

    await errorOf(response, 401, 'unauthorized');
  });

  test(
    'without a subscription refuses pause, resume and cancel, then starts a checkout',
    { tag: ['@regression', '@backend'] },
    async ({ dataFactory, env }) => {
      const member = await dataFactory.member();
      expect(await me(member.request)).toMatchObject({ plan: null, entitled: false, trialAvailable: true });

      const pause = await member.request.post('v1/users/me/subscription/pause', { data: { months: 2 } });
      await errorOf(pause, 409, 'subscription_not_active');
      await errorOf(await member.request.post('v1/users/me/subscription/resume'), 409, 'subscription_not_paused');
      await errorOf(await member.request.delete('v1/users/me/subscription'), 409, 'no_active_subscription');

      const invalid = await member.request.post('v1/users/me/subscription/checkout', { data: { plan: 'GOLD' } });
      expect(invalid.status()).toBe(400);
      expect(await invalid.json()).toEqual({
        errors: [expect.objectContaining({ field: expect.stringMatching(/plan/i) })],
      });

      const started = await checkout(member, 'CUSTOMER');
      expect(started.checkoutId).toEqual(expect.any(String));
      if (env.name === 'local') {
        expect(started.checkoutUrl.startsWith(`${env.web}/dev/checkout/`)).toBe(true);
      } else {
        expect(new URL(started.checkoutUrl).hostname).toMatch(/(^|\.)mercadopago\.com(\.[a-z]{2})?$/);
      }

      const payments = await member.request.get('v1/users/me/payments');
      expect(payments.status()).toBe(200);
      expect(await payments.json()).toMatchObject({
        content: [],
        metadata: { pagination: { offset: 0, limit: 20, total: 0 } },
      });
    },
  );

  test(
    'subscribes with the free trial, pauses, resumes and cancels',
    { tag: ['@smoke', '@regression', '@backend'] },
    async ({ dataFactory, env }) => {
      test.skip(env.name !== 'local', 'The paid checkout is the manual Mercado Pago sandbox checklist outside local');
      const member = await dataFactory.member();
      const customer = await plan(member.request, 'CUSTOMER');
      const started = await checkout(member, 'CUSTOMER');
      const fake = localCheckout(env, member, started);

      const pending = await fake.read();
      expect(pending.status()).toBe(200);
      expect(await contentOf(pending)).toMatchObject({
        checkoutId: started.checkoutId,
        plan: 'CUSTOMER',
        amountArs: customer.priceArs,
        trial: customer.freeMonths > 0,
      });
      expect((await fake.authorize()).status()).toBe(200);
      await errorOf(await fake.authorize(), 409, 'preapproval_not_pending');

      await expect
        .poll(async () => me(member.request), memberUpdate)
        .toMatchObject({ plan: 'CUSTOMER', entitled: true, trialAvailable: false, subscription: { status: 'ACTIVE' } });
      const active = await subscription(member);
      expect(active?.trialEndsAt === null).toBe(customer.freeMonths === 0);
      const synced = await member.request.post('v1/users/me/subscription/sync');
      expect(synced.status()).toBe(200);
      expect(await contentOf(synced)).toMatchObject({ status: 'ACTIVE', plan: 'CUSTOMER' });
      const again = await member.request.post('v1/users/me/subscription/checkout', { data: { plan: 'CUSTOMER' } });
      await errorOf(again, 409, 'subscription_active');

      const paused = await member.request.post('v1/users/me/subscription/pause', { data: { months: 2 } });
      expect(paused.status()).toBe(200);
      expect(await contentOf(paused)).toMatchObject({ status: 'PAUSED', pausedUntil: expect.any(String) });
      await expect.poll(async () => (await subscription(member))?.status, memberUpdate).toBe('PAUSED');

      const resumed = await member.request.post('v1/users/me/subscription/resume');
      expect(resumed.status()).toBe(200);
      expect(await contentOf(resumed)).toMatchObject({ status: 'ACTIVE', pausedUntil: null });
      await expect.poll(async () => (await subscription(member))?.status, memberUpdate).toBe('ACTIVE');

      const cancelled = await member.request.delete('v1/users/me/subscription');
      expect(cancelled.status()).toBe(200);
      expect(await contentOf(cancelled)).toMatchObject({ status: 'CANCELLED', accessUntil: expect.any(String) });
      // "Botón de baja": access stays until the trial or the paid period ends.
      await expect
        .poll(async () => me(member.request), memberUpdate)
        .toMatchObject({ entitled: true, subscription: { status: 'CANCELLED', accessUntil: expect.any(String) } });
    },
  );

  test(
    'a rejected checkout grants nothing; a plan change to BUSINESS is charged at once',
    { tag: ['@regression', '@backend'] },
    async ({ dataFactory, env }) => {
      test.skip(env.name !== 'local', 'The paid checkout is the manual Mercado Pago sandbox checklist outside local');
      const member = await dataFactory.member();
      const business = await plan(member.request, 'BUSINESS');

      const rejected = localCheckout(env, member, await checkout(member, 'CUSTOMER'));
      expect((await rejected.reject()).status()).toBe(200);
      expect(await contentOf(await rejected.read())).toMatchObject({ status: 'cancelled' });
      expect(await me(member.request)).toMatchObject({ plan: null, entitled: false, trialAvailable: true });

      expect((await localCheckout(env, member, await checkout(member, 'CUSTOMER')).authorize()).status()).toBe(200);
      await expect.poll(async () => (await me(member.request)).plan, memberUpdate).toBe('CUSTOMER');

      const change = localCheckout(env, member, await checkout(member, 'BUSINESS'));
      expect(await contentOf(await change.read())).toMatchObject({ plan: 'BUSINESS', trial: false });
      expect((await change.authorize()).status()).toBe(200);
      await expect
        .poll(async () => me(member.request), memberUpdate)
        .toMatchObject({ plan: 'BUSINESS', entitled: true, subscription: { status: 'ACTIVE', plan: 'BUSINESS' } });
      await expect
        .poll(async () => contentOf<Payment[]>(await member.request.get('v1/users/me/payments')), memberUpdate)
        .toEqual([
          {
            id: expect.any(String),
            amountArs: business.priceArs,
            status: 'APPROVED',
            plan: 'BUSINESS',
            paidAt: expect.any(String),
          },
        ]);
    },
  );
});

test.describe('Mercado Pago webhook', () => {
  const webhook = 'v1/billing/webhooks/mercadopago';
  const notification = { type: 'subscription_preapproval', action: 'updated', data: { id: 'auto-preapproval' } };

  test('refuses a notification without a signature', { tag: ['@regression', '@backend'] }, async ({ request }) => {
    const response = await request.post(webhook, { data: notification, headers: { 'x-request-id': 'auto-request' } });

    await errorOf(response, 401, 'invalid_signature');
  });

  test('refuses a forged signature', { tag: ['@regression', '@backend'] }, async ({ request }) => {
    const response = await request.post(webhook, {
      data: notification,
      headers: { 'x-request-id': 'auto-request', 'x-signature': `ts=1767225600,v1=${'0'.repeat(64)}` },
    });

    await errorOf(response, 401, 'invalid_signature');
  });

  test('rejects a malformed notification', { tag: ['@regression', '@backend'] }, async ({ request }) => {
    const response = await request.post(webhook, { data: { type: 'subscription_preapproval' } });

    expect(response.status()).toBe(400);
    expect(await response.json()).toEqual({ errors: [expect.objectContaining({ code: expect.any(String) })] });
  });
});
