import { AxeBuilder } from '@axe-core/playwright';
import {
  test as base,
  expect,
  type APIRequestContext,
  type BrowserContext,
  type Page,
  type TestInfo,
} from '@playwright/test';
import { authAllowlistFor, resolveEnvironment, usesLocalIdentity, type Environment } from '../config/environments';
import { readonlyDataFactory } from '../data/factory';
import {
  credentialsFor,
  loadToken,
  loadWebConfig,
  newAuthorizedApiContext,
  storageStatePath,
  type AccessToken,
  type Role,
  type StorageState,
} from './auth';
import { ApiDataFactory, type ClubDataFactory, type SyntheticMember } from './dataFactory';
import { sendEdgeAccessToOwnOrigin, withEdgeAccess } from './edgeAccess';
import {
  assertReadonlyTag,
  assertServiceWorkersBlocked,
  blockApiWrites,
  blockBrowserWrites,
  blockNewRequestContextWrites,
  type AuthAllowlist,
} from './guards';
import { LocalSessionBroker } from './localSession';

const wcag22aa = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'];

/**
 * Scans the settled page: content that is still rising or popping in (the web's one-shot entry animations) is
 * half-transparent, and axe would measure its contrast mid-animation. Looping and scroll-driven animations keep going.
 */
class SettledAxeBuilder extends AxeBuilder {
  readonly #target: Page;

  constructor(target: Page) {
    super({ page: target });
    this.#target = target;
  }

  override async analyze() {
    await this.#target.waitForFunction(() =>
      document
        .getAnimations()
        .every(
          (animation) =>
            !(animation instanceof CSSAnimation) ||
            !/^welcome-(rise|pop)$/.test(animation.animationName) ||
            animation.playState === 'finished',
        ),
    );
    return super.analyze();
  }
}

/** An axe scan of `target` against WCAG 2.2 AA (the `makeAxeBuilder` fixture scans `page`). */
export function axeBuilder(target: Page): AxeBuilder {
  return new SettledAxeBuilder(target).withTags(wcag22aa);
}

type WorkerFixtures = {
  env: Environment;
};

type TestFixtures = {
  /** Turns the read-only guards on in a writable environment (guard tests); it can never turn them off. */
  forceReadonly: boolean;
  readonlyMode: boolean;
  /** READONLY_AUTH_ALLOWLIST of the run: the Auth0 login and token endpoints, only in read-only environments. */
  readonlyAuthAllowlist: AuthAllowlist;
  readonlyGuard: void;
  dataFactory: ClubDataFactory;
  makeAxeBuilder: () => AxeBuilder;
  /** Console errors and uncaught page errors of `page`, except the expected signed-out session probe (local). */
  consoleErrors: string[];
  /** The API (baseURL `{api}/`) as the automation member (AUTOMATION_USER), signed in by the setup project. */
  memberRequest: APIRequestContext;
  /** The API as the automation admin (AUTOMATION_ADMIN_USER, MFA); never in read-only environments. */
  adminRequest: APIRequestContext;
  /** A page signed in as the automation admin, with the same device settings as `page`. */
  adminPage: Page;
  /** A page signed in as the automation member (AUTOMATION_USER), with the same device settings as `page`. */
  memberPage: Page;
  /** Opens a page signed in as a throwaway member from `dataFactory`, with the same device settings as `page`. */
  pageAs: (member: SyntheticMember) => Promise<Page>;
  /** Opens a page in a new context with the storage state and the device settings of `page` (closed after the test). */
  signedInPage: (storageState: StorageState | string) => Promise<Page>;
};

type ContextSetup = {
  env: Environment;
  readonlyMode: boolean;
  allowlist: AuthAllowlist;
  testInfo: TestInfo;
};

// Routes registered later run first: the edge access headers (own origin only) and the local session broker go first,
// so the read-only guard still sees every request.
async function prepareContext(context: BrowserContext, setup: ContextSetup): Promise<void> {
  await sendEdgeAccessToOwnOrigin(context, setup.env);
  if (usesLocalIdentity(setup.env)) {
    await new LocalSessionBroker(setup.testInfo).attach(context, setup.env.web);
  }
  if (setup.readonlyMode) {
    await blockBrowserWrites(context, setup.allowlist);
  }
}

async function roleToken(env: Environment, role: Role, testInfo: TestInfo): Promise<AccessToken> {
  testInfo.skip(role === 'admin' && env.readonly, 'Read-only environments never use an admin account');
  testInfo.skip(!credentialsFor(env, role), `No ${role} automation account configured for ${env.name}`);
  return loadToken(env, role);
}

function isSignedOutSessionProbe(env: Environment, url: string, text: string): boolean {
  return usesLocalIdentity(env) && url.endsWith('/api/dev-auth/session') && text.includes('status of 401');
}

/** A failed request the page expects, which the browser still logs as a console error (for example a 404 "not yet"). */
export type ExpectedFailure = { path: string; status: number };

function isExpectedFailure(expected: readonly ExpectedFailure[], url: string, text: string): boolean {
  const { pathname } = new URL(url || 'about:blank');
  return expected.some(({ path, status }) => pathname === path && text.includes(`status of ${status}`));
}

/**
 * Console errors and uncaught errors of `page` from now on, except the expected signed-out session probe (local) and
 * the `expected` failed requests.
 */
export function trackConsoleErrors(page: Page, env: Environment, expected: readonly ExpectedFailure[] = []): string[] {
  const errors: string[] = [];
  page.on('console', (message) => {
    const { url } = message.location();
    const text = message.text();
    if (
      message.type() === 'error' &&
      !isSignedOutSessionProbe(env, url, text) &&
      !isExpectedFailure(expected, url, text)
    ) {
      errors.push(text);
    }
  });
  page.on('pageerror', (error) => errors.push(error.message));
  return errors;
}

export const test = base.extend<TestFixtures, WorkerFixtures>({
  env: [async ({}, use) => use(resolveEnvironment()), { scope: 'worker' }],
  forceReadonly: [false, { option: true }],
  readonlyMode: async ({ env, forceReadonly }, use) => use(env.readonly || forceReadonly),
  readonlyAuthAllowlist: async ({ env, playwright }, use) =>
    use(env.readonly ? authAllowlistFor((await loadWebConfig(playwright.request, env)).auth0Domain) : []),
  readonlyGuard: [
    async ({ readonlyMode, readonlyAuthAllowlist, playwright }, use, testInfo) => {
      if (!readonlyMode) {
        await use();
        return;
      }
      assertReadonlyTag(testInfo);
      const restoreRequestFactory = blockNewRequestContextWrites(playwright.request, readonlyAuthAllowlist);
      try {
        await use();
      } finally {
        restoreRequestFactory();
      }
    },
    { auto: true },
  ],
  serviceWorkers: async ({ serviceWorkers, readonlyMode }, use) => use(readonlyMode ? 'block' : serviceWorkers),
  context: async ({ context, env, readonlyMode, readonlyAuthAllowlist, serviceWorkers }, use, testInfo) => {
    if (readonlyMode) {
      assertServiceWorkersBlocked(serviceWorkers);
    }
    await prepareContext(context, { env, readonlyMode, allowlist: readonlyAuthAllowlist, testInfo });
    await use(context);
  },
  request: async ({ request, env, baseURL, readonlyMode, readonlyAuthAllowlist }, use) => {
    const client = withEdgeAccess(request, env, baseURL);
    await use(readonlyMode ? blockApiWrites(client, readonlyAuthAllowlist) : client);
  },
  dataFactory: async ({ env, readonlyMode, playwright }, use, testInfo) => {
    if (readonlyMode) {
      await use(readonlyDataFactory() as ClubDataFactory);
      return;
    }
    const factory = new ApiDataFactory({ env, playwright, testInfo });
    await use(factory);
    await factory.cleanup();
  },
  makeAxeBuilder: async ({ page }, use) => use(() => axeBuilder(page)),
  consoleErrors: async ({ page, env }, use) => use(trackConsoleErrors(page, env)),
  memberRequest: async ({ env, playwright, readonlyMode, readonlyAuthAllowlist }, use, testInfo) => {
    const request = await newAuthorizedApiContext(playwright.request, env, await roleToken(env, 'member', testInfo));
    try {
      await use(readonlyMode ? blockApiWrites(request, readonlyAuthAllowlist) : request);
    } finally {
      await request.dispose();
    }
  },
  adminRequest: async ({ env, playwright }, use, testInfo) => {
    const request = await newAuthorizedApiContext(playwright.request, env, await roleToken(env, 'admin', testInfo));
    try {
      await use(request);
    } finally {
      await request.dispose();
    }
  },
  signedInPage: async (
    {
      browser,
      env,
      readonlyMode,
      readonlyAuthAllowlist,
      baseURL,
      viewport,
      isMobile,
      hasTouch,
      userAgent,
      deviceScaleFactor,
      locale,
      timezoneId,
      serviceWorkers,
    },
    use,
    testInfo,
  ) => {
    const contexts: BrowserContext[] = [];
    try {
      await use(async (storageState) => {
        const context = await browser.newContext({
          baseURL,
          viewport,
          isMobile,
          hasTouch,
          userAgent,
          deviceScaleFactor,
          locale,
          timezoneId,
          serviceWorkers,
          storageState,
        });
        contexts.push(context);
        await prepareContext(context, { env, readonlyMode, allowlist: readonlyAuthAllowlist, testInfo });
        return context.newPage();
      });
    } finally {
      await Promise.all(contexts.map((context) => context.close()));
    }
  },
  adminPage: async ({ env, signedInPage }, use, testInfo) => {
    // The setup project stored the admin's session: locally the identity provider's cookie, elsewhere Auth0's.
    await roleToken(env, 'admin', testInfo);
    await use(await signedInPage(storageStatePath(env, 'admin')));
  },
  memberPage: async ({ env, signedInPage }, use, testInfo) => {
    await roleToken(env, 'member', testInfo);
    await use(await signedInPage(storageStatePath(env, 'member')));
  },
  pageAs: async ({ signedInPage }, use) => use((member) => signedInPage(member.storageState)),
});

export { expect };
export type { APIRequest, APIRequestContext, APIResponse, Page, TestInfo } from '@playwright/test';
export type { AxeBuilder };
