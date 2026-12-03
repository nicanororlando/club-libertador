import { usesLocalIdentity } from '../config/environments';
import { credentialsFor, loadWebConfig, signInWithUniversalLogin } from '../fixtures/auth';
import { expect, test, type AxeBuilder, type Page } from '../fixtures/test';

/**
 * Clicks and, locally, waits for the identity provider's answer without a timeout of its own: the session broker may
 * wait for the API's rate-limit window (it extends the test's timeout by that wait).
 */
async function clickAndAwaitLocalIdentity(page: Page, action: 'sign-in' | 'sign-out', click: () => Promise<void>) {
  const answered = page.waitForResponse((response) => response.url().endsWith(`/api/dev-auth/${action}`), {
    timeout: 0,
  });
  await click();
  await answered;
}

async function signInLocally(page: Page, email: string, password: string, axe: () => AxeBuilder): Promise<void> {
  await page.goto('/ingresar');
  await expect(page.getByRole('heading', { level: 1, name: 'Ingresá al club' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Continuar con Google' })).toBeDisabled();
  expect((await axe().analyze()).violations).toEqual([]);
  const form = page.getByRole('tabpanel');
  await form.getByLabel('Email').fill(email);
  await form.getByLabel('Contraseña').fill(password);
  await clickAndAwaitLocalIdentity(page, 'sign-in', () => form.getByRole('button', { name: 'Ingresar' }).click());
}

// Spec 07 (sign-in and members): locally the API's identity provider on /ingresar (DEC-010); elsewhere Auth0
// Universal Login with AUTOMATION_USER.
test.describe('sign-in', () => {
  test(
    'signs in, shows the member name and signs out',
    { tag: ['@smoke', '@readonly', '@backend'] },
    async ({ page, env, playwright, memberRequest, makeAxeBuilder }) => {
      const credentials = credentialsFor(env, 'member');
      test.skip(!credentials, `No member automation account configured for ${env.name}`);
      const { email, password } = credentials ?? { email: '', password: '' };
      const me = await memberRequest.get('v1/users/me');
      const { displayName } = ((await me.json()) as { content: { displayName: string } }).content;

      if (usesLocalIdentity(env)) {
        await signInLocally(page, email, password, makeAxeBuilder);
      } else {
        const { auth0Domain } = await loadWebConfig(playwright.request, env);
        await signInWithUniversalLogin(page, env, credentials ?? { email, password }, auth0Domain ?? '');
      }

      const banner = page.getByRole('banner');
      const profile = banner.getByRole('button', { name: new RegExp(displayName) });
      await expect(profile).toBeVisible();
      await profile.click();
      const signOut = () => page.getByRole('button', { name: 'Salir' }).click();
      await (usesLocalIdentity(env) ? clickAndAwaitLocalIdentity(page, 'sign-out', signOut) : signOut());

      await expect(banner.getByRole('button', { name: 'Ingresar' })).toBeVisible();
      await expect(profile).toBeHidden();
    },
  );
});
