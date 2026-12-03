import { act, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { axe } from 'vitest-axe'

import { membershipCopy } from '@/data/es-AR/membership'
import { paths } from '@/data/paths'
import { clock } from '@/lib/clock'
import { formatDate } from '@/lib/format'
import {
  mockBillingSubscription,
  mockMe,
  mockPayments,
  mockSubscriber,
  mockSubscription,
} from '@/mocks/data'
import { server } from '@/mocks/server'
import type { MeResponse, MeSubscription, PaymentResponse } from '@/services/api-types'
import { renderApp, signInAs } from '@/test/renderApp'

const copy = membershipCopy
const now = Date.parse('2026-12-02T15:00:00.000Z')

function subscriberWith(subscription: Partial<MeSubscription>): MeResponse {
  return { ...mockSubscriber, subscription: { ...mockSubscription, ...subscription } }
}

// GET /users/me answers whatever `member.current` is when it's read (members catches up later).
function serveMember(initial: MeResponse) {
  signInAs(initial)
  const member = { current: initial, reads: 0 }
  server.use(
    http.get('/api/v1/users/me', () => {
      member.reads += 1
      return HttpResponse.json({ content: member.current, metadata: {} })
    }),
  )
  return member
}

async function renderMembership(path: string = paths.membership) {
  const view = renderApp(path)
  await screen.findByRole('heading', { level: 1, name: copy.title })
  return view
}

function summary() {
  return within(screen.getByRole('heading', { name: copy.summary.title }).closest('div')!)
}

// Loads the lazy page chunks once, so the first test doesn't pay for their transform.
beforeAll(async () => {
  await import('./MembershipPage')
})

beforeEach(() => {
  vi.spyOn(clock, 'now').mockReturnValue(now)
})

afterEach(() => {
  vi.useRealTimers()
})

describe('MembershipPage', () => {
  it('invites members without a subscription to choose a plan', async () => {
    server.use(
      http.get('/api/v1/users/me/payments', () => HttpResponse.json({ content: [], metadata: {} })),
    )
    serveMember(mockMe)
    const { container } = await renderMembership()

    expect(summary().getByText(copy.statuses.none)).toBeVisible()
    expect(screen.getByText(copy.summary.none)).toBeVisible()
    expect(screen.getByRole('link', { name: copy.actions.choosePlan })).toHaveAttribute(
      'href',
      paths.plans,
    )
    expect(screen.queryByRole('button', { name: copy.actions.pause })).not.toBeInTheDocument()
    expect(await screen.findByText(copy.payments.empty)).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('shows an active subscription with its plan, dates, actions and payments', async () => {
    serveMember(mockSubscriber)
    const { container } = await renderMembership()

    expect(summary().getByText(copy.statuses.active)).toBeVisible()
    expect(screen.getByText(copy.summary.paidThrough).nextSibling).toHaveTextContent(
      formatDate(mockSubscription.paidThrough!),
    )
    expect(screen.getByRole('link', { name: copy.actions.changePlan })).toBeVisible()
    expect(screen.getByRole('button', { name: copy.actions.pause })).toBeVisible()
    expect(screen.getByRole('button', { name: copy.actions.cancel })).toBeVisible()
    const table = within(await screen.findByRole('table', { name: copy.payments.caption }))
    expect(await table.findByText(copy.payments.statuses.APPROVED)).toBeVisible()
    expect(table.getByText(copy.payments.statuses.REJECTED)).toBeVisible()
    expect(table.getAllByText('$ 5.900')).toHaveLength(2)
    expect(await axe(container)).toHaveNoViolations()
  })

  it.each([
    [
      'a free trial',
      { trialEndsAt: '2027-01-02T03:00:00.000Z' },
      copy.statuses.trial(formatDate('2027-01-02T03:00:00.000Z')),
    ],
    [
      'a pause',
      { status: 'PAUSED', pausedUntil: '2027-03-02T03:00:00.000Z' },
      copy.statuses.paused(formatDate('2027-03-02T03:00:00.000Z')),
    ],
    ['a failed payment', { status: 'PAST_DUE' }, copy.statuses.pastDue],
    [
      'a cancellation with access left',
      { status: 'CANCELLED', accessUntil: '2027-01-15T03:00:00.000Z' },
      copy.statuses.cancelled(formatDate('2027-01-15T03:00:00.000Z')),
    ],
    [
      'an ended cancellation',
      { status: 'CANCELLED', accessUntil: '2026-11-15T03:00:00.000Z' },
      copy.statuses.cancelledEnded,
    ],
  ] as const)('shows %s', async (_, subscription, label) => {
    serveMember(subscriberWith(subscription))
    const { container } = await renderMembership()

    expect(summary().getByText(label)).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('explains a failed payment and offers a plan change or cancellation', async () => {
    serveMember(subscriberWith({ status: 'PAST_DUE' }))
    await renderMembership()

    expect(screen.getByText(copy.summary.pastDue)).toBeVisible()
    expect(screen.getByRole('link', { name: copy.actions.changePlan })).toBeVisible()
    expect(screen.getByRole('button', { name: copy.actions.cancel })).toBeVisible()
    expect(screen.queryByRole('button', { name: copy.actions.pause })).not.toBeInTheDocument()
  })

  it('mentions complimentary access', async () => {
    const until = '2027-03-01T03:00:00.000Z'
    serveMember({ ...mockMe, complimentary: { plan: 'BUSINESS', until } })
    await renderMembership()

    expect(
      screen.getByText(copy.summary.complimentary('Business', formatDate(until))),
    ).toBeVisible()
  })

  it('pauses for the chosen months and shows the pause before members catches up', async () => {
    let body: unknown
    const pausedUntil = '2027-03-02T03:00:00.000Z'
    server.use(
      http.post('/api/v1/users/me/subscription/pause', async ({ request }) => {
        body = await request.json()
        return HttpResponse.json({
          content: mockBillingSubscription({ status: 'PAUSED', pausedUntil }),
          metadata: {},
        })
      }),
    )
    serveMember(mockSubscriber)
    await renderMembership()

    await userEvent.click(screen.getByRole('button', { name: copy.actions.pause }))
    const dialog = screen.getByRole('dialog', { name: copy.pauseDialog.title })
    expect(within(dialog).getByRole('button', { name: copy.pauseDialog.cancel })).toHaveFocus()
    expect(await axe(document.body)).toHaveNoViolations()
    await userEvent.selectOptions(
      within(dialog).getByLabelText(copy.pauseDialog.months),
      copy.pauseDialog.monthOption(3),
    )
    await userEvent.click(within(dialog).getByRole('button', { name: copy.pauseDialog.submit }))

    expect(await screen.findByText(copy.done.pause(formatDate(pausedUntil)))).toBeVisible()
    expect(body).toEqual({ months: 3 })
    expect(summary().getByText(copy.statuses.paused(formatDate(pausedUntil)))).toBeVisible()
    expect(screen.getByText(copy.summary.syncing)).toBeVisible()
    expect(screen.getByRole('button', { name: copy.actions.resume })).toBeVisible()
  })

  it('explains a refused pause inside the dialog', async () => {
    server.use(
      http.post('/api/v1/users/me/subscription/pause', () =>
        HttpResponse.json(
          { errors: [{ code: 'subscription_not_active', description: 'x' }] },
          { status: 409 },
        ),
      ),
    )
    serveMember(mockSubscriber)
    await renderMembership()

    await userEvent.click(screen.getByRole('button', { name: copy.actions.pause }))
    await userEvent.click(screen.getByRole('button', { name: copy.pauseDialog.submit }))

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.errors.subscription_not_active)
    expect(await axe(document.body)).toHaveNoViolations()
  })

  it('resumes a paused subscription and re-reads the member until it shows', async () => {
    const member = serveMember(
      subscriberWith({ status: 'PAUSED', pausedUntil: '2027-03-02T03:00:00.000Z' }),
    )
    server.use(
      http.post('/api/v1/users/me/subscription/resume', () => {
        member.current = mockSubscriber
        return HttpResponse.json({ content: mockBillingSubscription(), metadata: {} })
      }),
    )
    await renderMembership()

    await userEvent.click(screen.getByRole('button', { name: copy.actions.resume }))

    expect(await screen.findByText(copy.done.resume)).toBeVisible()
    expect(await summary().findByText(copy.statuses.active)).toBeVisible()
    expect(screen.queryByText(copy.summary.syncing)).not.toBeInTheDocument()
    expect(member.reads).toBeGreaterThan(1)
  })

  it('explains that Mercado Pago did not answer a resume', async () => {
    server.use(
      http.post('/api/v1/users/me/subscription/resume', () =>
        HttpResponse.json(
          { errors: [{ code: 'payments_unavailable', description: 'x' }] },
          { status: 503 },
        ),
      ),
    )
    serveMember(subscriberWith({ status: 'PAUSED', pausedUntil: '2027-03-02T03:00:00.000Z' }))
    const { container } = await renderMembership()

    await userEvent.click(screen.getByRole('button', { name: copy.actions.resume }))

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.errors.payments_unavailable)
    expect(await axe(container)).toHaveNoViolations()
  })

  it('cancels after confirming and keeps the access already paid', async () => {
    serveMember(mockSubscriber)
    await renderMembership()

    await userEvent.click(screen.getByRole('button', { name: copy.actions.cancel }))
    expect(screen.getByRole('dialog', { name: copy.cancelDialog.title })).toBeVisible()
    await userEvent.click(screen.getByRole('button', { name: copy.cancelDialog.confirm }))

    const accessUntil = formatDate('2027-01-15T03:00:00.000Z')
    expect(await screen.findByText(copy.done.cancelWithAccess(accessUntil))).toBeVisible()
    expect(summary().getByText(copy.statuses.cancelled(accessUntil))).toBeVisible()
    expect(screen.getByRole('link', { name: copy.actions.choosePlan })).toBeVisible()
  })

  it('loads more payments', async () => {
    const payments: PaymentResponse[] = Array.from({ length: 12 }, (_, index) => ({
      ...mockPayments[0]!,
      id: `pay_${index}`,
    }))
    server.use(
      http.get('/api/v1/users/me/payments', ({ request }) => {
        const params = new URL(request.url).searchParams
        const offset = Number(params.get('offset'))
        const limit = Number(params.get('limit'))
        return HttpResponse.json({
          content: payments.slice(offset, offset + limit),
          metadata: { pagination: { offset, limit, total: payments.length } },
        })
      }),
    )
    serveMember(mockSubscriber)
    await renderMembership()
    const table = within(await screen.findByRole('table', { name: copy.payments.caption }))
    await table.findAllByText(copy.payments.statuses.APPROVED)
    expect(table.getAllByRole('row')).toHaveLength(11)

    await userEvent.click(screen.getByRole('button', { name: copy.payments.more }))

    await expect.poll(() => table.getAllByRole('row')).toHaveLength(13)
    expect(screen.queryByRole('button', { name: copy.payments.more })).not.toBeInTheDocument()
  })

  it('shows an error with a retry when the payments fail to load', async () => {
    server.use(http.get('/api/v1/users/me/payments', () => new HttpResponse(null, { status: 500 })))
    serveMember(mockSubscriber)
    const { container } = await renderMembership()

    expect(await screen.findByText(copy.payments.error, {}, { timeout: 3000 })).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
  })
})

describe('MembershipPage back from Mercado Pago', () => {
  const returnPath = `${paths.membership}?checkout=chk_01`

  it('confirms the payment once the member shows the new subscription', async () => {
    const member = serveMember(mockMe)
    server.use(
      http.post('/api/v1/users/me/subscription/sync', () => {
        member.current = mockSubscriber
        return HttpResponse.json({ content: mockBillingSubscription(), metadata: {} })
      }),
    )
    const { container } = await renderMembership(returnPath)

    expect(await screen.findByText(copy.checkout.confirmed)).toBeVisible()
    expect(summary().getByText(copy.statuses.active)).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('polls every 3 seconds for up to 30 seconds while the payment is confirmed', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
    const member = serveMember(mockMe)
    server.use(
      http.post('/api/v1/users/me/subscription/sync', () =>
        HttpResponse.json({ content: mockBillingSubscription(), metadata: {} }),
      ),
    )
    await renderMembership(returnPath)
    expect(await screen.findByText(copy.checkout.confirming)).toBeVisible()
    const readsBefore = member.reads

    await act(() => vi.advanceTimersByTimeAsync(30_000))

    expect(await screen.findByText(copy.checkout.processing)).toBeVisible()
    expect(member.reads - readsBefore).toBeGreaterThanOrEqual(9)
  })

  it('says the payment was not completed when the checkout was cancelled', async () => {
    serveMember(mockMe)
    const { container } = await renderMembership(returnPath)

    expect(await screen.findByText(copy.checkout.notCompleted)).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('says the payment is still processing while Mercado Pago has it pending', async () => {
    serveMember(mockMe)
    server.use(
      http.post('/api/v1/users/me/subscription/sync', () =>
        HttpResponse.json({
          content: mockBillingSubscription({ status: 'PENDING' }),
          metadata: {},
        }),
      ),
    )
    await renderMembership(returnPath)

    expect(await screen.findByText(copy.checkout.processing)).toBeVisible()
  })

  it('explains that Mercado Pago is not answering', async () => {
    serveMember(mockMe)
    server.use(
      http.post('/api/v1/users/me/subscription/sync', () =>
        HttpResponse.json(
          { errors: [{ code: 'payments_unavailable', description: 'x' }] },
          { status: 503 },
        ),
      ),
    )
    const { container } = await renderMembership(returnPath)

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.errors.payments_unavailable)
    expect(await axe(container)).toHaveNoViolations()
  })
})
