import { render, screen } from '@testing-library/react'
import { beforeAll, describe, expect, it } from 'vitest'

import App from '@/App'
import { landing } from '@/data/es-AR/landing'
import { loadSessionProvider } from '@/features/session/SessionProvider'
import { mockRuntimeConfig } from '@/mocks/handlers'

// Loads the lazy home page chunk once, so the test doesn't pay for its transform.
beforeAll(async () => {
  await import('@/pages/Home/HomePage')
})

describe('App', () => {
  it('renders the shell and the landing page', async () => {
    const sessionProvider = await loadSessionProvider(mockRuntimeConfig)
    render(<App config={mockRuntimeConfig} sessionProvider={sessionProvider} />)

    expect(
      await screen.findByRole('heading', { level: 1, name: landing.hero.title }),
    ).toBeInTheDocument()
    expect(screen.getByRole('banner')).toBeInTheDocument()
    expect(screen.getByRole('contentinfo')).toBeInTheDocument()
  })
})
