# Design System

> Product doc for `Club Libertador`, activated from the `web-react` profile. It is the default visual identity, adapted from the clonify.com reference: the palette, type hierarchy, spacing, components, hover states, and motion are adapted, but clonify's content, logo, and branding are never copied. Change the brand values here during the skeleton spec if the product needs its own identity; keep the structure. **Existing code (brownfield):** replace every table with the values from the existing token sources instead of these defaults.
>
> **Live sources of truth:** `src/styles/tokens.ts` (all values), mirrored by `src/styles/theme.css` (Tailwind `@theme`; parity enforced by `tokens.test.ts`), `src/styles/utilities.css` (signature surfaces), `src/styles/muiTheme.ts` (if MUI is used), and `src/components/ui/**`. Once the code exists, the code wins over the tables below.

## Identity (clonify.com reference → default adaptation)

| Aspect | Reference | Default adaptation |
|---|---|---|
| Surfaces | White, subtle `#fafafa`, muted `#f4f4f4`, borders `#e4e4e4` | The same airy neutral base with a faint green tint |
| Ink | `#141414` / `#3f3f3f` / `#636363` | Green-tinted ink `#111a15` / `#3b4540` / `#5e6862` |
| Primary | Forest green `#1b5e3f` | Forest `#165a3c` (hover `#114a31`, soft `#e0eee6`) |
| Brand highlight | Lime `#c8f24f` | Lime `#c4f43f` (hover `#d4fa72`) |
| Secondary accent | Pink `#e6399b` | **Teal** `#0e7268` (soft `#ddf2ef`) |
| Hero / closing panel | Inset dark-green gradient panel, radial glow, dot grid, grain, radius 28px | `GlowPanel`: `#12382a` → `#08190f`, glow `#46be7d`, dot grid + grain, radius 28px |
| Typography | Geist; tight, heavy display titles | Geist + Geist Mono (eyebrows), with the hierarchy below |
| Buttons | Radius 10px, min-height 52px, 17px/600, press `scale(.97)`, lime variant on dark | `Button` variants `primary`, `lime`, `outline`, `ghost` |
| Cards | Radius 20px, deep soft shadows | `Card` with `shadow-card` and `shadow-card-hover` |
| Tags | Radius 6px, 12.5px/600, tinted background | `Badge` |
| Header | Sticky and white, with a 1px border once the page scrolls | Sticky `Header` with a scroll separator, `wide` container |
| Rhythm | Sections 120px apart (88px on mobile) | `Section` vertical padding 88px → 120px |
| Motion | `cubic-bezier(.23, 1, .32, 1)`, 200 / 350 / 550ms | The `ease-soft` token with the same durations |

**Logo (chosen by the owner, 2026-12-03):** a lime C whose dot is a tick (a benefit, registered) on a `primary` tile with radius 12 of 48. Sources: `apps/web/public/logo.svg` and `favicon.svg`, and `LogoMark` in `components/layout/Logo.tsx` (the same drawing); `npm run icons` regenerates the app icons from `logo.svg`, and `public/og-image.png` (1200×630, the link preview) shows it too.

## Color tokens

| Token | Value | Use |
|---|---|---|
| `ink` / `ink-muted` / `ink-subtle` | `#111a15` / `#3b4540` / `#5e6862` | Primary, secondary, tertiary text |
| `surface` / `surface-subtle` / `surface-muted` | `#ffffff` / `#f8f9f7` / `#f1f3f0` | Page and cards / alternate background / muted sections |
| `border` / `border-strong` | `#e2e6e1` / `#c9d0ca` | Hairlines / input borders |
| `primary` / `primary-hover` / `primary-soft` | `#165a3c` / `#114a31` / `#e0eee6` | Buttons, links, focus / hover / soft background |
| `lime` / `lime-hover` | `#c4f43f` / `#d4fa72` | Brand highlight, CTA on dark, `::selection` |
| `teal` / `teal-soft` | `#0e7268` / `#ddf2ef` | Secondary accent |
| `deep` / `deep-end` / `glow` | `#12382a` / `#08190f` / `#46be7d` | GlowPanel gradient and radial glow |
| `error` | `#b42318` | Form errors |

**Required WCAG AA pairs (≥ 4.5:1), in both palettes:** `ink`, `ink-muted`, and `ink-subtle` on `surface`; `ink-subtle` on `surface-muted`; `surface` on `primary` and on `primary-hover`; `deep-end` on `lime` (lime buttons and badges use `text-deep-end`, the same in both themes); `primary` on `primary-soft` and on `surface`; `teal` on `teal-soft`; `error` on `surface`. Light palette only: `surface` on `deep` (the always-dark panels). `tokens.test.ts` computes every pair. Text over the GlowPanel gradient is checked by hand, because axe reports it as incomplete.

### Dark theme (spec 20) — approved by the owner (2026-12-03)

The member picks "Como el dispositivo" (default: follows `prefers-color-scheme`), "Claro" or "Oscuro" in `/cuenta` › Preferencias. Same roles, dark values (`tokens.darkColors`, mirrored in `theme.css` for `:root[data-theme='dark']` and for a dark system setting); the brand surfaces (`lime`, `deep`, `deep-end`, `glow`) don't change.

| Token | Dark value |
|---|---|
| `ink` / `ink-muted` / `ink-subtle` | `#e8eeea` / `#bcc7c0` / `#97a39c` |
| `surface` / `surface-subtle` / `surface-muted` | `#0f1613` / `#141d19` / `#1b2621` |
| `border` / `border-strong` | `#2b3731` / `#56635b` |
| `primary` / `primary-hover` / `primary-soft` | `#6dcf98` / `#8adbad` / `#173a2a` (buttons: dark text on light green) |
| `teal` / `teal-soft` | `#5ccabe` / `#123532` |
| `error` | `#ff8f84` |
| `lime`, `lime-hover`, `deep`, `deep-end`, `glow` | unchanged |

Surfaces that must look the same in every theme carry `data-theme="light"` (it re-applies the light palette and `color-scheme: light` to that subtree, and sets its own text color): `GlowPanel`, the update toast, the logo mark, the credential QR code (scanners can't read an inverted code) and the counter's green/red result screens. "Letra grande" sets the root font size to 112.5%. `public/theme-init.js` applies the cached choice before the first paint (no inline scripts under the CSP).

## Typography

| Role | Size | Weight | Line height | Tracking |
|---|---|---|---|---|
| Display (h1) | `clamp(2.5rem, 5vw, 4rem)` | 600 | 1 | -0.045em |
| Title (h2) | `clamp(2rem, 3.6vw, 3rem)` | 600 | 1.05 | -0.035em |
| Subtitle (h3) | 1.5rem | 600 | 1.2 | -0.02em |
| Card title (h4) | 1.125rem | 600 | 1.3 | -0.01em |
| Lead | `clamp(1.08rem, 1.4vw, 1.22rem)` | 400 | 1.45 | 0 |
| Body | 1rem | 400 | 1.6 | 0 |
| Eyebrow (Geist Mono, uppercase) | 0.8125rem | 500 | 1.2 | 0.08em |

Fonts: `'Geist', ui-sans-serif, system-ui, sans-serif` and `'Geist Mono', ui-monospace, monospace`. Headings use `text-wrap: balance`.

## Shape, depth, motion, layout

| Token | Value |
|---|---|
| Radius `chip` / `control` / `card` / `panel` | 6px / 10px / 20px / 28px |
| `shadow-card` | `0 1px 2px rgb(17 26 21 / 0.04), 0 8px 24px -12px rgb(17 26 21 / 0.12)` |
| `shadow-card-hover` | `0 2px 4px rgb(17 26 21 / 0.04), 0 24px 48px -24px rgb(17 26 21 / 0.22)` |
| `shadow-panel` | `0 32px 64px -24px rgb(0 0 0 / 0.45)` |
| `ease-soft` and durations | `cubic-bezier(0.23, 1, 0.32, 1)`; fast 200ms, base 350ms, slow 550ms |
| Containers | `site` 1200px, `wide` 1400px; gutters 24px → 40px from `lg` |
| Header height | 72px (`--header-height`, which is also the `scroll-margin-top` for anchors) |
| Breakpoints | sm 640, md 768, lg 1024, xl 1280 (Tailwind and MUI aligned) |

## Signature surfaces (`src/styles/utilities.css`)

```css
@utility bg-glow-panel {
  background-image:
    radial-gradient(70% 55% at 50% -12%, color-mix(in srgb, var(--color-glow) 28%, transparent), transparent 70%),
    linear-gradient(180deg, var(--color-deep), var(--color-deep-end));
}
@utility bg-dot-grid {
  background-image: radial-gradient(rgb(255 255 255 / 0.07) 1px, transparent 1.3px);
  background-size: 22px 22px;
  mask-image: radial-gradient(60% 50% at 50% 66%, #000 25%, transparent 80%);
}
@utility bg-grain { /* inline SVG feTurbulence noise (baseFrequency .85, 2 octaves) */ }
```

`GlowPanel` = `bg-glow-panel` plus `bg-dot-grid` and `bg-grain` overlays, `rounded-panel`, `shadow-panel`, and a 12px side margin on mobile.

## Examples and motion utilities

- **`PhoneFrame`** draws a phone around an example screen (`size` `default`/`compact`, fixed widths so a changing screen doesn't move the page; `tone="onDark"` inside a `GlowPanel`). **`ExampleQr`** is a QR-like drawing that encodes nothing (`variant` changes the scatter). **`FaqList`** is a list of native `<details>` with the chevron right before the question. Everything illustrative carries the lime "Ejemplo" badge; never a real or invented business name.
- **Entries:** `enter-rise` and `enter-pop` play once when an element mounts, for content a visitor asked for (a chosen example, a result). Content that is there when the page loads uses `enter-slide` (the same rise without the fade) or nothing: text must never be half-transparent while the page loads. **`reveal-up`** raises a block as it scrolls into view (scroll-driven, position only, so text is never half-transparent; no fallback). **`details-slide`** slides a `<details>` open where the browser can animate to an intrinsic size. All of them apply only with `prefers-reduced-motion: no-preference`.
- **Example credential ring:** outside the live credential, an ancestor's `data-ring="still"` keeps the `credential-ring` still and `data-ring="once"` turns it once (4 s) when the element mounts. Anything that would move for more than five seconds needs a Pause control (WCAG 2.2.2), as the welcome walkthrough has.
- Rules that override a utility's animation go in `@layer utilities`: a rule in `@layer components` loses to the utility whatever its specificity.

## Resolution ladder (for every visual value from a mockup, screenshot, or reference)

1. **Token:** an existing token, used through its Tailwind utility (or `tokens.*` in TS/MUI)
2. **Utility or primitive:** `utilities.css`, or `Container`, `Section`, `SectionHeader`, `Card`, `Badge`, `Button` variants, `GlowPanel`
3. **Sibling component:** the same folder first, then a repo-wide grep for the visual keyword (`card`, `panel`, `glow`, `badge`, `hero`, `cta`, ...)
4. **Ask:** record it as an open question in the spec. Never substitute the "closest" value

**Hard rules:** no raw hex or arbitrary values when a token exists. A new token goes into `tokens.ts` and `theme.css` (and `muiTheme.ts` if needed) in the same change, with its contrast pairs checked. A state variant (color, icon, border) is a single lookup. Icons come from `lucide-react` with the same meaning as their siblings; decorative icons get `aria-hidden="true"`. Customize a primitive through its variant prop, then by a new variant, then with `className` (layout only). Motion uses `ease-soft` plus the durations and always has a `prefers-reduced-motion` fallback.
