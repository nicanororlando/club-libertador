import type { TextSizePreference, ThemePreference } from '@/services/api-types'

// The theme and text size, cached on this device so public/theme-init.js applies them before the
// first paint (they aren't sensitive). The server copy (GET /users/me/preferences) wins once read.
export const UI_PREFERENCES_KEY = 'clublibertador.ui'

export interface UiPreferences {
  theme: ThemePreference
  textSize: TextSizePreference
}

export const defaultUiPreferences: UiPreferences = { theme: 'SYSTEM', textSize: 'NORMAL' }

// SYSTEM sets no attribute, so theme.css follows prefers-color-scheme.
const themeAttributes: Record<ThemePreference, string | undefined> = {
  SYSTEM: undefined,
  LIGHT: 'light',
  DARK: 'dark',
}

function setData(root: HTMLElement, name: 'theme' | 'textSize', value: string | undefined) {
  if (value) root.dataset[name] = value
  else delete root.dataset[name]
}

export function applyUiPreferences(
  { theme, textSize }: UiPreferences,
  root: HTMLElement = document.documentElement,
) {
  setData(root, 'theme', themeAttributes[theme])
  setData(root, 'textSize', textSize === 'LARGE' ? 'large' : undefined)
}

function isTheme(value: unknown): value is ThemePreference {
  return value === 'SYSTEM' || value === 'LIGHT' || value === 'DARK'
}

function isTextSize(value: unknown): value is TextSizePreference {
  return value === 'NORMAL' || value === 'LARGE'
}

export function readCachedUiPreferences(): UiPreferences {
  try {
    const saved = JSON.parse(localStorage.getItem(UI_PREFERENCES_KEY) ?? '{}') as Record<
      string,
      unknown
    >
    return {
      theme: isTheme(saved.theme) ? saved.theme : defaultUiPreferences.theme,
      textSize: isTextSize(saved.textSize) ? saved.textSize : defaultUiPreferences.textSize,
    }
  } catch {
    return defaultUiPreferences
  }
}

// Storage can be blocked (private mode, site data off): the theme still applies to this page.
export function cacheUiPreferences({ theme, textSize }: UiPreferences) {
  try {
    localStorage.setItem(UI_PREFERENCES_KEY, JSON.stringify({ theme, textSize }))
  } catch {
    // Nothing to do: the next visit starts from the system theme until the server answers.
  }
}
