import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { axe } from 'vitest-axe'

import { sessionCopy } from '@/data/es-AR/session'
import { paths } from '@/data/paths'
import { mockMe } from '@/mocks/data'
import { server } from '@/mocks/server'
import { auth0Mock } from '@/test/auth0Mock'
import { renderApp, signInAs } from '@/test/renderApp'

const copy = sessionCopy.verifyEmail

async function renderUnverified() {
  const me = signInAs({ emailVerified: false })
  const view = renderApp(paths.verifyEmail)
  await screen.findByRole('heading', { name: copy.title })
  return { me, ...view }
}

describe('VerifyEmailPage', () => {
  it('explains where the email went', async () => {
    const { me, container } = await renderUnverified()

    expect(screen.getByText(copy.description(me.email))).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('resends the email and starts a 60-second cooldown', async () => {
    let sent = 0
    server.use(
      http.post('/api/v1/users/me/verification-email', () => {
        sent += 1
        return new HttpResponse(null, { status: 202 })
      }),
    )
    const { container } = await renderUnverified()

    await userEvent.click(screen.getByRole('button', { name: copy.resend }))

    expect(await screen.findByText(copy.resent)).toBeVisible()
    expect(screen.getByRole('button', { name: copy.resendIn(60) })).toBeDisabled()
    expect(sent).toBe(1)
    expect(await axe(container)).toHaveNoViolations()
  })

  it('shows why the email could not be sent', async () => {
    server.use(
      http.post('/api/v1/users/me/verification-email', () =>
        HttpResponse.json(
          { errors: [{ code: 'rate_limited', description: 'x' }] },
          { status: 429 },
        ),
      ),
    )
    const { container } = await renderUnverified()

    await userEvent.click(screen.getByRole('button', { name: copy.resend }))

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.errors.rate_limited)
    expect(await axe(container)).toHaveNoViolations()
  })

  it('refreshes the token and says so when the email is still unverified', async () => {
    await renderUnverified()

    await userEvent.click(screen.getByRole('button', { name: copy.alreadyVerified }))

    expect(await screen.findByText(copy.stillUnverified)).toBeVisible()
    expect(auth0Mock.getAccessTokenSilently).toHaveBeenCalledWith({ cacheMode: 'off' })
  })

  it('continues once the email is verified', async () => {
    const { router } = await renderUnverified()
    server.use(
      http.get('/api/v1/users/me', () =>
        HttpResponse.json({ content: { ...mockMe, emailVerified: true }, metadata: {} }),
      ),
    )

    await userEvent.click(screen.getByRole('button', { name: copy.alreadyVerified }))

    await waitFor(() => expect(router.state.location.pathname).toBe(paths.home))
  })
})
