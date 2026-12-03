import { createECDH, randomBytes } from 'node:crypto';
import { contentOf, errorOf } from '../fixtures/counter';
import type { SyntheticMember } from '../fixtures/dataFactory';
import { axeBuilder, expect, test, trackConsoleErrors, type Page } from '../fixtures/test';

type Preferences = {
  theme: 'SYSTEM' | 'LIGHT' | 'DARK';
  textSize: 'NORMAL' | 'LARGE';
  favoriteCategoryIds: string[];
  notifyNewPromotions: boolean;
};

type Category = { id: string; name: string };

type BrowserPushSubscription = { endpoint: string; keys: { p256dh: string; auth: string } };

const preferencesPath = 'v1/users/me/preferences';
const subscriptionsPath = '/api/v1/users/me/push-subscriptions';
const pushLabel = 'Avisarme de nuevas promociones';
// The first visit installs the service worker (the precache) before the page can check push.
const serviceWorkerReady = { timeout: 30_000 };

async function expectNoViolations(page: Page): Promise<void> {
  expect((await axeBuilder(page).analyze()).violations).toEqual([]);
}

async function openPreferences(page: Page): Promise<void> {
  await page.goto('/cuenta');
  await expect(page.getByRole('heading', { level: 2, name: 'Preferencias' })).toBeVisible();
  await expect(page.getByRole('group', { name: 'Tema' })).toBeVisible();
}

function option(page: Page, name: string) {
  return page.getByRole('radio', { name, exact: true });
}

/** The radios are controlled: the choice shows once the app applies it (a tick later), so click rather than check(). */
async function choose(page: Page, name: string): Promise<void> {
  await option(page, name).click();
  await expect(option(page, name)).toBeChecked();
}

function bodyBackground(page: Page): Promise<string> {
  return page.locator('body').evaluate((body) => getComputedStyle(body).backgroundColor);
}

function rootFontSize(page: Page): Promise<number> {
  return page.locator('html').evaluate((html) => Number.parseFloat(getComputedStyle(html).fontSize));
}

async function savedPreferences(member: SyntheticMember): Promise<Preferences> {
  return contentOf<Preferences>(await member.request.get(preferencesPath));
}

/** The browser's push subscription as a push service would issue it (a unique FCM endpoint, a P-256 key, a secret). */
function browserSubscription(): BrowserPushSubscription {
  const ecdh = createECDH('prime256v1');
  ecdh.generateKeys();
  return {
    endpoint: `https://fcm.googleapis.com/fcm/send/auto-${randomBytes(12).toString('hex')}`,
    keys: { p256dh: ecdh.getPublicKey().toString('base64url'), auth: randomBytes(16).toString('base64url') },
  };
}

/**
 * Stands in for the browser's push service: headless Chromium denies notifications, Chromium's new headless mode
 * has no Push API in Playwright's (incognito) contexts, and a persistent profile gets `jmt17.google.com` endpoints,
 * which the API's push-service allowlist refuses. The permission answer is `permission`; the app, its service worker
 * and the API stay real.
 */
async function fakeBrowserPush(page: Page, permission: NotificationPermission, subscription?: BrowserPushSubscription) {
  await page.addInitScript(
    ({ permission: answer, subscription: issued }) => {
      let current: NotificationPermission = answer === 'granted' ? 'default' : answer;
      Object.defineProperty(Notification, 'permission', { get: () => current });
      Notification.requestPermission = () => {
        current = answer;
        return Promise.resolve(current);
      };
      if (!issued) return;
      let active: PushSubscription | null = null;
      const fake = {
        endpoint: issued.endpoint,
        toJSON: () => issued,
        unsubscribe: () => {
          active = null;
          return Promise.resolve(true);
        },
      } as unknown as PushSubscription;
      PushManager.prototype.subscribe = () => {
        active = fake;
        return Promise.resolve(fake);
      };
      PushManager.prototype.getSubscription = () => Promise.resolve(active);
    },
    { permission, subscription },
  );
}

// Spec 20 (preferences and push), automation task: `/cuenta` › Preferencias against the real API. Every test writes on
// a throwaway member, so the automation member keeps the defaults its other pages are tested with. The web's mocked
// e2e (apps/web/e2e/preferences.spec.ts) covers the copy and the failure states.
test.describe('preferences', () => {
  test(
    'applies the theme and text size at once, paints them before the app on the next visit, and syncs them',
    { tag: ['@smoke', '@regression', '@backend'] },
    async ({ dataFactory, pageAs, signedInPage, env }) => {
      test.slow();
      const member = await dataFactory.member();
      const page = await pageAs(member);
      const consoleErrors = trackConsoleErrors(page, env);
      await openPreferences(page);
      const html = page.locator('html');
      await expect(option(page, 'Como el dispositivo (ahora claro)')).toBeChecked();
      await expect(option(page, 'Normal')).toBeChecked();
      await expect(html).not.toHaveAttribute('data-theme');
      const light = await bodyBackground(page);
      const normalSize = await rootFontSize(page);

      await choose(page, 'Oscuro');
      await choose(page, 'Grande');

      await expect(html).toHaveAttribute('data-theme', 'dark');
      await expect(html).toHaveAttribute('data-text-size', 'large');
      await expect(page.getByText('Preferencias guardadas.')).toBeVisible();
      await expect.poll(() => bodyBackground(page)).not.toBe(light);
      const dark = await bodyBackground(page);
      expect(await rootFontSize(page)).toBeGreaterThan(normalSize);
      await expect
        .poll(() => savedPreferences(member))
        .toEqual({ theme: 'DARK', textSize: 'LARGE', favoriteCategoryIds: [], notifyNewPromotions: false });
      await expectNoViolations(page);

      // No flash: with the runtime settings held, the app can't start, yet the page is already dark and large.
      let release = () => {};
      const held = new Promise<void>((resolve) => {
        release = resolve;
      });
      await page.route('**/config.json', async (route) => {
        await held;
        await route.fallback();
      });
      await page.reload({ waitUntil: 'domcontentloaded' });
      await expect(html).toHaveAttribute('data-theme', 'dark');
      await expect(html).toHaveAttribute('data-text-size', 'large');
      expect(await bodyBackground(page)).toBe(dark);
      release();
      await expect(option(page, 'Oscuro')).toBeChecked();
      await expect(option(page, 'Grande')).toBeChecked();
      await page.unroute('**/config.json');

      // Another device (no cached theme) takes them from the account once the app reads it.
      const otherDevice = await signedInPage(member.storageState);
      await otherDevice.goto('/');
      await expect(otherDevice.getByRole('heading', { level: 1, name: /Hola, / })).toBeVisible();
      await expect(otherDevice.locator('html')).toHaveAttribute('data-theme', 'dark');
      await expect(otherDevice.locator('html')).toHaveAttribute('data-text-size', 'large');

      await choose(page, 'Claro');
      await expect(html).toHaveAttribute('data-theme', 'light');
      await expect.poll(() => bodyBackground(page)).toBe(light);
      await expectNoViolations(page);
      await choose(page, 'Como el dispositivo (ahora claro)');
      await choose(page, 'Normal');
      await expect(html).not.toHaveAttribute('data-theme');
      await expect(html).not.toHaveAttribute('data-text-size');
      await expect
        .poll(() => savedPreferences(member))
        .toEqual({ theme: 'SYSTEM', textSize: 'NORMAL', favoriteCategoryIds: [], notifyNewPromotions: false });
      expect(consoleErrors).toEqual([]);
    },
  );

  test(
    'keeps up to ten favorite categories and shows them first in the feed, in the member order',
    { tag: ['@regression', '@backend'] },
    async ({ adminRequest, dataFactory, pageAs, env }) => {
      test.slow();
      // An eleventh category, so the limit has one to refuse.
      const extra = await dataFactory.category(adminRequest);
      const member = await dataFactory.member();
      await dataFactory.complimentary(adminRequest, member, 'CUSTOMER');
      const categories = await contentOf<Category[]>(await member.request.get('v1/categories'));
      // Not the throwaway categories other tests create and delete meanwhile.
      const stable = categories.filter((category) => !category.name.startsWith('auto-'));
      expect(stable.length, 'ten categories (seed data)').toBeGreaterThanOrEqual(10);
      // The reverse of the usual order, so the feed shows the member's order rather than its own.
      const favorites = stable.slice(0, 10).reverse();
      const page = await pageAs(member);
      const consoleErrors = trackConsoleErrors(page, env);
      await openPreferences(page);
      const field = page.getByRole('group', { name: 'Rubros favoritos' });

      for (const category of favorites) {
        const chip = field.getByRole('button', { name: category.name, exact: true });
        await chip.click();
        await expect(chip).toHaveAttribute('aria-pressed', 'true');
      }

      await expect(field.getByText('Ya elegiste 10 rubros. Quitá uno para elegir otro.')).toBeVisible();
      await expect(field.getByRole('button', { name: extra.name, exact: true })).toBeDisabled();
      await expectNoViolations(page);
      await expect
        .poll(async () => (await savedPreferences(member)).favoriteCategoryIds)
        .toEqual(favorites.map((category) => category.id));

      await page.goto('/');
      const chips = page.getByRole('group', { name: 'Rubros', exact: true }).getByRole('button');
      await expect
        .poll(async () => (await chips.allTextContents()).slice(0, favorites.length + 1))
        .toEqual(['Todas', ...favorites.map((category) => category.name)]);
      expect(consoleErrors).toEqual([]);
    },
  );
});

test.describe('new promotion notifications', () => {
  test(
    'registers this browser with the API when turned on and removes it when turned off',
    { tag: ['@regression', '@backend'] },
    async ({ dataFactory, pageAs, request, env }) => {
      test.slow();
      const publicKey = await request.get(`${env.api}/v1/push/public-key`);
      test.skip(publicKey.status() === 503, 'Push is not configured here yet (VAPID keys pending owner)');
      const member = await dataFactory.member();
      const subscription = browserSubscription();
      const page = await pageAs(member);
      await fakeBrowserPush(page, 'granted', subscription);
      const consoleErrors = trackConsoleErrors(page, env);
      await openPreferences(page);
      const toggle = page.getByRole('checkbox', { name: pushLabel });
      await expect(toggle).toBeEnabled(serviceWorkerReady);
      await expect(toggle).not.toBeChecked();
      await expectNoViolations(page);

      const registered = page.waitForResponse(
        (response) => new URL(response.url()).pathname === subscriptionsPath && response.request().method() === 'POST',
      );
      // Controlled: it turns on once the browser and the API agree, so click rather than check().
      await toggle.click();
      expect((await registered).status()).toBe(201);
      await expect(toggle).toBeChecked();
      await expect(page.getByText('Elegí al menos un rubro favorito para recibir avisos.')).toBeVisible();
      await expect.poll(async () => (await savedPreferences(member)).notifyNewPromotions).toBe(true);
      await expectNoViolations(page);

      const removed = page.waitForResponse(
        (response) =>
          new URL(response.url()).pathname === subscriptionsPath && response.request().method() === 'DELETE',
      );
      await toggle.click();
      expect((await removed).status()).toBe(204);
      await expect(toggle).not.toBeChecked();
      await expect.poll(async () => (await savedPreferences(member)).notifyNewPromotions).toBe(false);
      // The API no longer has it.
      await errorOf(
        await member.request.delete('v1/users/me/push-subscriptions', { data: { endpoint: subscription.endpoint } }),
        404,
        'push_subscription_not_found',
      );
      expect(consoleErrors).toEqual([]);
    },
  );

  test(
    'explains how to allow notifications when the browser blocks them',
    { tag: ['@regression', '@backend'] },
    async ({ memberPage, env }) => {
      // Reads only: the automation member's preferences stay as they are.
      await fakeBrowserPush(memberPage, 'denied');
      const consoleErrors = trackConsoleErrors(memberPage, env);
      await openPreferences(memberPage);

      await expect(
        memberPage.getByText(
          'Bloqueaste los avisos de Club Libertador en este navegador. Para recibirlos, permitilos en la configuración del navegador.',
        ),
      ).toBeVisible(serviceWorkerReady);
      await expect(memberPage.getByRole('checkbox', { name: pushLabel })).toBeDisabled();
      await expectNoViolations(memberPage);
      expect(consoleErrors).toEqual([]);
    },
  );
});
