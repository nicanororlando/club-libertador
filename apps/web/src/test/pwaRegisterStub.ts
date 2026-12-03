import { useSyncExternalStore } from 'react'
import { vi } from 'vitest'

// Stands in for `virtual:pwa-register/react` in unit tests (aliased in vitest.config.ts).
// Tests call `simulateUpdateAvailable()` to show the update prompt.
let needRefresh = false
const listeners = new Set<() => void>()
const notify = () => listeners.forEach((listener) => listener())

export const updateServiceWorker = vi.fn<(reloadPage?: boolean) => Promise<void>>(() =>
  Promise.resolve(),
)

export function simulateUpdateAvailable() {
  needRefresh = true
  notify()
}

export function resetServiceWorkerStub() {
  needRefresh = false
  updateServiceWorker.mockClear()
  notify()
}

function setNeedRefresh(value: boolean | ((previous: boolean) => boolean)) {
  needRefresh = typeof value === 'function' ? value(needRefresh) : value
  notify()
}

function subscribe(listener: () => void) {
  listeners.add(listener)
  return () => listeners.delete(listener)
}

export function useRegisterSW() {
  const current = useSyncExternalStore(subscribe, () => needRefresh)
  return {
    needRefresh: [current, setNeedRefresh] as const,
    offlineReady: [false, () => undefined] as const,
    updateServiceWorker,
  }
}
