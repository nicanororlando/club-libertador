import '@testing-library/jest-dom/vitest'

import { cleanup, configure } from '@testing-library/react'
import { afterAll, afterEach, beforeAll, expect, vi } from 'vitest'
import * as axeMatchers from 'vitest-axe/matchers'

import { server } from '@/mocks/server'

import { resetAuth0Mock } from './auth0Mock'
import { resetServiceWorkerStub } from './pwaRegisterStub'

vi.mock('@auth0/auth0-react', () => import('./auth0Mock'))

expect.extend(axeMatchers)

// Pages are lazy chunks preloaded per test file (renderApp.tsx); the timeout only has to cover
// rendering and the mocked API.
configure({ asyncUtilTimeout: 3000 })

// jsdom implements neither scrolling nor canvas; axe-core probes canvas while auditing.
Element.prototype.scrollIntoView = vi.fn<() => void>()
window.scrollTo = vi.fn<() => void>()
HTMLCanvasElement.prototype.getContext = vi.fn<() => null>(() => null)

// jsdom has no modal dialogs or popovers: open and close them through the `open` attribute.
HTMLDialogElement.prototype.showModal = function showModal(this: HTMLDialogElement) {
  this.setAttribute('open', '')
}
HTMLDialogElement.prototype.close = function close(this: HTMLDialogElement) {
  this.removeAttribute('open')
  this.dispatchEvent(new Event('close'))
}
HTMLElement.prototype.hidePopover = vi.fn<() => void>()

// jsdom has no object URLs (used to save downloads).
URL.createObjectURL = vi.fn<(blob: Blob) => string>(() => 'blob:test')
URL.revokeObjectURL = vi.fn<(url: string) => void>()

beforeAll(() => server.listen({ onUnhandledFrame: 'error' }))
afterEach(() => {
  cleanup()
  server.resetHandlers()
  server.events.removeAllListeners()
  resetServiceWorkerStub()
  resetAuth0Mock()
  // The member's theme and text size (PreferencesSync) live on <html> and in localStorage.
  localStorage.clear()
  delete document.documentElement.dataset.theme
  delete document.documentElement.dataset.textSize
})
afterAll(() => server.close())
