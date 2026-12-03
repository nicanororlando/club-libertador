import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { axe } from 'vitest-axe'

import { membershipCopy } from '@/data/es-AR/membership'
import { paths } from '@/data/paths'
import { clock } from '@/lib/clock'
import { formatDate } from '@/lib/format'
import { mockBillingSubscription, mockSubscriber } from '@/mocks/data'
import { server } from '@/mocks/server'
import { auth0Mock } from '@/test/auth0Mock'
import { renderApp, signInAs } from '@/test/renderApp'

const copy = membershipCopy.cancelPage

async function renderCancelPage() {
  const view = renderApp(paths.membershipCancel)
  await screen.findByRole('heading', { level: 1, name: copy.title })
  return view
}

// Loads the lazy page chunks once, so the first test doesn't pay for their transform.
beforeAll(async () => {
  await import('./CancelMembershipPage')
})

beforeEach(() => {
  vi.spyOn(clock, 'now').mockReturnValue(Date.parse('2026-12-02T15:00:00.000Z'))
})

describe('CancelMembershipPage', () => {
  it('cancels the subscription in two steps', async () => {
    let cancellations = 0
    server.use(
      http.delete('/api/v1/users/me/subscription', () => {
        cancellations += 1
        return HttpResponse.json({
          content: mockBillingSubscription({
            status: 'CANCELLED',
            accessUntil: '2027-01-15T03:00:00.000Z',
          }),
          metadata: {},
        })
      }),
    )
    signInAs(mockSubscriber)
    const { container } = await renderCancelPage()
    expect(screen.getByText(copy.current('Customer'))).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()

    await userEvent.click(screen.getByRole('button', { name: copy.action }))
    expect(await axe(document.body)).toHaveNoViolations()
    await userEvent.click(screen.getByRole('button', { name: membershipCopy.cancelDialog.confirm }))

    const accessUntil = formatDate('2027-01-15T03:00:00.000Z')
    expect(await screen.findByText(membershipCopy.done.cancelWithAccess(accessUntil))).toBeVisible()
    expect(cancellations).toBe(1)
    expect(screen.queryByRole('button', { name: copy.action })).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: copy.toMembership })).toHaveAttribute(
      'href',
      paths.membership,
    )
  })

  it('keeps showing the cancellation on Mi membresía until the member catches up', async () => {
    // GET /users/me keeps answering the active subscription (members catches up seconds later).
    signInAs(mockSubscriber)
    await renderCancelPage()
    await userEvent.click(screen.getByRole('button', { name: copy.action }))
    await userEvent.click(screen.getByRole('button', { name: membershipCopy.cancelDialog.confirm }))

    await userEvent.click(await screen.findByRole('link', { name: copy.toMembership }))

    await screen.findByRole('heading', { level: 1, name: membershipCopy.title })
    const accessUntil = formatDate('2027-01-15T03:00:00.000Z')
    expect(screen.getByText(membershipCopy.statuses.cancelled(accessUntil))).toBeVisible()
    expect(screen.getByText(membershipCopy.summary.syncing)).toBeVisible()
    expect(
      screen.queryByRole('button', { name: membershipCopy.actions.pause }),
    ).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: membershipCopy.actions.choosePlan })).toBeVisible()
  })

  it('explains a failed cancellation inside the dialog', async () => {
    server.use(
      http.delete('/api/v1/users/me/subscription', () =>
        HttpResponse.json(
          { errors: [{ code: 'payments_unavailable', description: 'x' }] },
          { status: 503 },
        ),
      ),
    )
    signInAs(mockSubscriber)
    await renderCancelPage()

    await userEvent.click(screen.getByRole('button', { name: copy.action }))
    await userEvent.click(screen.getByRole('button', { name: membershipCopy.cancelDialog.confirm }))

    expect(await screen.findByRole('alert')).toHaveTextContent(
      membershipCopy.errors.payments_unavailable,
    )
  })

  it('says there is nothing to cancel without a subscription', async () => {
    signInAs()
    const { container } = await renderCancelPage()

    expect(screen.getByText(copy.nothing)).toBeVisible()
    expect(screen.queryByRole('button', { name: copy.action })).not.toBeInTheDocument()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('sends visitors to sign in and back', async () => {
    renderApp(paths.membershipCancel)

    await expect.poll(() => auth0Mock.loginWithRedirect.mock.calls.length).toBe(1)
    expect(auth0Mock.loginWithRedirect).toHaveBeenCalledWith(
      expect.objectContaining({ appState: { returnTo: paths.membershipCancel } }),
    )
  })
})
