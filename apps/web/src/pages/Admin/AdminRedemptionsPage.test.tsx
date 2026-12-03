import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { axe } from 'vitest-axe'

import { adminCopy } from '@/data/es-AR/admin'
import { insightsCopy } from '@/data/es-AR/insights'
import { paths } from '@/data/paths'
import { clock } from '@/lib/clock'
import { formatDateTime } from '@/lib/format'
import { saveFile } from '@/lib/saveFile'
import {
  mockAdminBusinesses,
  mockAdminRedemptions,
  mockMemberStats,
  mockRedemptionStats,
} from '@/mocks/data'
import { server } from '@/mocks/server'
import { renderApp, signInAs } from '@/test/renderApp'

vi.mock('@/lib/saveFile', () => ({ saveFile: vi.fn<typeof saveFile>() }))

const copy = insightsCopy.admin
const shop = mockAdminBusinesses[0]!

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

async function renderRedemptions() {
  const view = renderAdmin(paths.adminRedemptions)
  await screen.findByRole('heading', { level: 1, name: copy.title })
  return view
}

beforeEach(() => {
  vi.spyOn(clock, 'now').mockReturnValue(Date.parse('2026-12-02T15:00:00.000Z'))
})

describe('admin redemptions page', () => {
  it('lists the last 7 days of redemptions, newest first', async () => {
    const queries = recordQueries('/api/v1/admin/redemptions')
    const { container } = await renderRedemptions()

    const table = screen.getByRole('table', { name: copy.table.caption })
    const first = mockAdminRedemptions[0]!
    expect(
      await within(table).findByRole('rowheader', { name: formatDateTime(first.redeemedAt) }),
    ).toBeVisible()
    expect(within(table).getAllByText(first.memberDisplayName)).not.toHaveLength(0)
    expect(within(table).getByText(copy.methods.WORDS)).toBeVisible()
    expect(screen.getByLabelText(copy.from)).toHaveValue('2026-11-26')
    expect(screen.getByLabelText(copy.to)).toHaveValue('2026-12-02')
    expect(queries[0]?.get('from')).toBe('2026-11-26')
    expect(queries[0]?.get('to')).toBe('2026-12-02')
    expect(screen.getByText(copy.count(3, 3))).toBeVisible()
    const navigation = screen.getByRole('navigation', { name: adminCopy.navigation.label })
    expect(within(navigation).getByRole('link', { name: 'Canjes' })).toHaveAttribute(
      'aria-current',
      'page',
    )
    expect(await axe(container)).toHaveNoViolations()
  })

  it('filters by business', async () => {
    const queries = recordQueries('/api/v1/admin/redemptions')
    await renderRedemptions()
    const picker = screen.getByRole('combobox', { name: copy.businessFilter })
    await within(picker).findByRole('option', { name: shop.name })

    await userEvent.selectOptions(picker, shop.id)

    await waitFor(() => expect(queries.at(-1)?.get('businessId')).toBe(shop.id))
    const table = screen.getByRole('table', { name: copy.table.caption })
    await waitFor(() => expect(within(table).getAllByRole('row')).toHaveLength(2))
  })

  it('refuses a reversed date range without asking the API', async () => {
    const queries = recordQueries('/api/v1/admin/redemptions')
    const { container } = await renderRedemptions()
    await screen.findByText(copy.count(3, 3))
    const asked = queries.length

    const from = screen.getByLabelText(copy.from)
    await userEvent.clear(from)
    await userEvent.type(from, '2026-12-10')

    expect(await screen.findByText(copy.rangeInvalid)).toBeVisible()
    expect(screen.getByRole('button', { name: copy.download })).toBeDisabled()
    expect(queries).toHaveLength(asked)
    expect(await axe(container)).toHaveNoViolations()
  })

  it('downloads the filtered redemptions as CSV', async () => {
    const queries = recordQueries('/api/v1/admin/redemptions/export')
    await renderRedemptions()

    await userEvent.click(screen.getByRole('button', { name: copy.download }))

    expect(await screen.findByText(copy.downloaded)).toBeVisible()
    expect(queries[0]?.toString()).toBe('from=2026-11-26&to=2026-12-02')
    expect(vi.mocked(saveFile)).toHaveBeenCalledWith(
      expect.any(Blob),
      'canjes-2026-11-26-2026-12-02.csv',
    )
  })

  it('explains an export that is too large', async () => {
    server.use(
      http.get('/api/v1/admin/redemptions/export', () => apiError(400, 'export_too_large')),
    )
    const { container } = await renderRedemptions()

    await userEvent.click(screen.getByRole('button', { name: copy.download }))

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.errors.export_too_large)
    expect(await axe(container)).toHaveNoViolations()
  })
})

describe('admin dashboard redemptions card', () => {
  it('shows the redemptions of today, 7 and 30 days', async () => {
    const { container } = renderAdmin(paths.admin)

    const card = (await screen.findByRole('heading', { name: insightsCopy.stats.title })).closest(
      'article',
    )!
    expect(await within(card).findByText(String(mockRedemptionStats.today))).toBeVisible()
    expect(within(card).getByText(String(mockRedemptionStats.last30Days))).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('fails on its own and keeps the other cards', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => undefined)
    server.use(http.get('/api/v1/admin/stats/redemptions', () => apiError(500, 'server_error')))
    renderAdmin(paths.admin)

    const card = (await screen.findByRole('heading', { name: insightsCopy.stats.title })).closest(
      'article',
    )!
    expect(await within(card).findByRole('alert')).toHaveTextContent(adminCopy.dashboard.cardError)
    expect(await screen.findByText(String(mockMemberStats.totalMembers))).toBeVisible()
  })
})
