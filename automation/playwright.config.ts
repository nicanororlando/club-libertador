import path from 'node:path';
import dotenv from 'dotenv';
import { defineConfig, devices, type Project } from '@playwright/test';
import { evidenceFor, noEvidence, resolveEnvironment } from './config/environments';

dotenv.config({ path: path.resolve(__dirname, '.env.local'), quiet: true });

const env = resolveEnvironment(process.env.TARGET_ENV);
const isCI = Boolean(process.env.CI);
// What a run may record (config/environments.ts): no trace and no HTML report outside the local stack.
const { htmlReport, ...evidence } = evidenceFor(env.name);

// Self-contained tests of the suite's own guards (read-only mode forced on, edge access, evidence): they only need to
// run once, locally.
const localOnlyProjects: Project[] =
  env.name === 'local'
    ? [{ name: 'guards', testMatch: 'fixtures/*.spec.ts', use: { ...devices['Desktop Chrome'] } }]
    : [];

export default defineConfig({
  testDir: '.',
  testIgnore: ['node_modules/**'],
  fullyParallel: true,
  forbidOnly: isCI,
  retries: isCI ? 2 : 0,
  workers: isCI ? 1 : undefined,
  reporter: htmlReport ? [['list'], ['html', { open: 'never' }]] : [['list']],
  // Read-only environments run only @readonly tests; a CLI --grep replaces this, so the auto fixture enforces it too.
  grep: env.readonly ? /@readonly/ : undefined,
  // The edge access headers are not set here: `extraHTTPHeaders` would send them to every host (fixtures/edgeAccess.ts).
  use: evidence,
  projects: [
    // Signs in the automation accounts once per run (.auth/, git-ignored); its tests carry the tags of the runs that need it.
    {
      name: 'setup',
      testMatch: 'setup/**/*.setup.ts',
      use: { ...devices['Desktop Chrome'], baseURL: env.web, ...noEvidence },
    },
    {
      name: 'ui-desktop',
      testMatch: 'ui/**/*.spec.ts',
      dependencies: ['setup'],
      use: { ...devices['Desktop Chrome'], baseURL: env.web },
    },
    {
      name: 'ui-mobile',
      testMatch: 'ui/**/*.spec.ts',
      dependencies: ['setup'],
      use: { ...devices['Pixel 7'], baseURL: env.web },
    },
    { name: 'api', testMatch: 'api/**/*.spec.ts', dependencies: ['setup'], use: { baseURL: `${env.api}/` } },
    { name: 'security', testMatch: 'security/**/*.spec.ts', use: { baseURL: env.web } },
    ...localOnlyProjects,
  ],
});
