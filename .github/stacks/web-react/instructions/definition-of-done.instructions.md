---
applyTo: "<component-path>/**"
---

# Instructions - Definition of Done (<component>, `web-react`)

Git, branch, and commit rules are in the core `workflow.instructions.md`. This file only adds what "done" means for this stack.

## 🔧 Validation Gate

Run from `<component-path>`. Every command must pass before a commit:

```bash
npm run lint
npm run typecheck
npm run format:check      # npm run format to fix
npm test
npm run build             # always when config, dependencies, index.html, or anything outside src/ changed (CI always runs it)
npm run test:e2e
```

## ✅ Definition of Done

- [ ] Validation gate passes, with no lint errors in the code you changed
- [ ] Coverage: 80% floor in the gate, 90% on changed lines in PRs (`.github/playbooks/testing.md`)
- [ ] Changed pages stay within the Core Web Vitals budget (.github/playbooks/testing.md)
- [ ] New or changed UI has a `vitest-axe` test for each visual state
- [ ] New or changed user flows have Playwright coverage on the right project(s), with an axe scan of each new state
- [ ] New API calls have MSW handlers and `page.route()` mocks for success and failure
- [ ] Styles use design tokens; copy lives in `src/data`
- [ ] Manual smoke test with `npm run dev` for visible UI changes: mobile and desktop widths, keyboard navigation, no console errors
- [ ] No secrets, commented-out code, unused imports, or unrelated formatting changes in the diff

## 🔍 Pull Request Call-outs

When a PR is requested, call out: new dependencies, new environment variables (all `VITE_*` values are public), new external endpoints, design-token changes, and accessibility exceptions.
