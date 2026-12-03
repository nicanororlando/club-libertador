import type { Page } from '@playwright/test'

import { credentialCopy as copy } from '@/data/es-AR/credential'
import { discoveryCopy } from '@/data/es-AR/discovery'
import { sessionCopy } from '@/data/es-AR/session'
import { paths } from '@/data/paths'
import { mockMe, mockSubscriber } from '@/mocks/data'
import type { MeResponse } from '@/services/api-types'

import { expect, test } from './fixtures'
import { mockAuth0, mockCredentialApi, mockDiscoveryApi } from './mocks'

async function signInAtHome(page: Page, me: MeResponse) {
  await mockDiscoveryApi(page)
  await mockAuth0(page, me)
  await page.goto(paths.home)
  await page.getByRole('banner').getByRole('button', { name: sessionCopy.signIn }).click()
}

test.describe('live credential', () => {
  test('opens from the member home and renews the QR and the words every 25 seconds', async ({
    page,
    makeAxeBuilder,
  }) => {
    await page.clock.install()
    const calls = await mockCredentialApi(page)
    await signInAtHome(page, mockSubscriber)
    await expect(
      page.getByRole('heading', { level: 2, name: discoveryCopy.feed.title }),
    ).toBeVisible()

    await page.getByRole('link', { name: copy.shortcut.action }).click()

    await expect(page).toHaveURL(paths.credential)
    const qr = page.getByRole('img', { name: copy.qrLabel('manzana dorada') })
    await expect(qr).toBeVisible()
    await expect(page.getByText('manzana dorada', { exact: true })).toBeVisible()
    expect((await qr.boundingBox())?.width).toBeGreaterThanOrEqual(260)
    // Full screen: none of the site's chrome.
    await expect(page.getByRole('banner')).toHaveCount(0)
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    await page.clock.fastForward(25_000)

    await expect(page.getByText('tren veloz', { exact: true })).toBeVisible()
    await expect(page.getByRole('img', { name: copy.qrLabel('tren veloz') })).toBeVisible()
    expect(calls.issued).toBe(2)

    await page.getByRole('link', { name: copy.close }).click()
    await expect(page).toHaveURL(paths.home)
  })

  test('tells members without an active membership where to get one', async ({
    page,
    makeAxeBuilder,
  }) => {
    const calls = await mockCredentialApi(page)
    await mockAuth0(page, mockMe)
    // The Auth0 mock restores the session, so the page opens signed in.
    await page.goto(paths.credential)

    await expect(page.getByRole('heading', { name: copy.notEntitled.title })).toBeVisible()
    await expect(page.getByRole('link', { name: copy.notEntitled.action })).toHaveAttribute(
      'href',
      paths.membership,
    )
    expect(calls.issued).toBe(0)
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
  })

  test.describe('when the credential cannot be issued', () => {
    test.use({ allowedConsoleErrors: [/status of 503/] })

    test('explains the failure with a retry', async ({ page, makeAxeBuilder }) => {
      await mockCredentialApi(page, 503)
      await signInAtHome(page, mockSubscriber)
      await page.getByRole('link', { name: copy.shortcut.action }).click()

      await expect(page.getByRole('alert')).toContainText(copy.error.title)
      await expect(page.getByRole('button', { name: copy.error.retry })).toBeVisible()
      expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    })
  })
})
