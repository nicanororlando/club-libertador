import { useSyncExternalStore } from 'react'

const query = '(prefers-color-scheme: dark)'

function subscribe(onChange: () => void): () => void {
  if (typeof window.matchMedia !== 'function') return () => undefined
  const media = window.matchMedia(query)
  media.addEventListener('change', onChange)
  return () => media.removeEventListener('change', onChange)
}

function getSnapshot(): boolean {
  return typeof window.matchMedia === 'function' && window.matchMedia(query).matches
}

// Whether the system asks for a dark color scheme; follows changes while the page is open.
export function usePrefersDarkScheme(): boolean {
  return useSyncExternalStore(subscribe, getSnapshot)
}
