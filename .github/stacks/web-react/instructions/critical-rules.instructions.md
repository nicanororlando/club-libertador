---
applyTo: "<component-path>/**"
---

# Instructions - Critical Rules (<component>, `web-react`)

These rules add React and browser detail to `core.instructions.md`. They never relax a core rule.

## 🚨 MANDATORY RULES - NEVER VIOLATE THESE

### 1. Framework Version Compatibility
- Check `package.json` for the installed versions of React, TypeScript, Vite, Tailwind CSS, Material UI, Vitest, MSW, and every other library
- DO NOT use APIs the installed version doesn't support (for example, Tailwind 4 uses CSS-first `@theme` config, not `tailwind.config.js`)
- When uncertain, read the library's type definitions in `node_modules` instead of relying on memory of older versions

### 2. Promises in the UI
- ✅ **DO** surface failures to the user (for example a form error state) instead of swallowing them
- ❌ **NEVER** mix `.then()` chains with `await` in the same flow

### 3. Client-Side Security
**Everything shipped to the browser is public.**

- ❌ **NEVER** put secrets, tokens, or private keys in client code. Every `VITE_*` environment variable is embedded in the bundle
- ❌ **NEVER** use `dangerouslySetInnerHTML` with content that isn't fully static and trusted
- ✅ **ALWAYS** validate and constrain form input (required fields, formats, maximum lengths) before submitting
- ✅ **ALWAYS** add `rel="noopener noreferrer"` to links with `target="_blank"`
- ✅ **ALWAYS** handle failed or non-2xx API responses with a user-visible error state
- The production build must work under the CSP baseline in `.github/playbooks/security.md`: no inline scripts or `eval`. With MUI/Emotion, styles need a nonce, or `'unsafe-inline'` for styles only, recorded as an accepted risk
- Collect only the personal data the feature needs

### 4. Date Display
- Send and receive ISO 8601 strings (`Date.prototype.toISOString()`) in API payloads and mocks; treat API dates as UTC unless the response says otherwise
- Format for display with `Intl.DateTimeFormat` using the active locale (default `<default-locale>`); don't hand-build date strings
- Don't pass raw `Date` objects across component boundaries; use strings or timestamps

### 5. React Performance
- ✅ **DO** memoize expensive computations with `useMemo`, and stabilize callbacks with `useCallback` when they're passed to memoized children
- ❌ **NEVER** pass inline object or array literals as props to memoized components
- ❌ **NEVER** make network calls during render; call `src/services` functions from event handlers or effects
- Respect `prefers-reduced-motion` for animation, and avoid layout-thrashing scroll handlers

### 6. Code Organization
- Shared primitives go in `src/components/ui`, site chrome in `src/components/layout`, page sections in `src/components/sections`
- Sub-components and hooks used by only one section live next to that section
- Copy and static content go in `src/data` (typed through `src/data/types.ts`), API access in `src/services`, network mocks in `src/mocks`

### 7. Suspense & ErrorBoundary Containment
**A failing optional or lazily loaded piece of UI MUST NEVER take down the whole page.**

`React.lazy` chunks and suspending data hooks throw to the nearest `Suspense` (while loading) and `ErrorBoundary` (on failure). If nothing local catches the failure, the entire app unmounts.

- ✅ **DO** wrap every `React.lazy` component and any optional async UI (embeds, widgets, enhancements) in a **local** `ErrorBoundary` from `react-error-boundary` plus a nearby `Suspense`. Install `react-error-boundary` with `npm install --save` the first time you need it
- ✅ **DO** use a fail-closed fallback: `fallback={null}` for optional UI, or a small static placeholder for content the layout depends on
- ❌ **NEVER** add lazy or suspending UI to the shared shell (`SiteLayout`, `Header`, `MobileNav`, `Footer`, `SkipLink`, `AppProviders`) without its own local boundary. The shell renders on every page

```tsx
<ErrorBoundary fallback={null}>
  <Suspense fallback={null}>
    <OptionalWidget />
  </Suspense>
</ErrorBoundary>
```
