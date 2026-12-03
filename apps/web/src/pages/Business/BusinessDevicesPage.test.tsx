import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { axe } from 'vitest-axe'

import { redemptionCopy } from '@/data/es-AR/redemption'
import { paths } from '@/data/paths'
import { formatDate } from '@/lib/format'
import { mockBusiness, mockDevices, mockSubscriber, mockSubscription } from '@/mocks/data'
import { server } from '@/mocks/server'
import type { BusinessResponse, MeResponse } from '@/services/api-types'
import { renderApp, signInAs } from '@/test/renderApp'

const copy = redemptionCopy.devices
const start = Date.parse('2026-12-02T15:00:00.000Z')

const owner: MeResponse = {
  ...mockSubscriber,
  plan: 'BUSINESS',
  subscription: { ...mockSubscription, plan: 'BUSINESS' },
}

function serveBusiness(business: BusinessResponse | null) {
  server.use(
    http.get('/api/v1/businesses/me', () =>
      business
        ? HttpResponse.json({ content: business, metadata: {} })
        : apiError(404, 'business_not_found'),
    ),
  )
}

function apiError(status: number, code: string) {
  return HttpResponse.json({ errors: [{ code, description: code }] }, { status })
}

async function renderDevices() {
  signInAs(owner)
  const view = renderApp(paths.businessDevices)
  await screen.findByRole('heading', { level: 1, name: copy.title })
  return view
}

const advance = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms))

beforeEach(() => {
  vi.useFakeTimers({ shouldAdvanceTime: true })
  vi.setSystemTime(start)
})

afterEach(() => {
  vi.useRealTimers()
})

describe('BusinessDevicesPage', () => {
  it('lists the paired phones', async () => {
    serveBusiness(mockBusiness)
    const { container } = await renderDevices()

    const list = await screen.findByRole('list', { name: copy.listTitle })
    expect(within(list).getAllByRole('listitem')).toHaveLength(mockDevices.length)
    expect(within(list).getByText(mockDevices[0]!.name)).toBeVisible()
    expect(
      within(list).getByText(copy.pairedAt(formatDate(mockDevices[0]!.pairedAt))),
    ).toBeVisible()
    expect(screen.getByRole('link', { name: copy.back })).toHaveAttribute('href', paths.business)
    expect(await axe(container)).toHaveNoViolations()
  })

  it('shows a one-time code large with its countdown and the steps, until it expires', async () => {
    serveBusiness(mockBusiness)
    const { container } = await renderDevices()
    await screen.findByRole('list', { name: copy.listTitle })

    await userEvent.click(screen.getByRole('button', { name: copy.pair }))

    expect(await screen.findByText('K7QM-2XRD')).toBeVisible()
    expect(screen.getByText(copy.expiresIn('10:00'))).toBeVisible()
    expect(screen.getByText(`${window.location.origin}${paths.counterPairing}`)).toBeVisible()
    expect(screen.getByText(copy.iphoneNote)).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()

    await advance(61_000)
    expect(screen.getByText(copy.expiresIn('8:59'))).toBeVisible()
    await advance(9 * 60_000)

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.expired)
    expect(screen.queryByText('K7QM-2XRD')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: copy.newCode })).toBeEnabled()
  })

  it('refreshes the list while the code is valid, so the new phone shows up', async () => {
    let listed = 0
    server.use(
      http.get('/api/v1/businesses/me/devices', () => {
        listed += 1
        return HttpResponse.json({ content: mockDevices, metadata: {} })
      }),
    )
    serveBusiness(mockBusiness)
    await renderDevices()
    await screen.findByRole('list', { name: copy.listTitle })
    await userEvent.click(screen.getByRole('button', { name: copy.pair }))
    await screen.findByText('K7QM-2XRD')
    const before = listed

    await advance(5000)

    await waitFor(() => expect(listed).toBeGreaterThan(before))
  })

  it('explains why a code could not be created', async () => {
    server.use(
      http.post('/api/v1/businesses/me/devices/pairing-codes', () => apiError(429, 'rate_limited')),
    )
    serveBusiness(mockBusiness)
    await renderDevices()

    await userEvent.click(await screen.findByRole('button', { name: copy.pair }))

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.errors.rate_limited)
  })

  it('unpairs a phone after confirming', async () => {
    const revoked: string[] = []
    server.use(
      http.delete('/api/v1/businesses/me/devices/:deviceId', ({ params }) => {
        revoked.push(String(params.deviceId))
        return new HttpResponse(null, { status: 204 })
      }),
    )
    serveBusiness(mockBusiness)
    const { container } = await renderDevices()
    const device = mockDevices[0]!

    await userEvent.click(
      await screen.findByRole('button', { name: copy.revokeLabel(device.name) }),
    )
    const dialog = screen.getByRole('dialog', { name: copy.revokeDialog.title(device.name) })
    expect(await axe(document.body)).toHaveNoViolations()
    await userEvent.click(within(dialog).getByRole('button', { name: copy.revokeDialog.confirm }))

    expect(await screen.findByText(copy.revoked(device.name))).toBeVisible()
    expect(revoked).toEqual([device.id])
    expect(await axe(container)).toHaveNoViolations()
  })

  it('says when no phone is paired yet, and when the list fails', async () => {
    let failing = false
    server.use(
      http.get('/api/v1/businesses/me/devices', () =>
        failing ? apiError(500, 'server_error') : HttpResponse.json({ content: [], metadata: {} }),
      ),
    )
    serveBusiness(mockBusiness)
    const { unmount } = await renderDevices()
    expect(await screen.findByText(copy.empty)).toBeVisible()
    unmount()

    failing = true
    await renderDevices()
    expect(await screen.findByRole('alert')).toHaveTextContent(copy.loadError)
  })

  it('asks to register the business first', async () => {
    serveBusiness(null)
    await renderDevices()

    expect(await screen.findByRole('link', { name: copy.register })).toHaveAttribute(
      'href',
      paths.businessRegister,
    )
  })
})
