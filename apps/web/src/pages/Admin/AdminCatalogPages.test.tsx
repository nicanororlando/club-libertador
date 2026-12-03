import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { axe } from 'vitest-axe'

import { adminCopy } from '@/data/es-AR/admin'
import { adminCatalogCopy } from '@/data/es-AR/adminCatalog'
import { promotionCopy, redemptionLimitLabels } from '@/data/es-AR/promotion'
import { paths } from '@/data/paths'
import { clock } from '@/lib/clock'
import { cropToBlob, imageSize } from '@/lib/cropImage'
import { formatDate, formatDateTime } from '@/lib/format'
import {
  mockAdminBusinesses,
  mockAdminPromotions,
  mockCatalogStats,
  mockMemberStats,
} from '@/mocks/data'
import { server } from '@/mocks/server'
import { renderApp, signInAs } from '@/test/renderApp'

// jsdom can't decode or draw images (see BusinessPromotionPage.test.tsx).
vi.mock('@/lib/cropImage', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/lib/cropImage')>()),
  imageSize: vi.fn<typeof imageSize>(),
  cropToBlob: vi.fn<typeof cropToBlob>(),
}))

vi.mock('react-easy-crop', () => import('@/test/cropperStub'))

const copy = adminCatalogCopy
const form = promotionCopy.form
const [shop, bakery, suspended] = mockAdminBusinesses as [
  (typeof mockAdminBusinesses)[number],
  (typeof mockAdminBusinesses)[number],
  (typeof mockAdminBusinesses)[number],
]

function apiError(status: number, code: string) {
  return HttpResponse.json({ errors: [{ code, description: code }] }, { status })
}

// Records the query string of every request to `pathname`.
function recordQueries(pathname: string): URLSearchParams[] {
  const queries: URLSearchParams[] = []
  server.events.on('request:start', ({ request }) => {
    const url = new URL(request.url)
    if (url.pathname === pathname) queries.push(url.searchParams)
  })
  return queries
}

function renderAdmin(path: string) {
  signInAs({ isAdmin: true, id: 'mem_02', displayName: 'Admin Club' })
  return renderApp(path)
}

async function renderBusinesses() {
  const view = renderAdmin(paths.adminBusinesses)
  await screen.findByRole('rowheader', { name: bakery.name })
  return view
}

async function openBusiness(name: string) {
  await userEvent.click(screen.getByRole('button', { name }))
  const drawer = screen.getByRole('dialog', { name })
  await within(drawer).findByRole('heading', { name: copy.businessDrawer.moderation })
  return drawer
}

async function renderPromotions() {
  const view = renderAdmin(paths.adminPromotions)
  await screen.findByRole('rowheader', { name: mockAdminPromotions[0]!.title })
  return view
}

beforeEach(() => {
  vi.spyOn(clock, 'now').mockReturnValue(Date.parse('2026-12-02T15:00:00.000Z'))
  vi.mocked(imageSize).mockResolvedValue({ width: 1600, height: 1200 })
  vi.mocked(cropToBlob).mockResolvedValue(new Blob(['cropped'], { type: 'image/jpeg' }))
})

describe('admin dashboard catalog card', () => {
  it('shows the catalog stats next to the member stats', async () => {
    const { container } = renderAdmin(paths.admin)

    const card = (await screen.findByRole('heading', { name: copy.stats.title })).closest(
      'article',
    )!
    expect(await within(card).findByText(String(mockCatalogStats.visiblePromotions))).toBeVisible()
    expect(within(card).getByText(copy.stats.suspendedBusinesses)).toBeVisible()
    const navigation = screen.getByRole('navigation', { name: adminCopy.navigation.label })
    expect(within(navigation).getByRole('link', { name: 'Comercios' })).toHaveAttribute(
      'href',
      paths.adminBusinesses,
    )
    expect(within(navigation).getByRole('link', { name: 'Promociones' })).toHaveAttribute(
      'href',
      paths.adminPromotions,
    )
    expect(await axe(container)).toHaveNoViolations()
  })

  it('fails on its own and keeps the member stats', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => undefined)
    server.use(http.get('/api/v1/admin/stats/catalog', () => apiError(500, 'server_error')))
    renderAdmin(paths.admin)

    expect(await screen.findByRole('alert')).toHaveTextContent(adminCopy.dashboard.cardError)
    expect(await screen.findByText(String(mockMemberStats.totalMembers))).toBeVisible()
  })
})

describe('admin businesses page', () => {
  it('lists the businesses newest first with their status', async () => {
    const queries = recordQueries('/api/v1/admin/businesses')
    const { container } = await renderBusinesses()

    const table = screen.getByRole('table', { name: copy.businesses.table.caption })
    expect(within(table).getAllByRole('rowheader')).toHaveLength(mockAdminBusinesses.length)
    expect(within(table).getByText(copy.businessStatuses.SUSPENDED)).toBeVisible()
    expect(screen.getByText(copy.businesses.count(3, 3))).toBeVisible()
    expect(queries[0]?.get('sort')).toBe('-createdAt')
    expect(await axe(container)).toHaveNoViolations()
  })

  it('searches by name, filters by status and sorts by name on the server', async () => {
    const queries = recordQueries('/api/v1/admin/businesses')
    await renderBusinesses()

    await userEvent.type(
      screen.getByRole('searchbox', { name: copy.businesses.searchLabel }),
      'ferre',
    )
    await waitFor(() => expect(screen.getAllByRole('rowheader')).toHaveLength(1))
    expect(queries.at(-1)?.get('q')).toBe('ferre')

    await userEvent.selectOptions(
      screen.getByRole('combobox', { name: copy.businesses.statusLabel }),
      copy.businessStatuses.ACTIVE,
    )
    expect(await screen.findByText(copy.businesses.table.empty)).toBeVisible()
    expect(queries.at(-1)?.get('status')).toBe('ACTIVE')

    await userEvent.click(screen.getByRole('button', { name: copy.businesses.table.name }))
    await waitFor(() => expect(queries.at(-1)?.get('sort')).toBe('name'))
  })

  it('opens a suspended business with its reason and its owner plan', async () => {
    await renderBusinesses()

    const drawer = await openBusiness(suspended.name)

    expect(within(drawer).getByText(suspended.suspendedReason!)).toBeVisible()
    expect(within(drawer).getByText(formatDateTime(suspended.suspendedAt!))).toBeVisible()
    expect(within(drawer).getByText(copy.businessDrawer.ownerPlanNone)).toBeVisible()
    expect(within(drawer).getByLabelText(/Nombre del comercio/)).toHaveValue(suspended.name)
    expect(await axe(document.body)).toHaveNoViolations()
  })

  it('shows the owner plan of a visible business', async () => {
    await renderBusinesses()

    let drawer = await openBusiness(shop.name)
    expect(within(drawer).getByText(copy.businessDrawer.ownerPlanRunning)).toBeVisible()
    await userEvent.click(within(drawer).getByRole('button', { name: copy.businessDrawer.close }))

    drawer = await openBusiness(bakery.name)
    expect(
      within(drawer).getByText(
        copy.businessDrawer.ownerPlanUntil(formatDate(bakery.ownerBusinessPlanUntil!)),
      ),
    ).toBeVisible()
  })

  it('suspends a business with a required reason', async () => {
    let body: unknown
    let current = bakery
    server.use(
      http.get('/api/v1/admin/businesses/:businessId', () =>
        HttpResponse.json({ content: current, metadata: {} }),
      ),
      http.post('/api/v1/admin/businesses/:businessId/suspend', async ({ request }) => {
        body = await request.json()
        current = { ...bakery, status: 'SUSPENDED', visible: false, suspendedReason: 'Fraude' }
        return HttpResponse.json({ content: current, metadata: {} })
      }),
    )
    await renderBusinesses()
    const drawer = await openBusiness(bakery.name)

    await userEvent.click(within(drawer).getByRole('button', { name: copy.businessDrawer.suspend }))
    const dialog = screen.getByRole('dialog', { name: copy.suspendDialog.title(bakery.name) })
    expect(await axe(document.body)).toHaveNoViolations()
    await userEvent.click(within(dialog).getByRole('button', { name: copy.suspendDialog.confirm }))
    expect(within(dialog).getByText(copy.suspendDialog.reasonInvalid)).toBeVisible()
    expect(within(dialog).getByLabelText(/Motivo/)).toHaveFocus()
    expect(body).toBeUndefined()

    await userEvent.type(within(dialog).getByLabelText(/Motivo/), '  Fraude  ')
    await userEvent.click(within(dialog).getByRole('button', { name: copy.suspendDialog.confirm }))

    expect(await within(drawer).findByText(copy.suspendDialog.done)).toBeVisible()
    expect(body).toEqual({ reason: 'Fraude' })
    expect(dialog).not.toHaveAttribute('open')
    expect(within(drawer).getByText('Fraude')).toBeVisible()
    expect(within(drawer).getByRole('button', { name: copy.businessDrawer.activate })).toBeVisible()
  })

  it('explains a business that was already suspended', async () => {
    server.use(
      http.post('/api/v1/admin/businesses/:businessId/suspend', () =>
        apiError(409, 'business_already_suspended'),
      ),
    )
    await renderBusinesses()
    const drawer = await openBusiness(bakery.name)
    await userEvent.click(within(drawer).getByRole('button', { name: copy.businessDrawer.suspend }))
    const dialog = screen.getByRole('dialog', { name: copy.suspendDialog.title(bakery.name) })

    await userEvent.type(within(dialog).getByLabelText(/Motivo/), 'Fraude')
    await userEvent.click(within(dialog).getByRole('button', { name: copy.suspendDialog.confirm }))

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(
      copy.errors.business_already_suspended,
    )
  })

  it('reactivates a suspended business after confirming', async () => {
    let activated = ''
    let current = suspended
    server.use(
      http.get('/api/v1/admin/businesses/:businessId', () =>
        HttpResponse.json({ content: current, metadata: {} }),
      ),
      http.post('/api/v1/admin/businesses/:businessId/activate', ({ params }) => {
        activated = String(params.businessId)
        current = { ...suspended, status: 'ACTIVE', suspendedReason: null, suspendedAt: null }
        return HttpResponse.json({ content: current, metadata: {} })
      }),
    )
    await renderBusinesses()
    const drawer = await openBusiness(suspended.name)

    await userEvent.click(
      within(drawer).getByRole('button', { name: copy.businessDrawer.activate }),
    )
    const dialog = screen.getByRole('dialog', { name: copy.activateDialog.title(suspended.name) })
    expect(within(dialog).getByRole('button', { name: copy.activateDialog.cancel })).toHaveFocus()
    await userEvent.click(within(dialog).getByRole('button', { name: copy.activateDialog.confirm }))

    expect(await within(drawer).findByText(copy.activateDialog.done)).toBeVisible()
    expect(activated).toBe(suspended.id)
    expect(within(drawer).getByRole('button', { name: copy.businessDrawer.suspend })).toBeVisible()
  })

  it('edits the profile of a business', async () => {
    let body: unknown
    server.use(
      http.put('/api/v1/admin/businesses/:businessId', async ({ request }) => {
        body = await request.json()
        return HttpResponse.json({ content: { ...bakery, phone: '343 400-9999' }, metadata: {} })
      }),
    )
    await renderBusinesses()
    const drawer = await openBusiness(bakery.name)

    const phone = within(drawer).getByLabelText(/Teléfono/)
    await userEvent.clear(phone)
    await userEvent.type(phone, '343 400-9999')
    await userEvent.click(within(drawer).getByRole('button', { name: copy.businessDrawer.save }))

    expect(await within(drawer).findByText(copy.businessDrawer.saved)).toBeVisible()
    expect(body).toMatchObject({ name: bakery.name, phone: '343 400-9999' })
  })

  it('explains a concurrent change to the profile in the admin words', async () => {
    server.use(
      http.put('/api/v1/admin/businesses/:businessId', () => apiError(409, 'concurrent_update')),
    )
    await renderBusinesses()
    const drawer = await openBusiness(bakery.name)

    await userEvent.click(within(drawer).getByRole('button', { name: copy.businessDrawer.save }))

    expect(await within(drawer).findByRole('alert')).toHaveTextContent(
      copy.errors.concurrent_update,
    )
  })

  it('explains a business that no longer exists', async () => {
    server.use(
      http.get('/api/v1/admin/businesses/:businessId', () => apiError(404, 'business_not_found')),
    )
    await renderBusinesses()

    await userEvent.click(screen.getByRole('button', { name: bakery.name }))

    expect(await screen.findByText(copy.errors.business_not_found)).toBeVisible()
  })
})

describe('admin promotions page', () => {
  it('lists every promotion with its status and who edited it', async () => {
    const { container } = await renderPromotions()

    const table = screen.getByRole('table', { name: copy.promotions.table.caption })
    expect(within(table).getAllByRole('rowheader')).toHaveLength(mockAdminPromotions.length)
    expect(within(table).getByText(copy.promotions.editedByAdmin)).toBeVisible()
    expect(within(table).getByText(copy.promotionStatuses.ENDED)).toBeVisible()
    const ended = mockAdminPromotions[2]!
    expect(
      screen.queryByRole('button', { name: copy.promotions.edit(ended.title) }),
    ).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: copy.promotions.delete(ended.title) })).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('filters by status and by business', async () => {
    const queries = recordQueries('/api/v1/admin/promotions')
    await renderPromotions()

    await userEvent.selectOptions(
      screen.getByRole('combobox', { name: copy.promotions.statusLabel }),
      copy.promotionStatuses.ENDED,
    )
    await waitFor(() => expect(screen.getAllByRole('rowheader')).toHaveLength(1))
    expect(queries.at(-1)?.get('status')).toBe('ENDED')

    await userEvent.selectOptions(
      screen.getByRole('combobox', { name: copy.promotions.businessFilter }),
      await screen.findByRole('option', { name: shop.name }),
    )
    expect(await screen.findByText(copy.promotions.table.empty)).toBeVisible()
    expect(queries.at(-1)?.get('businessId')).toBe(shop.id)
  })

  it('publishes a promotion for a business with its photo', async () => {
    let created: unknown
    let confirmed = ''
    server.use(
      http.put('/api/v1/admin/promotions/:promotionId/image', ({ params }) => {
        confirmed = String(params.promotionId)
        return HttpResponse.json({ content: { imageUrl: 'https://x.test/a.jpg' }, metadata: {} })
      }),
      http.post('/api/v1/admin/promotions', async ({ request }) => {
        created = await request.json()
        return HttpResponse.json(
          { content: { ...mockAdminPromotions[0], id: 'pro_new' }, metadata: {} },
          { status: 201 },
        )
      }),
    )
    const businessQueries = recordQueries('/api/v1/admin/businesses')
    await renderPromotions()
    await userEvent.click(screen.getByRole('button', { name: copy.promotions.create }))
    const dialog = screen.getByRole('dialog', { name: copy.promotionDialog.createTitle })

    await userEvent.click(
      within(dialog).getByRole('button', { name: copy.promotionDialog.publish }),
    )
    expect(within(dialog).getByText(copy.businessPicker.required)).toBeVisible()
    expect(
      within(dialog).getByRole('combobox', { name: copy.promotionDialog.business }),
    ).toHaveFocus()
    expect(await axe(document.body)).toHaveNoViolations()

    await userEvent.type(
      within(dialog).getByRole('searchbox', { name: copy.businessPicker.search }),
      'pan',
    )
    await waitFor(() => expect(businessQueries.at(-1)?.get('q')).toBe('pan'))
    expect(businessQueries.at(-1)?.get('status')).toBe('ACTIVE')
    await userEvent.selectOptions(
      within(dialog).getByRole('combobox', { name: copy.promotionDialog.business }),
      await within(dialog).findByRole('option', { name: bakery.name }),
    )
    await userEvent.type(within(dialog).getByLabelText(form.title), '3x2 en facturas')
    await userEvent.type(within(dialog).getByLabelText(form.expiresAt), '2027-01-31')
    await userEvent.selectOptions(
      within(dialog).getByRole('combobox', { name: form.redemptionLimit }),
      redemptionLimitLabels.ONCE_PER_PROMOTION,
    )
    await userEvent.upload(
      within(dialog).getByLabelText(form.image),
      new File(['photo'], 'foto.png', { type: 'image/png' }),
    )
    await userEvent.click(
      await within(dialog).findByRole('button', { name: promotionCopy.crop.confirm }),
    )
    expect(
      await within(dialog).findByRole('img', { name: copy.promotionDialog.imagePreview }),
    ).toHaveAttribute('src', 'blob:test')
    await userEvent.click(
      within(dialog).getByRole('button', { name: copy.promotionDialog.publish }),
    )

    expect(await screen.findByText(copy.promotionDialog.published)).toBeVisible()
    expect(created).toEqual({
      businessId: bakery.id,
      title: '3x2 en facturas',
      description: '',
      expiresAt: '2027-02-01T02:59:59.000Z',
      redemptionLimit: 'ONCE_PER_PROMOTION',
    })
    expect(confirmed).toBe('pro_new')
  })

  it('explains that the business already has an active promotion', async () => {
    server.use(
      http.post('/api/v1/admin/promotions', () => apiError(409, 'promotion_already_active')),
    )
    await renderPromotions()
    await userEvent.click(screen.getByRole('button', { name: copy.promotions.create }))
    const dialog = screen.getByRole('dialog', { name: copy.promotionDialog.createTitle })

    await userEvent.selectOptions(
      within(dialog).getByRole('combobox', { name: copy.promotionDialog.business }),
      await within(dialog).findByRole('option', { name: bakery.name }),
    )
    await userEvent.type(within(dialog).getByLabelText(form.title), '3x2 en facturas')
    await userEvent.type(within(dialog).getByLabelText(form.expiresAt), '2027-01-31')
    await userEvent.click(
      within(dialog).getByRole('button', { name: copy.promotionDialog.publish }),
    )

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(
      copy.errors.promotion_already_active,
    )
    expect(await axe(document.body)).toHaveNoViolations()
  })

  it('edits a promotion', async () => {
    let body: unknown
    const [promotion] = mockAdminPromotions as [(typeof mockAdminPromotions)[number]]
    server.use(
      http.put('/api/v1/admin/promotions/:promotionId', async ({ request }) => {
        body = await request.json()
        return HttpResponse.json({ content: promotion, metadata: {} })
      }),
    )
    await renderPromotions()

    await userEvent.click(
      screen.getByRole('button', { name: copy.promotions.edit(promotion.title) }),
    )
    const dialog = screen.getByRole('dialog', {
      name: copy.promotionDialog.editTitle(promotion.title),
    })
    const title = within(dialog).getByLabelText(form.title)
    expect(title).toHaveValue(promotion.title)
    const limit = within(dialog).getByRole('combobox', { name: form.redemptionLimit })
    expect(limit).toHaveValue('NONE')
    await userEvent.selectOptions(limit, redemptionLimitLabels.ONCE_PER_DAY)
    expect(
      within(dialog).getByRole('img', { name: copy.promotionDialog.imagePreview }),
    ).toHaveAttribute('src', promotion.imageUrl!)
    await userEvent.clear(title)
    await userEvent.type(title, '25% en panificados')
    await userEvent.click(within(dialog).getByRole('button', { name: copy.promotionDialog.save }))

    expect(await screen.findByText(copy.promotionDialog.saved)).toBeVisible()
    expect(body).toEqual({
      title: '25% en panificados',
      description: promotion.description,
      expiresAt: promotion.expiresAt,
      redemptionLimit: 'ONCE_PER_DAY',
    })
  })

  it('deletes a promotion after confirming', async () => {
    let deleted = ''
    const promotion = mockAdminPromotions[1]!
    server.use(
      http.delete('/api/v1/admin/promotions/:promotionId', ({ params }) => {
        deleted = String(params.promotionId)
        return new HttpResponse(null, { status: 204 })
      }),
    )
    await renderPromotions()

    await userEvent.click(
      screen.getByRole('button', { name: copy.promotions.delete(promotion.title) }),
    )
    const dialog = screen.getByRole('dialog', { name: copy.deleteDialog.title(promotion.title) })
    expect(within(dialog).getByRole('button', { name: copy.deleteDialog.cancel })).toHaveFocus()
    await userEvent.click(within(dialog).getByRole('button', { name: copy.deleteDialog.confirm }))

    expect(await screen.findByText(copy.deleteDialog.done)).toBeVisible()
    expect(deleted).toBe(promotion.id)
  })

  it('shows an error with a retry when the list fails', async () => {
    let failing = true
    server.use(
      http.get('/api/v1/admin/promotions', () =>
        failing ? apiError(500, 'server_error') : undefined,
      ),
    )
    renderAdmin(paths.adminPromotions)

    expect(await screen.findByText(copy.promotions.table.error)).toBeVisible()
    failing = false
    await userEvent.click(screen.getByRole('button', { name: copy.promotions.table.retry }))

    expect(
      await screen.findByRole('rowheader', { name: mockAdminPromotions[0]!.title }),
    ).toBeVisible()
  })
})
