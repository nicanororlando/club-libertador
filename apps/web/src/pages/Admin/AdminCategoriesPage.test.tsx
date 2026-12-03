import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeAll, describe, expect, it, vi } from 'vitest'
import { axe } from 'vitest-axe'

import { adminCategoriesCopy as copy } from '@/data/es-AR/adminCategories'
import { adminCopy } from '@/data/es-AR/admin'
import { paths } from '@/data/paths'
import { mockCategories } from '@/mocks/data'
import { server } from '@/mocks/server'
import { renderApp, signInAs } from '@/test/renderApp'

// The admin chunks are large; loading them up front keeps the first test within the find timeout.
beforeAll(async () => {
  await Promise.all([import('./AdminLayout'), import('./AdminCategoriesPage')])
})

function apiError(status: number, code: string) {
  return HttpResponse.json({ errors: [{ code, description: code }] }, { status })
}

interface Write {
  method: string
  path: string
  body: unknown
}

// Records every create, update and delete; the handlers in src/mocks answer them.
function recordWrites(): Write[] {
  const writes: Write[] = []
  server.events.on('request:start', async ({ request }) => {
    const url = new URL(request.url)
    if (!url.pathname.startsWith('/api/v1/admin/categories')) return
    const text = await request.clone().text()
    writes.push({
      method: request.method,
      path: url.pathname,
      body: text ? JSON.parse(text) : undefined,
    })
  })
  return writes
}

async function renderCategories() {
  signInAs({ isAdmin: true, id: 'mem_02', displayName: 'Admin Club' })
  const view = renderApp(paths.adminCategories)
  await screen.findByRole('rowheader', { name: 'Supermercados' })
  return view
}

async function openCreateDialog() {
  await userEvent.click(screen.getByRole('button', { name: copy.create }))
  return screen.findByRole('dialog', { name: copy.createDialog.title })
}

async function openDeleteDialog(name: string) {
  await userEvent.click(screen.getByRole('button', { name: copy.actions.delete(name) }))
  return screen.findByRole('dialog', { name: copy.deleteDialog.title(name) })
}

describe('admin categories page', () => {
  it('lists the categories in order, revalidating the cached list', async () => {
    const fetchSpy = vi.spyOn(globalThis, 'fetch')
    const { container } = await renderCategories()

    const table = screen.getByRole('table', { name: copy.table.caption })
    expect(
      within(table)
        .getAllByRole('rowheader')
        .map((cell) => cell.textContent),
    ).toEqual(mockCategories.map((category) => category.name))
    expect(
      screen.getByRole('button', { name: copy.actions.moveUp('Supermercados') }),
    ).toBeDisabled()
    expect(screen.getByRole('button', { name: copy.actions.moveDown('Salud') })).toBeDisabled()
    const navigation = screen.getByRole('navigation', { name: adminCopy.navigation.label })
    expect(within(navigation).getByRole('link', { name: copy.title })).toHaveAttribute(
      'aria-current',
      'page',
    )
    expect(
      fetchSpy.mock.calls
        .filter(([path]) => path === '/api/v1/categories')
        .map(([, i]) => i?.cache),
    ).toEqual(['no-cache'])
    expect(await axe(container)).toHaveNoViolations()
  })

  it('creates a category after checking the name', async () => {
    const writes = recordWrites()
    await renderCategories()

    const dialog = await openCreateDialog()
    expect(within(dialog).getByRole('button', { name: copy.form.cancel })).toHaveFocus()
    expect(within(dialog).getByRole('spinbutton', { name: copy.form.sortOrder })).toHaveValue(50)
    const name = within(dialog).getByRole('textbox', { name: copy.form.name })
    await userEvent.type(name, ' M ')
    await userEvent.click(within(dialog).getByRole('button', { name: copy.createDialog.submit }))
    expect(within(dialog).getByText(copy.form.nameInvalid)).toBeVisible()
    expect(await axe(document.body)).toHaveNoViolations()

    await userEvent.clear(name)
    await userEvent.type(name, ' Mascotas ')
    await userEvent.click(within(dialog).getByRole('button', { name: copy.createDialog.submit }))

    expect(await screen.findByText(copy.createDialog.done('Mascotas'))).toBeVisible()
    expect(dialog).not.toHaveAttribute('open')
    expect(writes).toEqual([
      {
        method: 'POST',
        path: '/api/v1/admin/categories',
        body: { name: 'Mascotas', sortOrder: 50 },
      },
    ])
  })

  it('rejects an order out of range', async () => {
    const writes = recordWrites()
    await renderCategories()
    const dialog = await openCreateDialog()
    await userEvent.type(within(dialog).getByRole('textbox', { name: copy.form.name }), 'Mascotas')
    const sortOrder = within(dialog).getByRole('spinbutton', { name: copy.form.sortOrder })
    await userEvent.clear(sortOrder)
    await userEvent.type(sortOrder, '1000')

    await userEvent.click(within(dialog).getByRole('button', { name: copy.createDialog.submit }))

    expect(within(dialog).getByText(copy.form.sortOrderInvalid)).toBeVisible()
    expect(writes).toEqual([])
  })

  it('explains a name that is already taken', async () => {
    server.use(http.post('/api/v1/admin/categories', () => apiError(409, 'category_name_taken')))
    await renderCategories()
    const dialog = await openCreateDialog()
    await userEvent.type(within(dialog).getByRole('textbox', { name: copy.form.name }), 'salud')

    await userEvent.click(within(dialog).getByRole('button', { name: copy.createDialog.submit }))

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(
      copy.errors.category_name_taken,
    )
    expect(dialog).toHaveAttribute('open')
  })

  it('renames a category, keeping its order', async () => {
    const writes = recordWrites()
    await renderCategories()

    await userEvent.click(screen.getByRole('button', { name: copy.actions.edit('Salud') }))
    const dialog = await screen.findByRole('dialog', { name: copy.editDialog.title('Salud') })
    const name = within(dialog).getByRole('textbox', { name: copy.form.name })
    expect(name).toHaveValue('Salud')
    await userEvent.clear(name)
    await userEvent.type(name, 'Salud y bienestar')
    await userEvent.click(within(dialog).getByRole('button', { name: copy.editDialog.submit }))

    expect(await screen.findByText(copy.editDialog.done('Salud y bienestar'))).toBeVisible()
    expect(writes).toEqual([
      {
        method: 'PUT',
        path: '/api/v1/admin/categories/cat_04',
        body: { name: 'Salud y bienestar', sortOrder: 40 },
      },
    ])
  })

  it('moves a category up by swapping its order with the one above', async () => {
    const writes = recordWrites()
    await renderCategories()

    await userEvent.click(screen.getByRole('button', { name: copy.actions.moveUp('Restaurantes') }))

    expect(await screen.findByText(copy.actions.moved('Restaurantes'))).toBeVisible()
    expect(writes).toEqual([
      {
        method: 'PUT',
        path: '/api/v1/admin/categories/cat_02',
        body: { name: 'Restaurantes', sortOrder: 10 },
      },
      {
        method: 'PUT',
        path: '/api/v1/admin/categories/cat_01',
        body: { name: 'Supermercados', sortOrder: 20 },
      },
    ])
  })

  it('explains a move that collided with another change', async () => {
    server.use(
      http.put('/api/v1/admin/categories/:categoryId', () => apiError(409, 'concurrent_update')),
    )
    const { container } = await renderCategories()

    await userEvent.click(
      screen.getByRole('button', { name: copy.actions.moveDown('Indumentaria') }),
    )

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.errors.concurrent_update)
    expect(await axe(container)).toHaveNoViolations()
  })

  it('deletes a category after confirming', async () => {
    const writes = recordWrites()
    await renderCategories()

    const dialog = await openDeleteDialog('Indumentaria')
    expect(within(dialog).getByRole('button', { name: copy.deleteDialog.cancel })).toHaveFocus()
    await userEvent.click(within(dialog).getByRole('button', { name: copy.deleteDialog.confirm }))

    expect(await screen.findByText(copy.deleteDialog.done('Indumentaria'))).toBeVisible()
    expect(writes).toEqual([
      { method: 'DELETE', path: '/api/v1/admin/categories/cat_03', body: undefined },
    ])
  })

  it('explains that a category used by businesses cannot be deleted', async () => {
    server.use(
      http.delete('/api/v1/admin/categories/:categoryId', () => apiError(409, 'category_in_use')),
    )
    await renderCategories()

    const dialog = await openDeleteDialog('Supermercados')
    await userEvent.click(within(dialog).getByRole('button', { name: copy.deleteDialog.confirm }))

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(copy.errors.category_in_use)
    expect(dialog).toHaveAttribute('open')
    expect(await axe(document.body)).toHaveNoViolations()
  })

  it('shows an error with a retry when the list fails', async () => {
    let failing = true
    server.use(
      http.get('/api/v1/categories', () => (failing ? apiError(500, 'server_error') : undefined)),
    )
    signInAs({ isAdmin: true })
    renderApp(paths.adminCategories)

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.table.error)
    failing = false
    await userEvent.click(screen.getByRole('button', { name: copy.table.retry }))

    await waitFor(() => expect(screen.getAllByRole('rowheader')).toHaveLength(4))
  })
})
