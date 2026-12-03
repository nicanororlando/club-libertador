import { useSyncExternalStore } from 'react'

function subscribe(onChange: () => void): () => void {
  document.addEventListener('visibilitychange', onChange)
  return () => document.removeEventListener('visibilitychange', onChange)
}

function getSnapshot(): boolean {
  return document.visibilityState !== 'hidden'
}

// Whether the page is visible (not a background tab or a locked screen); follows changes.
export function useDocumentVisible(): boolean {
  return useSyncExternalStore(subscribe, getSnapshot)
}
