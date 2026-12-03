import { createServer, type Server } from 'node:http';
import type { AddressInfo } from 'node:net';
import { evidenceFor, isOwnOrigin } from '../config/environments';
import { sendEdgeAccessToOwnOrigin, withEdgeAccess } from './edgeAccess';
import { expect, test } from './test';

// Proves that the edge access headers (n2a: the Cloudflare Access service token) reach the environment's own origin
// and no other host, and that deployed environments record no credentials. Self-contained (project `guards`, local
// only): two throwaway servers on this machine stand for the environment and for a third party.
const edge = { 'x-edge-access-token': 'edge-secret' };

type Recorder = { origin: string; seen: (string | undefined)[]; close: () => Promise<void> };

async function recorder(): Promise<Recorder> {
  const seen: (string | undefined)[] = [];
  const server: Server = createServer((request, response) => {
    seen.push(request.headers['x-edge-access-token']?.toString());
    response.writeHead(200, { 'content-type': 'text/html', 'access-control-allow-origin': '*' });
    response.end('<!doctype html><title>stub</title>');
  });
  await new Promise<void>((resolve) => server.listen(0, '127.0.0.1', resolve));
  const { port } = server.address() as AddressInfo;
  return {
    origin: `http://127.0.0.1:${port}`,
    seen,
    close: () => new Promise<void>((resolve) => server.close(() => resolve())),
  };
}

test.describe('edge access headers', () => {
  let own: Recorder;
  let thirdParty: Recorder;

  test.beforeEach(async () => {
    [own, thirdParty] = await Promise.all([recorder(), recorder()]);
  });

  test.afterEach(async () => {
    await Promise.all([own.close(), thirdParty.close()]);
  });

  test('reach only the own origin from a browser', { tag: '@guard' }, async ({ browser }) => {
    const context = await browser.newContext();
    try {
      await sendEdgeAccessToOwnOrigin(context, { web: own.origin }, edge);
      const page = await context.newPage();
      await page.goto(`${own.origin}/`);
      await page.evaluate(async (url) => {
        await fetch('/api/health');
        await fetch(url, { mode: 'no-cors' });
      }, `${thirdParty.origin}/v1_1/upload`);

      expect(own.seen).toEqual(['edge-secret', 'edge-secret']);
      expect(thirdParty.seen).toEqual([undefined]);
    } finally {
      await context.close();
    }
  });

  test('reach only the own origin from an API client', { tag: '@guard' }, async ({ playwright }) => {
    const baseURL = `${own.origin}/api/`;
    const client = await playwright.request.newContext({ baseURL });
    const request = withEdgeAccess(client, { web: own.origin }, baseURL, edge);
    try {
      await request.get('v1/users/me');
      await request.post(`${own.origin}/api/v1/devices`, { data: {} });
      await request.fetch(`${thirdParty.origin}/oauth/token`, { method: 'POST' });
      await request.get(`${thirdParty.origin}/image.jpg`);

      expect(own.seen).toEqual(['edge-secret', 'edge-secret']);
      expect(thirdParty.seen).toEqual([undefined, undefined]);
    } finally {
      await request.dispose();
    }
  });

  test('are never a context-wide option', { tag: '@guard' }, async ({ extraHTTPHeaders }, testInfo) => {
    expect(extraHTTPHeaders).toBeUndefined();
    for (const project of testInfo.config.projects) {
      expect(project.use.extraHTTPHeaders, project.name).toBeUndefined();
    }
  });

  test('match the own origin by parsing, not by prefix', { tag: '@guard' }, () => {
    const env = { web: 'https://n2a.clublibertador.com' };

    expect(isOwnOrigin(env, 'https://n2a.clublibertador.com/api/health')).toBe(true);
    expect(isOwnOrigin(env, 'v1/users/me', 'https://n2a.clublibertador.com/api/')).toBe(true);
    expect(isOwnOrigin(env, 'https://n2a.clublibertador.com.evil.example/')).toBe(false);
    expect(isOwnOrigin(env, 'https://n2a.clublibertador.com@evil.example/')).toBe(false);
    expect(isOwnOrigin(env, '//evil.example/x', 'https://n2a.clublibertador.com/api/')).toBe(false);
    expect(isOwnOrigin(env, 'http://n2a.clublibertador.com/')).toBe(false);
    expect(isOwnOrigin(env, 'https://clublibertador.com/')).toBe(false);
    expect(isOwnOrigin(env, 'https://auth.n2a.clublibertador.com/oauth/token')).toBe(false);
    expect(isOwnOrigin(env, 'v1/users/me')).toBe(false);
  });
});

test.describe('evidence of a run', () => {
  test('records nothing while signing in, in any environment', { tag: '@guard' }, async ({}, testInfo) => {
    const setup = testInfo.config.projects.find((project) => project.name === 'setup');

    expect(setup?.use).toMatchObject({ trace: 'off', screenshot: 'off', video: 'off' });
  });

  test('keeps traces and the HTML report out of deployed environments', { tag: '@guard' }, () => {
    expect(evidenceFor('prod')).toEqual({ trace: 'off', screenshot: 'off', video: 'off', htmlReport: false });
    expect(evidenceFor('n2a')).toEqual({
      trace: 'off',
      screenshot: 'only-on-failure',
      video: 'off',
      htmlReport: false,
    });
    expect(evidenceFor('local').htmlReport).toBe(true);
  });
});
