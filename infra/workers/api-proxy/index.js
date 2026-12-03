// api-proxy: routes https://{host}/api/* to the club-api Container App (DEC-006).
// Bindings (set by infra/modules/edge): ORIGIN_HOST (plain text, the Container App FQDN, empty while the
// environment's backend is disabled) and ORIGIN_SECRET (secret text, sent as X-Origin-Secret).
const ORIGIN_SECRET_HEADER = 'X-Origin-Secret';

const notAvailable = () =>
  new Response(
    JSON.stringify({ errors: [{ code: 'not_found', description: 'The API is not available yet.' }] }),
    { status: 404, headers: { 'Content-Type': 'application/json', 'Cache-Control': 'no-store' } },
  );

export default {
  async fetch(request, env) {
    if (!env.ORIGIN_HOST || !env.ORIGIN_SECRET) return notAvailable();

    const incoming = new URL(request.url);
    const target = new URL(incoming.pathname + incoming.search, `https://${env.ORIGIN_HOST}`);

    // Never forward a client-sent copy of the origin secret; the edge adds its own. The Container Apps ingress
    // routes by Host, so the request goes out with the origin's host and the public one in X-Forwarded-Host.
    const headers = new Headers(request.headers);
    headers.delete('Host');
    headers.set(ORIGIN_SECRET_HEADER, env.ORIGIN_SECRET);
    headers.set('X-Forwarded-Host', incoming.host);
    headers.set('X-Forwarded-Proto', 'https');

    return fetch(
      new Request(target, { method: request.method, headers, body: request.body, redirect: 'manual' }),
    );
  },
};
