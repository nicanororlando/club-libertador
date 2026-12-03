import { Moon, Sun } from 'lucide-react'
import { useSyncExternalStore } from 'react'

import { uiLabels } from '@/data/es-AR/uiLabels'
import { usePrefersDarkScheme } from '@/hooks/usePrefersDarkScheme'
import { cn } from '@/lib/cn'

import { applyUiPreferences, cacheUiPreferences, readCachedUiPreferences } from './uiPreferences'
import { usePreferences, useSavePreferences } from './usePreferences'

// The theme fixed on the page (data-theme), whoever set it: this toggle, the account
// preferences, the server copy or another tab.
function subscribeToThemeAttribute(onChange: () => void): () => void {
  const observer = new MutationObserver(onChange)
  observer.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] })
  return () => observer.disconnect()
}

function getThemeAttribute(): string | undefined {
  return document.documentElement.dataset.theme
}

// Whether the page shows the dark theme now: the fixed one, otherwise the system's.
function useIsDarkTheme(): boolean {
  const fixed = useSyncExternalStore(subscribeToThemeAttribute, getThemeAttribute)
  const systemDark = usePrefersDarkScheme()
  return fixed ? fixed === 'dark' : systemDark
}

interface ThemeToggleProps {
  className?: string
}

// The header's day/night switch. Fixes the opposite of the theme shown now, on this device at
// once and, for a member with preferences, on their account too (the same as "Apariencia").
export function ThemeToggle({ className }: ThemeToggleProps) {
  const isDark = useIsDarkTheme()
  const preferences = usePreferences()
  const save = useSavePreferences()
  const Icon = isDark ? Moon : Sun

  const toggle = () => {
    const theme = isDark ? 'LIGHT' : 'DARK'
    const next = { ...readCachedUiPreferences(), theme } as const
    applyUiPreferences(next)
    cacheUiPreferences(next)
    if (preferences.data) save.mutate({ ...preferences.data, theme })
  }

  return (
    <button
      type="button"
      aria-pressed={isDark}
      aria-label={uiLabels.darkTheme}
      title={uiLabels.darkTheme}
      onClick={toggle}
      className={cn(
        'inline-flex size-11 touch-manipulation items-center justify-center rounded-control text-ink-muted transition-colors duration-(--duration-fast) ease-soft hover:bg-surface-muted hover:text-ink focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary',
        className,
      )}
    >
      <Icon aria-hidden="true" className="size-5" />
    </button>
  )
}
