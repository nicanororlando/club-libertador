import { fileURLToPath, URL } from 'node:url'

import react from '@vitejs/plugin-react'
import { defineConfig } from 'vitest/config'

const fromRoot = (path: string) => fileURLToPath(new URL(path, import.meta.url))

export default defineConfig({
  plugins: [react()],
  define: { APP_RELEASE: JSON.stringify('test') },
  resolve: {
    alias: {
      '@': fromRoot('./src'),
      // The PWA plugin isn't loaded in unit tests; tests drive the update prompt through this stub.
      'virtual:pwa-register/react': fromRoot('./src/test/pwaRegisterStub.ts'),
    },
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
    include: ['src/**/*.test.{ts,tsx}'],
    // Most tests render the whole app and drive forms keystroke by keystroke; with every file
    // running in parallel, a long form takes several seconds of CPU. A hang still fails fast on
    // each wait (asyncUtilTimeout in setup.ts); this only bounds a whole test.
    testTimeout: 20_000,
    restoreMocks: true,
    coverage: {
      provider: 'v8',
      reporter: ['text-summary', 'lcov', 'html'],
      include: ['src/**/*.{ts,tsx}'],
      exclude: [
        'src/**/*.test.{ts,tsx}',
        'src/test/**',
        'src/mocks/**',
        'src/main.tsx',
        // Service worker wiring; its handlers (src/serviceWorker) are unit-tested, the wiring in e2e.
        'src/sw.ts',
        'src/**/*.d.ts',
      ],
      thresholds: { lines: 80, functions: 80, branches: 80, statements: 80 },
    },
  },
})
