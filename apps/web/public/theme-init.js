// Applies the member's theme and text size before the first paint (spec 20). A classic blocking
// script (the CSP allows no inline scripts); the app keeps the same cache in sync
// (src/features/preferences/uiPreferences.ts, which tests this file against its own logic).
try {
  const saved = JSON.parse(localStorage.getItem('clublibertador.ui') || '{}')
  const root = document.documentElement
  if (saved.theme === 'LIGHT') root.dataset.theme = 'light'
  if (saved.theme === 'DARK') root.dataset.theme = 'dark'
  if (saved.textSize === 'LARGE') root.dataset.textSize = 'large'
} catch {
  // Storage blocked or unreadable: the page follows the system theme.
}
