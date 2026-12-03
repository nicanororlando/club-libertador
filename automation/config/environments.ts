const domain = 'clublibertador.com';

export const environments = {
  local: { web: 'http://localhost:5173', api: 'http://localhost:5173/api', readonly: false },
  n2a: { web: `https://n2a.${domain}`, api: `https://n2a.${domain}/api`, readonly: false },
  prod: { web: `https://${domain}`, api: `https://${domain}/api`, readonly: true },
} as const;

export type EnvironmentName = keyof typeof environments;

export type Environment = (typeof environments)[EnvironmentName] & { name: EnvironmentName };

export function resolveEnvironment(targetEnv: string | undefined = process.env.TARGET_ENV): Environment {
  const name = targetEnv?.trim() || 'local';
  if (!isEnvironmentName(name)) {
    throw new Error(`Unknown TARGET_ENV "${name}"; expected one of: ${Object.keys(environments).join(', ')}`);
  }
  return { name, ...environments[name] };
}

function isEnvironmentName(name: string): name is EnvironmentName {
  return Object.hasOwn(environments, name);
}

/** The web's `/config.json` fields the suite reads (Auth0 tenant domain, identity provider and environment name). */
export type WebRuntimeConfig = {
  auth0Domain?: string;
  identityProvider?: 'auth0' | 'local';
  environment?: string;
};

/** The local stack signs in with the API's local identity provider (DEC-010); every other environment uses Auth0. */
export function usesLocalIdentity(env: Environment): boolean {
  return env.name === 'local';
}

/** READONLY_AUTH_ALLOWLIST: the Auth0 tenant's login and token endpoints, the only writes a read-only run may send. */
export function authAllowlistFor(auth0Domain: string | undefined): string[] {
  const tenant = auth0Domain?.trim();
  if (!tenant) {
    return [];
  }
  return ['/u/login', '/oauth/token', '/authorize'].map((path) => `https://${tenant}${path}`);
}

const edgeAccessPairs = [
  ['EDGE_ACCESS_HEADER', 'EDGE_ACCESS_TOKEN'],
  // Cloudflare Access service tokens may need a second header (CF-Access-Client-Id + CF-Access-Client-Secret).
  ['EDGE_ACCESS_HEADER_2', 'EDGE_ACCESS_TOKEN_2'],
] as const;

export function edgeAccessHeaders(variables: NodeJS.ProcessEnv = process.env): Record<string, string> {
  const headers: Record<string, string> = {};
  for (const [headerVariable, tokenVariable] of edgeAccessPairs) {
    const header = variables[headerVariable]?.trim();
    const token = variables[tokenVariable]?.trim();
    if (header && token) {
      headers[header] = token;
    }
  }
  return headers;
}

/**
 * Whether `url` (absolute, or relative to `baseURL`) is on the environment's own origin: the only place the edge
 * access headers may go. Compared after parsing, so a look-alike host or a protocol-relative URL never matches.
 */
export function isOwnOrigin(env: { readonly web: string }, url: string, baseURL?: string): boolean {
  try {
    const { origin } = new URL(url, baseURL);
    return origin !== 'null' && origin === new URL(env.web).origin;
  } catch {
    return false;
  }
}

export type Evidence = {
  trace: 'off' | 'on-first-retry';
  screenshot: 'off' | 'only-on-failure';
  video: 'off';
  htmlReport: boolean;
};

/**
 * What a run may record. CI artifacts of this repository are public and never masked, and a trace or the HTML report
 * holds typed values (`Fill "<password>"` steps), request headers (edge access and bearer tokens) and token
 * responses. So deployed environments record neither; n2a keeps failure screenshots (pixels of synthetic data, with
 * password fields masked by the browser) and prod, where the accounts are real, keeps nothing.
 */
export function evidenceFor(name: EnvironmentName): Evidence {
  if (name === 'local') {
    return { trace: 'on-first-retry', screenshot: 'off', video: 'off', htmlReport: true };
  }
  return { trace: 'off', screenshot: name === 'n2a' ? 'only-on-failure' : 'off', video: 'off', htmlReport: false };
}

/** The sign-in project types passwords and one-time codes: it records nothing, in any environment. */
export const noEvidence = { trace: 'off', screenshot: 'off', video: 'off' } as const;
