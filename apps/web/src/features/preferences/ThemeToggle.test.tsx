import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { afterEach, describe, expect, it } from 'vitest'

import { AppProviders } from '@/app/AppProviders'
import { createQueryClient } from '@/app/queryClient'
import { AppLayout } from '@/components/layout/AppLayout'
import { uiLabels } from '@/data/es-AR/uiLabels'
import { mockPreferences } from '@/mocks/data'
import type { PreferencesResponse } from '@/services/api-types'
import { server } from '@/mocks/server'
import { sessionProviderFor, signInAs, signInConfig } from '@/test/renderApp'

import { readCachedUiPreferences } from './uiPreferences'

const root = document.documentElement

function renderHeader() {
  const router = createMemoryRouter(
    [{ element: <AppLayout />, children: [{ path: '/', element: <h1>Página</h1> }] }],
    { initialEntries: ['/'] },
  )
  return render(
    <AppProviders
      config={signInConfig}
      sessionProvider={sessionProviderFor(signInConfig)}
      queryClient={createQueryClient({ retryDelay: 0 })}
    >
      <RouterProvider router={router} />
    </AppProviders>,
  )
}

function toggle() {
  return within(screen.getByRole('banner')).getByRole('button', { name: uiLabels.darkTheme })
}

afterEach(() => {
  localStorage.clear()
  delete root.dataset.theme
})

describe('ThemeToggle', () => {
  it('switches a visitor between the light and the dark theme on this device', async () => {
    const user = userEvent.setup()
    renderHeader()

    // jsdom's system scheme is light.
    expect(toggle()).toHaveAttribute('aria-pressed', 'false')

    await user.click(toggle())
    expect(root.dataset.theme).toBe('dark')
    expect(readCachedUiPreferences().theme).toBe('DARK')
    expect(toggle()).toHaveAttribute('aria-pressed', 'true')

    await user.click(toggle())
    expect(root.dataset.theme).toBe('light')
    expect(readCachedUiPreferences().theme).toBe('LIGHT')
    expect(toggle()).toHaveAttribute('aria-pressed', 'false')
  })

  it('follows a theme set elsewhere on the page', async () => {
    renderHeader()

    root.dataset.theme = 'dark'

    await waitFor(() => expect(toggle()).toHaveAttribute('aria-pressed', 'true'))
  })

  it('saves the theme on the account of a member with preferences', async () => {
    const user = userEvent.setup()
    signInAs({ emailVerified: true })
    const stored: PreferencesResponse = { ...mockPreferences, theme: 'LIGHT' }
    const saved: PreferencesResponse[] = []
    server.use(
      http.get('/api/v1/users/me/preferences', () =>
        HttpResponse.json({ content: stored, metadata: {} }),
      ),
      http.put('/api/v1/users/me/preferences', async ({ request }) => {
        const body = (await request.json()) as PreferencesResponse
        saved.push(body)
        return HttpResponse.json({ content: body, metadata: {} })
      }),
    )
    renderHeader()
    // The account's theme reaches the page once its preferences have loaded.
    await waitFor(() => expect(root.dataset.theme).toBe('light'))

    await user.click(toggle())

    await waitFor(() => expect(saved).toHaveLength(1))
    expect(saved[0]).toEqual({ ...stored, theme: 'DARK' })
  })
})
