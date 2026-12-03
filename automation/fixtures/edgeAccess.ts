import type { APIRequest, APIRequestContext, BrowserContext, Request } from '@playwright/test';
import { edgeAccessHeaders, isOwnOrigin } from '../config/environments';

// The edge access headers (n2a: the Cloudflare Access service token) go to the environment's own origin and nowhere
// else: never as a context-wide `extraHTTPHeaders`, which Playwright sends to every host a page or a client calls
// (Auth0, Cloudinary, the push services).

type OwnOrigin = { readonly web: string };
type EdgeHeaders = Record<string, string>;
type FetchArguments = Parameters<APIRequestContext['fetch']>;

const sendMethods = new Set(['fetch', 'get', 'head', 'post', 'put', 'patch', 'delete']);

function hasHeaders(headers: EdgeHeaders): boolean {
  return Object.keys(headers).length > 0;
}

/**
 * Overrides for a routed browser request: its headers plus the edge access ones when it goes to the own origin, and
 * nothing to override otherwise.
 */
export function edgeAccessOverrides(
  env: OwnOrigin,
  request: Request,
  edge: EdgeHeaders = edgeAccessHeaders(),
): { headers?: EdgeHeaders } {
  return hasHeaders(edge) && isOwnOrigin(env, request.url()) ? { headers: { ...request.headers(), ...edge } } : {};
}

/**
 * Adds the edge access headers to the browser requests of `context` that go to the environment's own origin. Attach
 * it before any other route: handlers registered later run first, so they still see every request, and one that
 * fetches by itself passes the overrides too (`route.fetch(edgeAccessOverrides(env, route.request()))`).
 */
export async function sendEdgeAccessToOwnOrigin(
  context: BrowserContext,
  env: OwnOrigin,
  edge: EdgeHeaders = edgeAccessHeaders(),
): Promise<void> {
  if (!hasHeaders(edge)) {
    return;
  }
  await context.route(
    (url) => isOwnOrigin(env, url.href),
    (route) => route.fallback(edgeAccessOverrides(env, route.request(), edge)),
  );
}

/**
 * An API client that adds the edge access headers per request, only when the request goes to the environment's own
 * origin (`baseURL` resolves relative URLs, as in the client).
 */
export function withEdgeAccess(
  request: APIRequestContext,
  env: OwnOrigin,
  baseURL?: string,
  edge: EdgeHeaders = edgeAccessHeaders(),
): APIRequestContext {
  if (!hasHeaders(edge)) {
    return request;
  }
  const send = (method: string) => (urlOrRequest: FetchArguments[0], options?: FetchArguments[1]) => {
    const url = typeof urlOrRequest === 'string' ? urlOrRequest : urlOrRequest.url();
    const headers = isOwnOrigin(env, url, baseURL) ? { ...edge, ...options?.headers } : options?.headers;
    const forward = Reflect.get(request, method) as (...args: FetchArguments) => ReturnType<APIRequestContext['fetch']>;
    return forward.call(request, urlOrRequest, headers ? { ...options, headers } : options);
  };

  return new Proxy(request, {
    get(target, property) {
      if (typeof property === 'string' && sendMethods.has(property)) {
        return send(property);
      }
      const value: unknown = Reflect.get(target, property);
      return typeof value === 'function' ? value.bind(target) : value;
    },
  });
}

type ApiContextOptions = NonNullable<Parameters<APIRequest['newContext']>[0]>;

/** A new API client for the environment: its own headers go everywhere it calls, the edge access ones only home. */
export async function newEnvironmentApiContext(
  factory: APIRequest,
  env: OwnOrigin,
  options: ApiContextOptions = {},
): Promise<APIRequestContext> {
  return withEdgeAccess(await factory.newContext(options), env, options.baseURL);
}
