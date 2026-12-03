import type { APIRequest, APIRequestContext, BrowserContext, PlaywrightTestOptions, TestInfo } from '@playwright/test';

const safeMethods = new Set(['GET', 'HEAD']);
const writeShortcuts = new Set(['post', 'put', 'patch', 'delete']);

type FetchArguments = Parameters<APIRequestContext['fetch']>;

/**
 * READONLY_AUTH_ALLOWLIST: the only non-GET URLs a read-only run may call, the identity provider's login and token
 * endpoints (exact origin and path, or a sub-path of it). Anything else is aborted.
 */
export type AuthAllowlist = readonly string[];

function writeBlocked(what: string): Error {
  return new Error(`write blocked in read-only environment: ${what}`);
}

function withoutQuery(url: string): string {
  return url.split('?')[0] ?? url;
}

export function isAllowlistedAuthWrite(url: string, allowlist: AuthAllowlist): boolean {
  let parsed: URL;
  try {
    parsed = new URL(url);
  } catch {
    return false;
  }
  const target = `${parsed.origin}${parsed.pathname}`;
  return allowlist.some((entry) => target === entry || target.startsWith(`${entry}/`));
}

function isAllowed(method: string, url: string, allowlist: AuthAllowlist): boolean {
  return safeMethods.has(method) || isAllowlistedAuthWrite(url, allowlist);
}

export function assertReadonlyTag(testInfo: TestInfo): void {
  if (!testInfo.tags.includes('@readonly')) {
    throw writeBlocked(`"${testInfo.title}" is not tagged @readonly`);
  }
}

export async function blockBrowserWrites(context: BrowserContext, allowlist: AuthAllowlist = []): Promise<void> {
  await context.route('**/*', (route) => {
    const request = route.request();
    return isAllowed(request.method(), request.url(), allowlist) ? route.fallback() : route.abort('blockedbyclient');
  });
  // Pages copy context.request when they are created, so page.request is guarded too.
  Object.defineProperty(context, 'request', { value: blockApiWrites(context.request, allowlist) });
}

/** Guards every request context created through `playwright.request` until the returned function restores it. */
export function blockNewRequestContextWrites(factory: APIRequest, allowlist: AuthAllowlist = []): () => void {
  const newContext = factory.newContext.bind(factory);
  factory.newContext = async (options) => blockApiWrites(await newContext(options), allowlist);
  return () => {
    Reflect.deleteProperty(factory, 'newContext');
  };
}

export function assertServiceWorkersBlocked(serviceWorkers: PlaywrightTestOptions['serviceWorkers']): void {
  // A service worker's requests bypass context.route.
  if (serviceWorkers !== 'block') {
    throw writeBlocked('service workers must be blocked');
  }
}

export function blockApiWrites(request: APIRequestContext, allowlist: AuthAllowlist = []): APIRequestContext {
  const guardedFetch = (urlOrRequest: FetchArguments[0], options?: FetchArguments[1]) => {
    const isUrl = typeof urlOrRequest === 'string';
    const method = (options?.method ?? (isUrl ? 'GET' : urlOrRequest.method())).toUpperCase();
    const url = isUrl ? urlOrRequest : urlOrRequest.url();
    if (!isAllowed(method, url, allowlist)) {
      return Promise.reject(writeBlocked(`${method} ${withoutQuery(url)}`));
    }
    return request.fetch(urlOrRequest, options);
  };

  return new Proxy(request, {
    get(target, property) {
      if (property === 'fetch') {
        return guardedFetch;
      }
      if (typeof property === 'string' && writeShortcuts.has(property)) {
        const method = property.toUpperCase();
        return (url: string, options?: FetchArguments[1]) => guardedFetch(url, { ...options, method });
      }
      const value: unknown = Reflect.get(target, property);
      return typeof value === 'function' ? value.bind(target) : value;
    },
  });
}
