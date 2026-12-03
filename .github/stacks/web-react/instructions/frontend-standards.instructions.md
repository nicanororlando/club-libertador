---
applyTo: "<component-path>/**"
---

# Instructions - Frontend Standards (<component>, `web-react`)

These standards add to `core.instructions.md`.

## 🎨 Component Design

- **Keep components small and focused** (ideally < 200 lines), each with a single, clear purpose
- **Avoid "god components"** that render whole pages with complex logic; split into presentation and container components
- **Minimize conditional rendering** in one component: extract complex conditional UI, keep ternaries to 1-2 levels, use early returns
- **State:** keep it minimal and derive what you can instead of storing it; lift it only when sharing requires it, and use context instead of prop drilling
- **Hooks:** extract complex stateful logic into focused custom hooks; separate business logic from UI logic. Effects clean up after themselves (return a cleanup; abort fetches with `AbortController`)
- **Organization:** feature-based folders, one component per file (small, tightly coupled sub-components excepted), names that reflect purpose

## 🎨 Styling & Design System

- **Use design tokens, never raw values.** Colors, type sizes, radii, shadows, easing, and container widths come from `src/styles/tokens.ts`, exposed to Tailwind by `src/styles/theme.css`. Use the token utilities (for example `bg-primary`, `text-ink-muted`, `rounded-card`, `shadow-card`, `max-w-site`)
- **Never** write raw hex/rgb colors or arbitrary values (`bg-[#165a3c]`, `text-[17px]`) when a token exists. If none fits, follow the resolution ladder in `.agent-os/product/design-system.md`: resolve the value or ask; never invent one
- **Add tokens in pairs:** a new token goes into both `tokens.ts` and `theme.css`, and new color pairs must meet WCAG AA contrast
- **Layout primitives first:** use `Container`, `Section`, `SectionHeader`, `Card`, and Tailwind layout utilities before writing custom CSS. Hero and closing panels use `GlowPanel` (`bg-glow-panel`, `bg-dot-grid`, `bg-grain` from `src/styles/utilities.css`)
- **Material UI** (if used) is styled only through `src/styles/muiTheme.ts`; don't add `sx` overrides that duplicate theme decisions
- **Combine classes** with `cn()`; keep variant-to-class maps as `Record<Variant, string>` constants
- **Icons** come from `lucide-react`; decorative icons get `aria-hidden="true"`

## 🧩 Types & Reuse

- **Search for existing types** before creating new ones; content types live in `src/data/types.ts`. Consolidate identical props into one shared type
- **Search before writing:** components in `src/components`, helpers in `src/lib`, hooks in `src/hooks`. Anchor/scroll handling, form validation, and class-name variants are common sources of duplication

## 💤 Lazy Loading

- **Only use `React.lazy()`** for components that are conditionally rendered (opened by user interaction, for example) and heavy enough to justify a separate chunk
- **Don't lazy-load** sections that always render with the page
- Every lazy component needs a local `ErrorBoundary` + `Suspense` (critical rules, Rule 7)

## ♿ Accessibility Testing

- **Every new or changed UI component has an automated accessibility test** using `vitest-axe`
- Cover **each distinct visual state** the change introduces or touches (default, disabled, error, open/closed, with/without optional content)

```tsx
import { axe } from 'vitest-axe'

it('has no accessibility violations', async () => {
  const { container } = render(<MyComponent />)
  expect(await axe(container)).toHaveNoViolations()
})
```

- For UI rendered in a portal (dialogs, drawers, menus), audit `document.body` instead of `container`
- jsdom-based axe can't check color contrast; contrast and real rendering are checked by the Playwright axe scans (see `e2e-testing`). Check new color pairs against the required pairs in `.agent-os/product/design-system.md`

## 🚫 Frontend Anti-Patterns

- **Monolithic components**, **prop drilling**, **business logic inside JSX**, **overly nested JSX**, **hook overload**
- **Raw design values** instead of tokens; **manual layout CSS** that primitives already express
- **Hard-coded copy** in components; **duplicate types** across files
- **Unnecessary lazy loading** of components that always render with their parent
