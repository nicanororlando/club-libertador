// Shared by the k6 scripts: the target origin (never prod) and the edge access headers of n2a.

const prodDomain = 'clublibertador.com';

/** BASE_URL without a trailing slash; throws when it is missing or points at prod. */
export function targetBaseUrl(script) {
  const baseUrl = (__ENV.BASE_URL || '').replace(/\/+$/, '');
  if (!baseUrl) {
    throw new Error('BASE_URL is required, for example https://n2a.clublibertador.com or http://localhost:5173');
  }
  const host = baseUrl.replace(/^https?:\/\//, '').split(/[/:]/)[0];
  if (host.includes(prodDomain) && host !== `n2a.${prodDomain}`) {
    throw new Error(`${script} never targets prod: ${host}`);
  }
  return baseUrl;
}

/** True for the local stack (http://localhost:5173 or 127.0.0.1). */
export function isLocal(baseUrl) {
  return /^https?:\/\/(localhost|127\.0\.0\.1)(:\d+)?$/.test(baseUrl);
}

/** EDGE_ACCESS_HEADER/_TOKEN (and the optional _2 pair) to pass Cloudflare Access on n2a. */
export function edgeAccessHeaders() {
  const headers = {};
  for (const [header, token] of [
    [__ENV.EDGE_ACCESS_HEADER, __ENV.EDGE_ACCESS_TOKEN],
    [__ENV.EDGE_ACCESS_HEADER_2, __ENV.EDGE_ACCESS_TOKEN_2],
  ]) {
    if (header && token) {
      headers[header] = token;
    }
  }
  return headers;
}
