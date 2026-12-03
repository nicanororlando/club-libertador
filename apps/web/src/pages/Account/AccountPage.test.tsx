import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { axe } from 'vitest-axe'

import { accountCopy } from '@/data/es-AR/account'
import { paths } from '@/data/paths'
import { server } from '@/mocks/server'
import { auth0Mock } from '@/test/auth0Mock'
import { renderApp, signInAs } from '@/test/renderApp'

const dialogCopy = accountCopy.delete.dialog

async function renderAccount() {
  const me = signInAs()
  const view = renderApp(paths.account)
  await screen.findByRole('heading', { level: 1, name: accountCopy.title })
  return { me, ...view }
}

async function openDeleteDialog() {
  await userEvent.click(screen.getByRole('button', { name: accountCopy.delete.action }))
  return screen.getByRole('dialog', { name: dialogCopy.title })
}

describe('AccountPage', () => {
  it('shows the name and email read-only', async () => {
    const { me, container } = await renderAccount()

    expect(screen.getByText(me.displayName, { selector: 'dd' })).toBeVisible()
    expect(screen.getByText(me.email)).toBeVisible()
    expect(screen.queryByRole('textbox')).not.toBeInTheDocument()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('downloads the personal data as a JSON file', async () => {
    let downloaded = ''
    const click = HTMLAnchorElement.prototype.click
    HTMLAnchorElement.prototype.click = function captureDownload(this: HTMLAnchorElement) {
      downloaded = this.download
    }
    await renderAccount()

    await userEvent.click(screen.getByRole('button', { name: accountCopy.export.action }))

    expect(await screen.findByText(accountCopy.export.done)).toBeVisible()
    expect(downloaded).toBe('club-libertador-datos.json')
    HTMLAnchorElement.prototype.click = click
  })

  it('explains a rate-limited export', async () => {
    server.use(
      http.get('/api/v1/users/me/export', () =>
        HttpResponse.json(
          { errors: [{ code: 'rate_limited', description: 'x' }] },
          { status: 429 },
        ),
      ),
    )
    const { container } = await renderAccount()

    await userEvent.click(screen.getByRole('button', { name: accountCopy.export.action }))

    expect(await screen.findByRole('alert')).toHaveTextContent(
      accountCopy.export.errors.rate_limited,
    )
    expect(await axe(container)).toHaveNoViolations()
  })

  it('opens the delete dialog with the consequences and focus on Cancel', async () => {
    await renderAccount()

    const dialog = await openDeleteDialog()

    expect(dialog).toHaveAttribute('open')
    for (const consequence of dialogCopy.consequences) {
      expect(screen.getByText(consequence)).toBeVisible()
    }
    expect(screen.getByRole('button', { name: dialogCopy.cancel })).toHaveFocus()
    expect(await axe(document.body)).toHaveNoViolations()
  })

  it('requires typing ELIMINAR before deleting', async () => {
    let deletions = 0
    server.use(
      http.delete('/api/v1/users/me', () => {
        deletions += 1
        return new HttpResponse(null, { status: 202 })
      }),
    )
    await renderAccount()
    await openDeleteDialog()

    await userEvent.type(screen.getByLabelText(dialogCopy.confirmLabel), 'eliminar')
    await userEvent.click(screen.getByRole('button', { name: dialogCopy.submit }))

    expect(screen.getByText(dialogCopy.mismatch)).toBeVisible()
    expect(screen.getByLabelText(dialogCopy.confirmLabel)).toHaveAttribute('aria-invalid', 'true')
    expect(deletions).toBe(0)
    expect(await axe(document.body)).toHaveNoViolations()
  })

  it('deletes the account, signs out and goes to the farewell page', async () => {
    let body: unknown
    server.use(
      http.delete('/api/v1/users/me', async ({ request }) => {
        body = await request.json()
        return new HttpResponse(null, { status: 202 })
      }),
    )
    await renderAccount()
    await openDeleteDialog()

    await userEvent.type(screen.getByLabelText(dialogCopy.confirmLabel), 'ELIMINAR')
    await userEvent.click(screen.getByRole('button', { name: dialogCopy.submit }))

    await expect.poll(() => auth0Mock.logout.mock.calls.length).toBe(1)
    expect(body).toEqual({ confirm: 'ELIMINAR' })
    expect(auth0Mock.logout).toHaveBeenCalledWith({
      logoutParams: { returnTo: `${window.location.origin}${paths.accountDeleted}` },
    })
  })

  it.each([
    [409, 'deletion_in_progress', dialogCopy.errors.deletion_in_progress],
    [400, 'confirmation_required', dialogCopy.mismatch],
  ])('explains a %i %s answer', async (status, code, message) => {
    server.use(
      http.delete('/api/v1/users/me', () =>
        HttpResponse.json({ errors: [{ code, description: 'x' }] }, { status }),
      ),
    )
    await renderAccount()
    await openDeleteDialog()

    await userEvent.type(screen.getByLabelText(dialogCopy.confirmLabel), 'ELIMINAR')
    await userEvent.click(screen.getByRole('button', { name: dialogCopy.submit }))

    expect(await screen.findByRole('alert')).toHaveTextContent(message)
    expect(auth0Mock.logout).not.toHaveBeenCalled()
  })

  it('closes the dialog with Cancel and clears the confirmation', async () => {
    await renderAccount()
    const dialog = await openDeleteDialog()
    await userEvent.type(screen.getByLabelText(dialogCopy.confirmLabel), 'ELIM')

    await userEvent.click(screen.getByRole('button', { name: dialogCopy.cancel }))

    expect(dialog).not.toHaveAttribute('open')
    await openDeleteDialog()
    expect(screen.getByLabelText(dialogCopy.confirmLabel)).toHaveValue('')
  })
})
