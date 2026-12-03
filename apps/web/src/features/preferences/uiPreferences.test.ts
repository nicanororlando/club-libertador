import { readFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

import { afterEach, describe, expect, it, vi } from 'vitest'

import {
  applyUiPreferences,
  cacheUiPreferences,
  readCachedUiPreferences,
  UI_PREFERENCES_KEY,
  type UiPreferences,
} from './uiPreferences'

const themeInit = readFileSync(
  join(dirname(fileURLToPath(import.meta.url)), '../../../public/theme-init.js'),
  'utf8',
)

const root = document.documentElement

function runThemeInit() {
  // The same file index.html loads before the app.
  new Function(themeInit)()
}

function rootAttributes() {
  return { theme: root.dataset.theme, textSize: root.dataset.textSize }
}

const combinations: UiPreferences[] = (['SYSTEM', 'LIGHT', 'DARK'] as const).flatMap((theme) =>
  (['NORMAL', 'LARGE'] as const).map((textSize) => ({ theme, textSize })),
)

afterEach(() => {
  localStorage.clear()
  delete root.dataset.theme
  delete root.dataset.textSize
})

describe('UI preferences', () => {
  it.each(combinations)('applies %o the same way as the first-paint script', (preferences) => {
    applyUiPreferences(preferences)
    const applied = rootAttributes()
    delete root.dataset.theme
    delete root.dataset.textSize

    cacheUiPreferences(preferences)
    runThemeInit()

    expect(rootAttributes()).toEqual(applied)
    expect(readCachedUiPreferences()).toEqual(preferences)
  })

  it('sets the attributes theme.css and index.css use', () => {
    applyUiPreferences({ theme: 'DARK', textSize: 'LARGE' })
    expect(rootAttributes()).toEqual({ theme: 'dark', textSize: 'large' })

    applyUiPreferences({ theme: 'SYSTEM', textSize: 'NORMAL' })
    expect(rootAttributes()).toEqual({ theme: undefined, textSize: undefined })
  })

  it('falls back to the defaults on a missing or damaged cache', () => {
    expect(readCachedUiPreferences()).toEqual({ theme: 'SYSTEM', textSize: 'NORMAL' })

    localStorage.setItem(UI_PREFERENCES_KEY, '{nope')
    runThemeInit()

    expect(readCachedUiPreferences()).toEqual({ theme: 'SYSTEM', textSize: 'NORMAL' })
    expect(rootAttributes()).toEqual({ theme: undefined, textSize: undefined })
  })

  it('ignores unknown values', () => {
    localStorage.setItem(UI_PREFERENCES_KEY, JSON.stringify({ theme: 'PINK', textSize: 'HUGE' }))

    expect(readCachedUiPreferences()).toEqual({ theme: 'SYSTEM', textSize: 'NORMAL' })
  })

  it('still applies the theme when storage is blocked', () => {
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new DOMException('Blocked', 'SecurityError')
    })

    cacheUiPreferences({ theme: 'DARK', textSize: 'NORMAL' })
    applyUiPreferences({ theme: 'DARK', textSize: 'NORMAL' })

    expect(root.dataset.theme).toBe('dark')
  })
})
