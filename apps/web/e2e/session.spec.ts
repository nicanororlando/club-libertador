import { sessionCopy } from '@/data/es-AR/session'
import { uiLabels } from '@/data/es-AR/uiLabels'
import { welcomeCopy } from '@/data/es-AR/welcome'
import { paths } from '@/data/paths'
import { mockMe } from '@/mocks/data'

import { expect, test } from './fixtures'
import { auth0Domain, mockAuth0, mockConfig, mockPlans, signInConfig } from './mocks'

test.describe('sign-in', () => {
  test.beforeEach(async ({ page }) => {
    await mockPlans(page)
  })

  test('explains that sign-in is not configured in this environment', async ({ page }) => {
    await page.goto('/')

    await page.getByRole('banner').getByRole('button', { name: sessionCopy.signIn }).click()

    await expect(page.getByText(sessionCopy.notices.signInUnavailable)).toBeVisible()
    await expect(page).toHaveURL('/')
  })

  test('redirects to Auth0 Universal Login in Spanish', async ({ page }) => {
    await mockConfig(page, signInConfig)
    await page.route(`https://${auth0Domain}/authorize?**`, (route) =>
      route.fulfill({ contentType: 'text/html', body: '<title>Auth0</title><h1>Auth0</h1>' }),
    )
    await page.goto('/')

    await page.getByRole('banner').getByRole('button', { name: sessionCopy.signIn }).click()

    await expect(page).toHaveURL(new RegExp(`^https://${auth0Domain}/authorize`))
    const params = new URL(page.url()).searchParams
    expect(params.get('client_id')).toBe(signInConfig.auth0ClientId)
    expect(params.get('audience')).toBe(signInConfig.auth0Audience)
    expect(params.get('ui_locales')).toBe('es')
    expect(params.get('redirect_uri')).toBe('http://localhost:4173/callback')
    expect(params.get('code_challenge_method')).toBe('S256')
  })

  test('signs a member in and out', async ({ page, makeAxeBuilder }) => {
    await mockAuth0(page)
    await page.goto('/')

    await page.getByRole('banner').getByRole('button', { name: sessionCopy.signIn }).click()

    const greeting = `${welcomeCopy.hello(mockMe.displayName)} ${welcomeCopy.title}`
    await expect(page.getByRole('heading', { level: 1, name: greeting })).toBeVisible()
    await expect(page).toHaveURL('/')
    const profile = page.getByRole('button', { name: new RegExp(mockMe.displayName) })
    await profile.click()
    const signOut = page.getByRole('button', { name: sessionCopy.signOut })
    await expect(signOut).toBeVisible()
    await expect(profile).toHaveAttribute('aria-expanded', 'true')
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await signOut.click()

    await expect(
      page.getByRole('banner').getByRole('button', { name: sessionCopy.signIn }),
    ).toBeVisible()
  })

  test('shows members their navigation', async ({ page, isMobile }) => {
    await mockAuth0(page)
    await page.goto(paths.account)

    await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
    const navigation = page.getByRole('navigation', {
      name: isMobile ? uiLabels.mobileNavigation : uiLabels.primaryNavigation,
    })
    await expect(navigation.getByRole('link')).toHaveText(['Inicio'])
  })

  test('asks members with an unverified email to verify it', async ({ page, makeAxeBuilder }) => {
    await mockAuth0(page, { ...mockMe, emailVerified: false })
    await page.route('**/api/v1/users/me/verification-email', (route) =>
      route.fulfill({ status: 202 }),
    )
    await page.goto(paths.verifyEmail)

    await expect(
      page.getByRole('heading', { level: 1, name: sessionCopy.verifyEmail.title }),
    ).toBeVisible()
    await page.getByRole('button', { name: sessionCopy.verifyEmail.resend }).click()

    await expect(page.getByText(sessionCopy.verifyEmail.resent)).toBeVisible()
    await expect(
      page.getByRole('button', { name: sessionCopy.verifyEmail.resendIn(60) }),
    ).toBeDisabled()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
  })
})
