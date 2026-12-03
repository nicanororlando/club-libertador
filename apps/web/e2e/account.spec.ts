import { accountCopy, accountDeletedCopy } from '@/data/es-AR/account'
import { footer } from '@/data/es-AR/footer'
import { privacy, terms } from '@/data/es-AR/legal'
import { paths } from '@/data/paths'
import { mockExport } from '@/mocks/data'

import { expect, test } from './fixtures'
import { mockAuth0, mockPlans } from './mocks'

const dialogCopy = accountCopy.delete.dialog

test.describe('legal pages', () => {
  for (const [path, content] of [
    [paths.terms, terms],
    [paths.privacy, privacy],
  ] as const) {
    test(`renders ${path} from the footer`, async ({ page, makeAxeBuilder }) => {
      await mockPlans(page)
      await page.goto('/')
      const link = footer.links.find((item) => item.to === path)

      await page.getByRole('contentinfo').getByRole('link', { name: link?.label }).click()

      await expect(page).toHaveURL(path)
      await expect(page.getByRole('heading', { level: 1, name: content.title })).toBeVisible()
      expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    })
  }
})

test.describe('account', () => {
  test.beforeEach(async ({ page }) => {
    await mockAuth0(page)
    await page.goto(paths.account)
    await expect(page.getByRole('heading', { level: 1, name: accountCopy.title })).toBeVisible()
  })

  test('downloads the personal data', async ({ page, makeAxeBuilder }) => {
    await page.route('**/api/v1/users/me/export', (route) =>
      route.fulfill({
        json: mockExport,
        headers: { 'Content-Disposition': 'attachment; filename="club-libertador-datos.json"' },
      }),
    )
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])

    const download = page.waitForEvent('download')
    await page.getByRole('button', { name: accountCopy.export.action }).click()

    expect((await download).suggestedFilename()).toBe('club-libertador-datos.json')
    await expect(page.getByText(accountCopy.export.done)).toBeVisible()
  })

  test('deletes the account after the typed confirmation', async ({ page, makeAxeBuilder }) => {
    let body: unknown
    await page.route('**/api/v1/users/me', (route) => {
      if (route.request().method() !== 'DELETE') return route.fallback()
      body = route.request().postDataJSON()
      return route.fulfill({ status: 202 })
    })

    await page.getByRole('button', { name: accountCopy.delete.action }).click()
    const dialog = page.getByRole('dialog', { name: dialogCopy.title })
    await expect(dialog).toBeVisible()
    await expect(dialog.getByRole('button', { name: dialogCopy.cancel })).toBeFocused()
    expect((await makeAxeBuilder().analyze()).violations).toEqual([])
    await dialog.getByLabel(dialogCopy.confirmLabel).fill('ELIMINAR')
    await dialog.getByRole('button', { name: dialogCopy.submit }).click()

    await expect(
      page.getByRole('heading', { level: 1, name: accountDeletedCopy.title }),
    ).toBeVisible()
    await expect(page).toHaveURL(paths.accountDeleted)
    expect(body).toEqual({ confirm: 'ELIMINAR' })
  })

  test('closes the delete dialog with Escape', async ({ page }) => {
    await page.getByRole('button', { name: accountCopy.delete.action }).click()
    const dialog = page.getByRole('dialog', { name: dialogCopy.title })
    await expect(dialog).toBeVisible()

    await page.keyboard.press('Escape')

    await expect(dialog).toBeHidden()
    await expect(page.getByRole('button', { name: accountCopy.delete.action })).toBeFocused()
  })
})
