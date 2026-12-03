import type { AxeMatchers } from 'vitest-axe/matchers'

declare module 'vitest' {
  // oxlint-disable-next-line typescript/no-empty-object-type, typescript/no-explicit-any -- augments Vitest's generic interface
  interface Assertion<T = any> extends AxeMatchers {}
  // oxlint-disable-next-line typescript/no-empty-object-type -- augments Vitest's interface
  interface AsymmetricMatchersContaining extends AxeMatchers {}
}
