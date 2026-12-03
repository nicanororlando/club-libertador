import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeAll, describe, expect, it } from 'vitest'
import { axe } from 'vitest-axe'

import { devCheckoutCopy as copy } from '@/data/es-AR/devCheckout'
import { notFound } from '@/data/es-AR/notFound'
import { devCheckoutPath, paths } from '@/data/paths'
import { formatDate } from '@/lib/format'
import { mockDevPreapproval } from '@/mocks/data'
import { server } from '@/mocks/server'
import { renderApp, signInAs, signInConfig } from '@/test/renderApp'

const preapprovalUrl = '/api/dev/mercado-pago/preapprovals/pre_01'

async function renderCheckout() {
  const me = signInAs()
  const view = renderApp(devCheckoutPath(mockDevPreapproval.id))
  await screen.findByRole('heading', { level: 1, name: copy.title })
  return { me, ...view }
}

function apiError(status: number, code: string) {
  return HttpResponse.json({ errors: [{ code, description: 'x' }] }, { status })
}

// Loads the lazy page chunks once, so the first test doesn't pay for their transform.
beforeAll(async () => {
  await import('./DevCheckoutPage')
})

describe('DevCheckoutPage', () => {
  it('shows the plan, the amount, the free months and the test card', async () => {
    let authorization: string | null = null
    server.use(
      http.get(preapprovalUrl, ({ request }) => {
        authorization = request.headers.get('Authorization')
        return HttpResponse.json({ content: mockDevPreapproval, metadata: {} })
      }),
    )
    const { me, container } = await renderCheckout()

    expect(await screen.findByText(mockDevPreapproval.planName)).toBeVisible()
    expect(screen.getByText(/9\.900 por mes/)).toBeVisible()
    expect(screen.getByText(copy.trial(formatDate(mockDevPreapproval.startDate)))).toBeVisible()
    expect(screen.getByText(copy.cardValue(me.displayName))).toBeVisible()
    expect(authorization).toMatch(/^Bearer /)
    expect(await axe(container)).toHaveNoViolations()
  })

  it.each([
    ['pays', copy.pay, 'authorize'],
    ['cancels', copy.cancel, 'reject'],
  ])('%s and returns to the membership page', async (_, button, action) => {
    let called = false
    server.use(
      http.post(`${preapprovalUrl}/${action}`, () => {
        called = true
        return HttpResponse.json({ content: { backUrl: mockDevPreapproval.backUrl }, metadata: {} })
      }),
    )
    const { router } = await renderCheckout()

    await userEvent.click(await screen.findByRole('button', { name: button }))

    await expect.poll(() => router.state.location.pathname).toBe(paths.membership)
    expect(router.state.location.search).toBe('?checkout=chk_01')
    expect(called).toBe(true)
  })

  it('explains a checkout that was already completed', async () => {
    server.use(
      http.post(`${preapprovalUrl}/authorize`, () => apiError(409, 'preapproval_not_pending')),
    )
    const { container } = await renderCheckout()

    await userEvent.click(await screen.findByRole('button', { name: copy.pay }))

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.errors.preapproval_not_pending)
    expect(await axe(container)).toHaveNoViolations()
  })

  it('links back to the membership page when the checkout is no longer pending', async () => {
    server.use(
      http.get(preapprovalUrl, () =>
        HttpResponse.json({
          content: { ...mockDevPreapproval, status: 'authorized' },
          metadata: {},
        }),
      ),
    )
    await renderCheckout()

    expect(await screen.findByText(copy.notPending)).toBeVisible()
    expect(screen.getByRole('link', { name: copy.toMembership })).toHaveAttribute(
      'href',
      paths.membership,
    )
    expect(screen.queryByRole('button', { name: copy.pay })).not.toBeInTheDocument()
  })

  it('explains an unknown checkout', async () => {
    server.use(http.get(preapprovalUrl, () => apiError(404, 'preapproval_not_found')))
    await renderCheckout()

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.errors.preapproval_not_found)
  })

  it('does not exist outside the local environment', async () => {
    signInAs()
    renderApp(devCheckoutPath(mockDevPreapproval.id), {
      config: { ...signInConfig, environment: 'n2a' },
    })

    expect(await screen.findByRole('heading', { level: 1, name: notFound.title })).toBeVisible()
  })
})
