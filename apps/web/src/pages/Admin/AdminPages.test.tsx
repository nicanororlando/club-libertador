import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeAll, describe, expect, it, vi } from 'vitest'
import { axe } from 'vitest-axe'

import { DashboardCard } from '@/components/sections/admin/DashboardCard'
import { adminCopy } from '@/data/es-AR/admin'
import { paths } from '@/data/paths'
import { mockAdminMembers, mockMemberStats } from '@/mocks/data'
import { server } from '@/mocks/server'
import { renderApp, signInAs } from '@/test/renderApp'

const membersCopy = adminCopy.members

// The admin chunks are large; loading them up front keeps the first test within the find timeout.
beforeAll(async () => {
  await Promise.all([
    import('./AdminLayout'),
    import('./AdminDashboardPage'),
    import('./AdminMembersPage'),
  ])
})
const drawerCopy = adminCopy.drawer

function apiError(status: number, code: string) {
  return HttpResponse.json({ errors: [{ code, description: code }] }, { status })
}

// Records the query string of every members list request.
function recordListQueries(): URLSearchParams[] {
  const queries: URLSearchParams[] = []
  server.events.on('request:start', ({ request }) => {
    const url = new URL(request.url)
    if (url.pathname === '/api/v1/admin/members') queries.push(url.searchParams)
  })
  return queries
}

async function renderAdmin(path: string) {
  signInAs({ isAdmin: true, id: 'mem_02', displayName: 'Admin Club' })
  const view = renderApp(path)
  return view
}

async function renderMembers() {
  const view = await renderAdmin(paths.adminMembers)
  await screen.findByRole('rowheader', { name: /Carla Gómez/ })
  return view
}

async function openMember(name: string) {
  await userEvent.click(screen.getByRole('button', { name }))
  const drawer = screen.getByRole('dialog', { name })
  await within(drawer).findByRole('heading', { name: drawerCopy.account })
  return drawer
}

describe('admin area', () => {
  it('sends members who are not admins home', async () => {
    signInAs({ isAdmin: false })

    const { router } = renderApp(paths.admin)

    await waitFor(() => expect(router.state.location.pathname).toBe(paths.home))
  })

  it('shows the dashboard with the member stats and the admin navigation', async () => {
    const { container } = await renderAdmin(paths.admin)

    expect(
      await screen.findByRole('heading', { level: 1, name: adminCopy.dashboard.title }),
    ).toBeVisible()
    const stats = await screen.findByText(String(mockMemberStats.totalMembers))
    expect(stats).toBeVisible()
    const navigation = screen.getByRole('navigation', { name: adminCopy.navigation.label })
    expect(within(navigation).getByRole('link', { name: 'Resumen' })).toHaveAttribute(
      'aria-current',
      'page',
    )
    expect(within(navigation).getByRole('link', { name: 'Socios' })).toHaveAttribute(
      'href',
      paths.adminMembers,
    )
    expect(await axe(container)).toHaveNoViolations()
  })

  it('contains a failing dashboard card and retries it', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => undefined)
    let failing = true
    server.use(
      http.get('/api/v1/admin/stats/members', () =>
        failing
          ? apiError(500, 'server_error')
          : HttpResponse.json({ content: mockMemberStats, metadata: {} }),
      ),
    )
    const { container } = await renderAdmin(paths.admin)

    expect(await screen.findByRole('alert')).toHaveTextContent(adminCopy.dashboard.cardError)
    expect(screen.getByRole('heading', { level: 1, name: adminCopy.dashboard.title })).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
    failing = false
    await userEvent.click(screen.getByRole('button', { name: adminCopy.dashboard.retry }))

    expect(await screen.findByText(String(mockMemberStats.totalMembers))).toBeVisible()
  })
})

function Broken(): never {
  throw new Error('card failed')
}

describe('DashboardCard', () => {
  it('keeps the other cards when one fails', () => {
    vi.spyOn(console, 'error').mockImplementation(() => undefined)
    render(
      <>
        <DashboardCard title="Rota">
          <Broken />
        </DashboardCard>
        <DashboardCard title="Sana">
          <p>Datos</p>
        </DashboardCard>
      </>,
    )

    expect(screen.getByRole('alert')).toHaveTextContent(adminCopy.dashboard.cardError)
    expect(screen.getByText('Datos')).toBeVisible()
  })
})

describe('admin members page', () => {
  it('lists the members newest first, with their plan and status', async () => {
    const queries = recordListQueries()
    const { container } = await renderMembers()

    const table = screen.getByRole('table', { name: membersCopy.table.caption })
    expect(within(table).getAllByRole('rowheader')).toHaveLength(mockAdminMembers.length)
    expect(within(table).getByRole('columnheader', { name: /Alta/ })).toHaveAttribute(
      'aria-sort',
      'descending',
    )
    expect(screen.getByText(membersCopy.count(4, 4))).toBeVisible()
    expect(queries[0]?.get('sort')).toBe('-createdAt')
    expect(queries[0]?.get('limit')).toBe('20')
    expect(await axe(container)).toHaveNoViolations()
  })

  it('searches after typing stops and filters by status', async () => {
    const queries = recordListQueries()
    await renderMembers()

    await userEvent.type(screen.getByRole('searchbox', { name: membersCopy.searchLabel }), 'bru')

    expect(await screen.findByRole('rowheader', { name: 'Bruno Díaz' })).toBeVisible()
    await waitFor(() => expect(screen.getAllByRole('rowheader')).toHaveLength(1))
    expect(queries.filter((query) => query.has('q')).map((query) => query.get('q'))).toEqual([
      'bru',
    ])

    await userEvent.selectOptions(
      screen.getByRole('combobox', { name: membersCopy.statusLabel }),
      adminCopy.statuses.CANCELLED,
    )

    expect(await screen.findByText(membersCopy.table.empty)).toBeVisible()
    expect(queries.at(-1)?.get('status')).toBe('CANCELLED')
  })

  it('sorts by email on the server', async () => {
    const queries = recordListQueries()
    await renderMembers()

    await userEvent.click(screen.getByRole('button', { name: membersCopy.table.email }))

    await waitFor(() => expect(queries.at(-1)?.get('sort')).toBe('email'))
  })

  it('loads more members', async () => {
    server.use(
      http.get('/api/v1/admin/members', ({ request }) => {
        const offset = Number(new URL(request.url).searchParams.get('offset'))
        const page = mockAdminMembers.slice(offset, offset + 2)
        return HttpResponse.json({
          content: page,
          metadata: { pagination: { offset, limit: 2, total: mockAdminMembers.length } },
        })
      }),
    )
    await renderMembers()
    expect(screen.getByText(membersCopy.count(2, 4))).toBeVisible()

    await userEvent.click(screen.getByRole('button', { name: membersCopy.loadMore }))

    expect(await screen.findByText(membersCopy.count(4, 4))).toBeVisible()
    expect(screen.queryByRole('button', { name: membersCopy.loadMore })).not.toBeInTheDocument()
  })

  it('shows an error with a retry when the list fails', async () => {
    let failing = true
    server.use(
      http.get('/api/v1/admin/members', () =>
        // Once it stops failing, the default handler answers.
        failing ? apiError(500, 'server_error') : undefined,
      ),
    )
    await renderAdmin(paths.adminMembers)

    expect(await screen.findByRole('alert')).toHaveTextContent(membersCopy.table.error)
    failing = false
    await userEvent.click(screen.getByRole('button', { name: membersCopy.table.retry }))

    expect(await screen.findByRole('rowheader', { name: /Carla Gómez/ })).toBeVisible()
  })

  it('opens a member in the drawer with the subscription', async () => {
    await renderMembers()

    const drawer = await openMember('Bruno Díaz')

    expect(drawer).toHaveAttribute('open')
    expect(within(drawer).getByText('bruno@example.com')).toBeVisible()
    expect(within(drawer).getByText(adminCopy.statuses.ACTIVE)).toBeVisible()
    expect(within(drawer).getByRole('button', { name: drawerCopy.close })).toHaveFocus()
    expect(await axe(document.body)).toHaveNoViolations()
  })

  it('grants complimentary access from the grant dialog', async () => {
    let body: unknown
    server.use(
      http.post('/api/v1/admin/members/:memberId/complimentary', async ({ request }) => {
        body = await request.json()
        const granted = { ...mockAdminMembers[3], plan: 'BUSINESS', entitled: true }
        return HttpResponse.json({
          content: {
            ...granted,
            complimentaryUntil: '2027-03-02T03:00:00.000Z',
            subscription: null,
            complimentary: { plan: 'BUSINESS', until: '2027-03-02T03:00:00.000Z', grantedBy: 'x' },
            trialUsed: false,
            emailVerified: true,
          },
          metadata: {},
        })
      }),
    )
    await renderMembers()
    const drawer = await openMember('Ana Pérez')
    await userEvent.click(within(drawer).getByRole('button', { name: drawerCopy.grant }))
    const dialog = screen.getByRole('dialog', {
      name: adminCopy.grantDialog.title('Ana Pérez'),
    })
    expect(await axe(document.body)).toHaveNoViolations()

    const months = within(dialog).getByRole('spinbutton', { name: adminCopy.grantDialog.months })
    await userEvent.clear(months)
    await userEvent.type(months, '30')
    await userEvent.click(
      within(dialog).getByRole('button', { name: adminCopy.grantDialog.submit }),
    )
    expect(within(dialog).getByText(adminCopy.grantDialog.monthsInvalid)).toBeVisible()
    await userEvent.clear(months)
    await userEvent.type(months, '3')
    await userEvent.selectOptions(
      within(dialog).getByRole('combobox', { name: adminCopy.grantDialog.plan }),
      'Negocios',
    )
    await userEvent.click(
      within(dialog).getByRole('button', { name: adminCopy.grantDialog.submit }),
    )

    expect(await within(drawer).findByText(adminCopy.grantDialog.done)).toBeVisible()
    expect(body).toEqual({ months: 3, plan: 'BUSINESS' })
    expect(dialog).not.toHaveAttribute('open')
  })

  it('explains a concurrent change when granting', async () => {
    server.use(
      http.post('/api/v1/admin/members/:memberId/complimentary', () =>
        apiError(409, 'concurrent_update'),
      ),
    )
    await renderMembers()
    const drawer = await openMember('Ana Pérez')
    await userEvent.click(within(drawer).getByRole('button', { name: drawerCopy.grant }))
    const dialog = screen.getByRole('dialog', {
      name: adminCopy.grantDialog.title('Ana Pérez'),
    })

    await userEvent.click(
      within(dialog).getByRole('button', { name: adminCopy.grantDialog.submit }),
    )

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(
      adminCopy.errors.concurrent_update,
    )
  })

  it('ends complimentary access after confirming', async () => {
    let ended = ''
    server.use(
      http.delete('/api/v1/admin/members/:memberId/complimentary', ({ params }) => {
        ended = String(params.memberId)
        return new HttpResponse(null, { status: 204 })
      }),
    )
    await renderMembers()
    const drawer = await openMember('Carla Gómez')

    await userEvent.click(within(drawer).getByRole('button', { name: drawerCopy.end }))
    const dialog = screen.getByRole('dialog', {
      name: adminCopy.endDialog.title('Carla Gómez'),
    })
    expect(within(dialog).getByRole('button', { name: adminCopy.endDialog.cancel })).toHaveFocus()
    await userEvent.click(within(dialog).getByRole('button', { name: adminCopy.endDialog.confirm }))

    expect(await within(drawer).findByText(adminCopy.endDialog.done)).toBeVisible()
    expect(ended).toBe('mem_04')
  })

  it('makes a member an admin after confirming', async () => {
    let granted = ''
    server.use(
      http.put('/api/v1/admin/members/:memberId/roles/admin', ({ params }) => {
        granted = String(params.memberId)
        return new HttpResponse(null, { status: 204 })
      }),
    )
    await renderMembers()
    const drawer = await openMember('Bruno Díaz')

    await userEvent.click(within(drawer).getByRole('button', { name: drawerCopy.makeAdmin }))
    const dialog = screen.getByRole('dialog', {
      name: adminCopy.grantAdminDialog.title('Bruno Díaz'),
    })
    expect(await axe(document.body)).toHaveNoViolations()
    await userEvent.click(
      within(dialog).getByRole('button', { name: adminCopy.grantAdminDialog.confirm }),
    )

    expect(await within(drawer).findByText(adminCopy.grantAdminDialog.done)).toBeVisible()
    expect(granted).toBe('mem_03')
  })

  it('explains that admins cannot revoke their own role', async () => {
    server.use(
      http.delete('/api/v1/admin/members/:memberId/roles/admin', () =>
        apiError(409, 'cannot_revoke_own_admin'),
      ),
    )
    await renderMembers()
    const drawer = await openMember('Admin Club')

    await userEvent.click(within(drawer).getByRole('button', { name: drawerCopy.removeAdmin }))
    const dialog = screen.getByRole('dialog', {
      name: adminCopy.revokeAdminDialog.title('Admin Club'),
    })
    await userEvent.click(
      within(dialog).getByRole('button', { name: adminCopy.revokeAdminDialog.confirm }),
    )

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(
      adminCopy.errors.cannot_revoke_own_admin,
    )
    expect(await axe(document.body)).toHaveNoViolations()
  })

  it('explains a member that no longer exists', async () => {
    server.use(http.get('/api/v1/admin/members/:memberId', () => apiError(404, 'member_not_found')))
    await renderMembers()

    await userEvent.click(screen.getByRole('button', { name: 'Bruno Díaz' }))

    expect(await screen.findByText(adminCopy.errors.member_not_found)).toBeVisible()
  })
})
