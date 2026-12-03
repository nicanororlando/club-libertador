import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { axe } from 'vitest-axe'

import { accountCopy } from '@/data/es-AR/account'
import { signInCopy } from '@/data/es-AR/signIn'
import { paths } from '@/data/paths'
import { mockDevAccount } from '@/mocks/data'
import { server } from '@/mocks/server'
import { auth0Mock } from '@/test/auth0Mock'
import { localConfig, renderApp, signInLocallyAs } from '@/test/renderApp'

const fields = signInCopy.fields
const returnToAccount = `${paths.signIn}?returnTo=${encodeURIComponent(paths.account)}`

async function renderSignIn(path: string = paths.signIn) {
  const view = renderApp(path, { config: localConfig })
  await screen.findByRole('heading', { level: 1, name: signInCopy.title })
  return view
}

// The header has its own "Ingresar" button; the form's is inside the tab panel.
function submitButton(name: string = signInCopy.submit.signIn) {
  return within(screen.getByRole('tabpanel')).getByRole('button', { name })
}

async function fillSignIn(email: string, password: string) {
  await userEvent.type(screen.getByLabelText(fields.email), email)
  await userEvent.type(screen.getByLabelText(fields.password), password)
  await userEvent.click(submitButton())
}

function answerSignIn(status: number, code: string) {
  server.use(
    http.post('/api/dev-auth/sign-in', () =>
      HttpResponse.json({ errors: [{ code, description: code }] }, { status }),
    ),
  )
}

describe('SignInPage (local identity provider)', () => {
  it('shows the sign-in tab, and Google as not available yet', async () => {
    const { container } = await renderSignIn()

    expect(screen.getByRole('tab', { name: signInCopy.tabs.signIn })).toHaveAttribute(
      'aria-selected',
      'true',
    )
    expect(screen.getByRole('tabpanel')).toContainElement(screen.getByLabelText(fields.email))
    expect(screen.queryByLabelText(fields.name)).not.toBeInTheDocument()
    const google = screen.getByRole('button', { name: signInCopy.google.action })
    expect(google).toBeDisabled()
    expect(google).toHaveAccessibleDescription(signInCopy.google.unavailable)
    expect(await axe(container)).toHaveNoViolations()
  })

  it('validates the fields before sending and focuses the first invalid one', async () => {
    const { container } = await renderSignIn()

    await userEvent.click(submitButton())

    expect(screen.getByLabelText(fields.email)).toHaveAccessibleDescription(
      signInCopy.validation.emailRequired,
    )
    expect(screen.getByLabelText(fields.password)).toHaveAccessibleDescription(
      signInCopy.validation.passwordRequired,
    )
    expect(screen.getByLabelText(fields.email)).toHaveFocus()
    await userEvent.type(screen.getByLabelText(fields.email), 'no-es-un-email')
    await userEvent.click(submitButton())
    expect(screen.getByText(signInCopy.validation.emailInvalid)).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('explains wrong credentials', async () => {
    const { container } = await renderSignIn()

    await fillSignIn(mockDevAccount.email, 'otra-clave')

    expect(await screen.findByRole('alert')).toHaveTextContent(
      signInCopy.errors.invalid_credentials,
    )
    expect(await axe(container)).toHaveNoViolations()
  })

  it.each([
    [429, 'rate_limited', signInCopy.errors.rate_limited],
    [400, 'validation_failed', signInCopy.errors.validation],
    [500, 'server_error', signInCopy.errors.default],
  ])('explains a %i response', async (status, code, message) => {
    answerSignIn(status, code)
    await renderSignIn()

    await fillSignIn(mockDevAccount.email, mockDevAccount.password)

    expect(await screen.findByRole('alert')).toHaveTextContent(message)
  })

  it('signs in and goes back to the page where the sign-in started', async () => {
    const { router } = await renderSignIn(returnToAccount)

    await fillSignIn(mockDevAccount.email, mockDevAccount.password)

    expect(await screen.findByRole('heading', { level: 1, name: accountCopy.title })).toBeVisible()
    expect(router.state.location.pathname).toBe(paths.account)
  })

  it('creates an account from the keyboard-selected tab', async () => {
    let body: unknown
    server.use(
      http.post('/api/dev-auth/sign-up', async ({ request }) => {
        body = await request.json()
        return HttpResponse.json(
          { content: { accessToken: 'new', expiresIn: 900 }, metadata: {} },
          { status: 201 },
        )
      }),
    )
    const { router } = await renderSignIn()

    screen.getByRole('tab', { name: signInCopy.tabs.signIn }).focus()
    await userEvent.keyboard('{ArrowRight}')
    expect(screen.getByRole('tab', { name: signInCopy.tabs.signUp })).toHaveFocus()
    await userEvent.type(screen.getByLabelText(fields.name), '  Nueva Socia ')
    await userEvent.type(screen.getByLabelText(fields.email), 'nueva@club.local')
    await userEvent.type(screen.getByLabelText(fields.password), 'una-clave-larga')
    await userEvent.click(submitButton(signInCopy.submit.signUp))

    await waitFor(() => expect(router.state.location.pathname).toBe(paths.home))
    expect(body).toEqual({
      name: 'Nueva Socia',
      email: 'nueva@club.local',
      password: 'una-clave-larga',
    })
  })

  it('asks for a longer password and explains a taken email when creating an account', async () => {
    const { container } = await renderSignIn()
    await userEvent.click(screen.getByRole('tab', { name: signInCopy.tabs.signUp }))
    await userEvent.type(screen.getByLabelText(fields.name), 'Socia')
    await userEvent.type(screen.getByLabelText(fields.email), mockDevAccount.email)
    await userEvent.type(screen.getByLabelText(fields.password), 'corta')

    await userEvent.click(submitButton(signInCopy.submit.signUp))
    expect(screen.getByText(signInCopy.validation.passwordLength)).toBeVisible()
    expect(screen.getByLabelText(fields.password)).toHaveFocus()
    await userEvent.type(screen.getByLabelText(fields.password), '-pero-ahora-larga')
    await userEvent.click(submitButton(signInCopy.submit.signUp))

    expect(await screen.findByRole('alert')).toHaveTextContent(signInCopy.errors.email_taken)
    expect(await axe(container)).toHaveNoViolations()
  })

  it('sends a signed-in member back at once', async () => {
    signInLocallyAs()

    const { router } = renderApp(returnToAccount, { config: localConfig })

    await waitFor(() => expect(router.state.location.pathname).toBe(paths.account))
  })
})

describe('SignInPage (Auth0)', () => {
  it('starts the Universal Login sign-in with the page to return to', async () => {
    renderApp(returnToAccount)

    await waitFor(() =>
      expect(auth0Mock.loginWithRedirect).toHaveBeenCalledWith(
        expect.objectContaining({ appState: { returnTo: paths.account } }),
      ),
    )
  })
})
