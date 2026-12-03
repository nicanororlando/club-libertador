import { accountCopy } from '@/data/es-AR/account'
import { sessionCopy } from '@/data/es-AR/session'
import { signInCopy } from '@/data/es-AR/signIn'
import { paths, signInPath } from '@/data/paths'
import { mockDevAccount, mockMe } from '@/mocks/data'

import { expect, test } from './fixtures'
import { mockLocalIdentity, mockPlans } from './mocks'

// The local identity provider (DEC-010): every page load without a session gets a 401 from
// /api/dev-auth/session, which the browser logs.
// (A single pattern: Playwright reads a two-item array option as [value, fixture options].)
test.use({ allowedConsoleErrors: [/status of (401|409)/] })

test.describe('local sign-in', () => {
  test.beforeEach(async ({ page }) => {
    await mockPlans(page)
    await mockLocalIdentity(page)
  })

  test('goes from a protected page to /ingresar and back once signed in, then signs out', async ({
    page,
    makeAxeBuilder,
  }) => {
    await page.goto(paths.account)

    await expect(page).toHaveURL(signInPath(paths.account))
    await expect(page.getByRole('heading', { level: 1, name: signInCopy.title })).toBeVisible()
    const google = page.getByRole('button', { name: signInCopy.google.action })
    await expect(google).toBeDisabled()
    await expect(page.getByText(signInCopy.google.unavailable)).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    const form = page.getByRole('tabpanel')
    await form.getByLabel(signInCopy.fields.email).fill(mockDevAccount.email)
    await form.getByLabel(signInCopy.fields.password).fill(mockDevAccount.password)
    await form.getByRole('button', { name: signInCopy.submit.signIn }).click()

    await expect(page.getByRole('heading', { level: 1, name: accountCopy.title })).toBeVisible()
    await expect(page).toHaveURL(paths.account)
    await page.getByRole('button', { name: new RegExp(mockMe.displayName) }).click()
    await page.getByRole('button', { name: sessionCopy.signOut }).click()

    await expect(page).toHaveURL(paths.home)
    await expect(
      page.getByRole('banner').getByRole('button', { name: sessionCopy.signIn }),
    ).toBeVisible()
  })

  test('explains wrong credentials', async ({ page, makeAxeBuilder }) => {
    await page.goto(paths.signIn)
    const form = page.getByRole('tabpanel')

    await form.getByLabel(signInCopy.fields.email).fill(mockDevAccount.email)
    await form.getByLabel(signInCopy.fields.password).fill('otra-clave')
    await form.getByRole('button', { name: signInCopy.submit.signIn }).click()

    await expect(form.getByRole('alert')).toHaveText(signInCopy.errors.invalid_credentials)
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
  })

  test('validates the account form and explains a taken email', async ({
    page,
    makeAxeBuilder,
  }) => {
    await page.goto(paths.signIn)
    await page.getByRole('tab', { name: signInCopy.tabs.signIn }).focus()
    await page.keyboard.press('ArrowRight')
    await expect(page.getByRole('tab', { name: signInCopy.tabs.signUp })).toBeFocused()
    const form = page.getByRole('tabpanel')

    await form.getByRole('button', { name: signInCopy.submit.signUp }).click()
    await expect(form.getByLabel(signInCopy.fields.name)).toBeFocused()
    await expect(form.getByText(signInCopy.validation.nameRequired)).toBeVisible()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    await form.getByLabel(signInCopy.fields.name).fill('Socia Nueva')
    await form.getByLabel(signInCopy.fields.email).fill(mockDevAccount.email)
    await form.getByLabel(signInCopy.fields.password).fill('una-clave-larga')
    await form.getByRole('button', { name: signInCopy.submit.signUp }).click()

    await expect(form.getByRole('alert')).toHaveText(signInCopy.errors.email_taken)
  })
})
