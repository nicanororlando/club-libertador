import { useEffect } from 'react'

import {
  applyUiPreferences,
  cacheUiPreferences,
  readCachedUiPreferences,
  UI_PREFERENCES_KEY,
} from './uiPreferences'
import { usePreferences } from './usePreferences'

// Applies the member's theme and text size to the page (and caches them for the next first paint)
// whenever they load or change, here or in another tab. Renders nothing.
export function PreferencesSync() {
  const { data } = usePreferences()
  const theme = data?.theme
  const textSize = data?.textSize

  useEffect(() => {
    if (!theme || !textSize) return
    applyUiPreferences({ theme, textSize })
    cacheUiPreferences({ theme, textSize })
  }, [theme, textSize])

  useEffect(() => {
    const onStorage = (event: StorageEvent) => {
      if (event.key === UI_PREFERENCES_KEY) applyUiPreferences(readCachedUiPreferences())
    }
    window.addEventListener('storage', onStorage)
    return () => window.removeEventListener('storage', onStorage)
  }, [])

  return null
}
