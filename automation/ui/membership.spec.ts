import type { Environment } from '../config/environments';
import type { SyntheticMember } from '../fixtures/dataFactory';
import { axeBuilder, expect, test, trackConsoleErrors, type APIRequestContext, type Page } from '../fixtures/test';

type Plan = { code: string; displayName: string; freeMonths: number };

// /membresia waits up to 30 s for the member to show a change (billing events through the outbox).
const memberUpdate = { timeout: 35_000 };

async function expectNoViolations(page: Page): Promise<void> {
  expect((await axeBuilder(page).analyze()).violations).toEqual([]);
}

async function customerPlan(request: APIRequestContext, env: Environment): Promise<Plan> {
  const response = await request.get(`${env.api}/v1/plans`);
  expect(response.status()).toBe(200);
  const plans = ((await response.json()) as { content: Plan[] }).content;
  const customer = plans.find((plan) => plan.code === 'CUSTOMER');
  expect(customer, 'the CUSTOMER plan').toBeDefined();
  return customer as Plan;
}

/** Opens `path` signed in as the member and waits for the session (the profile button in the banner). */
async function openSignedIn(page: Page, member: SyntheticMember, path: string): Promise<void> {
  await page.goto(path);
  await expect(page.getByRole('banner').getByRole('button', { name: new RegExp(member.displayName) })).toBeVisible();
}

/** The subscription's status badge: the trial while it lasts, otherwise "Activa". */
function activeBadge(page: Page, plan: Plan) {
  return plan.freeMonths > 0 ? page.getByText(/^Prueba gratis hasta el /) : page.getByText('Activa', { exact: true });
}

/** Local only (DEC-010): subscribes through the API and pays on the fake Mercado Pago checkout. */
async function subscribeThroughApi(env: Environment, member: SyntheticMember): Promise<void> {
  const started = await member.request.post('v1/users/me/subscription/checkout', { data: { plan: 'CUSTOMER' } });
  expect(started.status()).toBe(201);
  const { checkoutUrl } = ((await started.json()) as { content: { checkoutUrl: string } }).content;
  const preapproval = encodeURIComponent(checkoutUrl.split('/').pop() ?? '');
  const authorized = await member.request.post(`dev/mercado-pago/preapprovals/${preapproval}/authorize`, {
    headers: { Origin: env.web },
  });
  expect(authorized.status()).toBe(200);
  await expect.poll(async () => subscriptionStatus(member), memberUpdate).toBe('ACTIVE');
}

/** The member's subscription status as GET /users/me shows it. */
async function subscriptionStatus(member: SyntheticMember): Promise<string | undefined> {
  const me = await member.request.get('v1/users/me');
  return ((await me.json()) as { content: { subscription: { status: string } | null } }).content.subscription?.status;
}

// Spec 09 (Mercado Pago subscriptions), web task 3: `/planes` → checkout → `/membresia`, and `/membresia/baja`, on a
// throwaway member (dataFactory.member, signed in with pageAs). Locally the fake Mercado Pago checkout (DEC-010) takes
// the payment; elsewhere the paid checkout is the owner's manual sandbox checklist, so these run on local only. The
// API rules are covered by api/subscription.spec.ts.
test.describe('membership', () => {
  // Each test waits for billing events to reach the member, sometimes more than once.
  test.describe.configure({ timeout: 120_000 });

  test.beforeEach(({ env }) => {
    test.skip(env.name !== 'local', 'The paid checkout is the manual Mercado Pago sandbox checklist outside local');
  });

  test(
    'subscribes from /planes through the local checkout and sees the membership active',
    { tag: ['@smoke', '@regression', '@backend'] },
    async ({ dataFactory, pageAs, request, env }) => {
      const plan = await customerPlan(request, env);
      const member = await dataFactory.member();
      const page = await pageAs(member);
      const consoleErrors = trackConsoleErrors(page, env);
      await openSignedIn(page, member, '/planes');

      await page.getByRole('button', { name: `Elegir plan ${plan.displayName}`, exact: true }).click();

      await page.waitForURL(/\/dev\/checkout\/[^/]+$/);
      await expect(page.getByRole('heading', { level: 1, name: 'Checkout de prueba' })).toBeVisible();
      await expect(page.getByText(plan.displayName, { exact: true })).toBeVisible();
      await expect(
        page.getByText(`Tarjeta de prueba VISA •••• 4242, vence 11/30, a nombre de ${member.displayName}`),
      ).toBeVisible();
      await expectNoViolations(page);
      await page.getByRole('button', { name: 'Pagar', exact: true }).click();

      await page.waitForURL(/\/membresia\?checkout=/);
      await expect(page.getByRole('heading', { level: 1, name: 'Mi membresía' })).toBeVisible();
      await expect(page.getByText('¡Listo! Tu pago quedó confirmado.')).toBeVisible(memberUpdate);
      await expect(activeBadge(page, plan)).toBeVisible();
      await expect(page.getByRole('button', { name: 'Pausar', exact: true })).toBeVisible();
      await expect(page.getByRole('link', { name: 'Cambiar plan' })).toBeVisible();
      await expectNoViolations(page);
      expect(consoleErrors).toEqual([]);
    },
  );

  test(
    'pauses, resumes and cancels from /membresia and the footer cancellation link',
    { tag: ['@regression', '@backend'] },
    async ({ dataFactory, pageAs, request, env }) => {
      const plan = await customerPlan(request, env);
      const member = await dataFactory.member();
      await subscribeThroughApi(env, member);
      const page = await pageAs(member);
      const consoleErrors = trackConsoleErrors(page, env);
      const syncing = page.getByText('Actualizando tu membresía…');
      await openSignedIn(page, member, '/membresia');
      await expect(activeBadge(page, plan)).toBeVisible();

      await page.getByRole('button', { name: 'Pausar', exact: true }).click();
      const pause = page.getByRole('dialog', { name: 'Pausar tu suscripción' });
      await pause.getByLabel('Meses de pausa').selectOption('2');
      await expectNoViolations(page);
      await pause.getByRole('button', { name: 'Confirmar pausa' }).click();
      await expect(pause).toBeHidden();
      await expect(page.getByText(/^Pausamos tu suscripción hasta el .+\.$/)).toBeVisible();
      await expect(page.getByText(/^Pausada hasta el /)).toBeVisible();
      await expect(syncing).toBeHidden(memberUpdate);
      await expectNoViolations(page);

      await page.getByRole('button', { name: 'Reanudar', exact: true }).click();
      await expect(page.getByText('Reanudamos tu suscripción.')).toBeVisible();
      await expect(activeBadge(page, plan)).toBeVisible();
      await expect(syncing).toBeHidden(memberUpdate);

      // "Botón de baja": linked from the footer of every page (consumer rule, security.md §3).
      await page.getByRole('contentinfo').getByRole('link', { name: 'Botón de baja' }).click();
      await expect(page).toHaveURL(/\/membresia\/baja$/);
      await expect(page.getByRole('heading', { level: 1, name: 'Botón de baja' })).toBeVisible();
      await expect(page.getByText(`Tenés una suscripción ${plan.displayName} vigente.`)).toBeVisible();
      await expectNoViolations(page);
      await page.getByRole('button', { name: 'Dar de baja mi suscripción' }).click();
      const confirm = page.getByRole('dialog', { name: '¿Cancelar tu suscripción?' });
      await expect(confirm).toBeVisible();
      await expectNoViolations(page);
      await confirm.getByRole('button', { name: 'Sí, cancelar' }).click();

      await expect(confirm).toBeHidden();
      await expect(
        page.getByText(/^Cancelamos tu suscripción\. No se van a hacer más cobros y tenés acceso hasta el .+\.$/),
      ).toBeVisible();
      await expect(page.getByRole('link', { name: 'Ir a Mi membresía' })).toBeVisible();
      await expectNoViolations(page);

      // A fresh load once the member shows the cancellation (the link right away is the fixme below).
      await expect.poll(async () => subscriptionStatus(member), memberUpdate).toBe('CANCELLED');
      await page.goto('/membresia');
      await expect(page.getByText(/^Cancelada — acceso hasta el /)).toBeVisible();
      await expect(page.getByRole('button', { name: 'Cancelar suscripción' })).toBeHidden();
      await expect(page.getByRole('button', { name: 'Pausar', exact: true })).toBeHidden();
      await expectNoViolations(page);
      expect(consoleErrors).toEqual([]);
    },
  );

  // Product bug (reported 2026-12-02, no issue yet): /membresia keeps the cached member (staleTime 5 min), so right after
  // cancelling on /membresia/baja its "Ir a Mi membresía" link shows the subscription still active, with "Pausar" and
  // "Cancelar suscripción", until a reload.
  test.fixme(
    'shows the cancellation on /membresia right after cancelling on /membresia/baja',
    { tag: ['@regression', '@backend'] },
    async ({ dataFactory, pageAs, env }) => {
      const member = await dataFactory.member();
      await subscribeThroughApi(env, member);
      const page = await pageAs(member);
      await openSignedIn(page, member, '/membresia/baja');
      await page.getByRole('button', { name: 'Dar de baja mi suscripción' }).click();
      await page
        .getByRole('dialog', { name: '¿Cancelar tu suscripción?' })
        .getByRole('button', { name: 'Sí, cancelar' })
        .click();

      await page.getByRole('link', { name: 'Ir a Mi membresía' }).click();

      await expect(page.getByText(/^Cancelada — acceso hasta el /)).toBeVisible(memberUpdate);
      await expect(page.getByRole('button', { name: 'Cancelar suscripción' })).toBeHidden();
    },
  );
});
