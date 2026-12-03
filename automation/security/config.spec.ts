import type { WebRuntimeConfig } from '../config/environments';
import { expect, test } from '../fixtures/test';

// The built bundle carries the local /config.json (DEC-010: `environment` and `identityProvider` "local", which route
// the local sign-in page and the fake checkout). Every deploy replaces it (infra/scripts/deploy-web.sh); this checks
// what the environment really serves.
test.describe('runtime settings', () => {
  test(
    'the served config.json never enables the local stand-ins',
    { tag: ['@smoke', '@security', '@readonly'] },
    async ({ request, env }) => {
      test.skip(env.name === 'local', 'The local stack runs on the local identity provider (DEC-010)');
      const response = await request.get('/config.json');
      const config = (await response.json()) as WebRuntimeConfig;

      expect(response.status()).toBe(200);
      expect(config.environment).toBe(env.name);
      expect(config.identityProvider ?? 'auth0').toBe('auth0');
    },
  );
});
