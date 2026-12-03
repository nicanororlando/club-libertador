import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it, vi } from 'vitest'
import { axe } from 'vitest-axe'

import { membershipCopy } from '@/data/es-AR/membership'
import { plansCopy } from '@/data/es-AR/plans'
import { paths } from '@/data/paths'
import { browserLocation } from '@/lib/browserLocation'
import { mockPlans, mockSubscriber } from '@/mocks/data'
import { mockCheckoutUrl } from '@/mocks/handlers'
import { server } from '@/mocks/server'
import { auth0Mock } from '@/test/auth0Mock'
import { renderApp, signInAs } from '@/test/renderApp'

const business = mockPlans[1]!

async function renderPlans() {
  const view = renderApp(paths.plans)
  await screen.findByRole('heading', { level: 2, name: business.displayName })
  return view
}

function planCard(name: string) {
  return within(screen.getByRole('heading', { level: 2, name }).closest('li')!)
}

describe('PlansPage', () => {
  it('shows a loading state while the plans load', async () => {
    server.use(http.get('/api/v1/plans', () => new Promise<never>(() => undefined)))

    const { container } = renderApp(paths.plans)

    expect(await screen.findByText(plansCopy.loading)).toBeInTheDocument()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('shows an error with a retry when the plans fail to load', async () => {
    let calls = 0
    server.use(
      http.get('/api/v1/plans', () => {
        calls += 1
        return calls <= 2
          ? new HttpResponse(null, { status: 500 })
          : HttpResponse.json({ content: mockPlans, metadata: {} })
      }),
    )
    const { container } = renderApp(paths.plans)

    expect(await screen.findByRole('alert', {}, { timeout: 3000 })).toHaveTextContent(
      plansCopy.error,
    )
    expect(await axe(container)).toHaveNoViolations()
    await userEvent.click(screen.getByRole('button', { name: plansCopy.retry }))

    expect(
      await screen.findByRole('heading', { level: 2, name: business.displayName }),
    ).toBeVisible()
  })

  it('lists the plans in order with prices, features and the highlighted badge', async () => {
    const { container } = await renderPlans()

    const names = screen.getAllByRole('heading', { level: 2 }).map((h) => h.textContent)
    expect(names).toEqual(mockPlans.map((plan) => plan.displayName))
    const card = planCard(business.displayName)
    expect(card.getByText(/9\.900/)).toBeVisible()
    expect(card.getByText(plansCopy.highlighted)).toBeVisible()
    expect(card.getByText(business.features[0]!)).toBeVisible()
    expect(planCard('Customer').queryByText(plansCopy.highlighted)).not.toBeInTheDocument()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('shows the free months to visitors', async () => {
    await renderPlans()

    expect(planCard('Customer').getByText('1 mes gratis')).toBeVisible()
    expect(planCard('Business').getByText('2 meses gratis')).toBeVisible()
  })

  it('shows the free months to members who have not used their trial', async () => {
    signInAs({ trialAvailable: true })
    await renderPlans()

    expect(await screen.findByText('1 mes gratis')).toBeVisible()
    expect(screen.getAllByText('2 meses gratis')).toHaveLength(2)
  })

  it('hides the free months from members who used their trial', async () => {
    signInAs({ trialAvailable: false })
    await renderPlans()

    await screen.findByRole('button', { name: plansCopy.chooseLabel(business.displayName) })
    expect(screen.queryByText('1 mes gratis')).not.toBeInTheDocument()
    expect(screen.queryByText('2 meses gratis')).not.toBeInTheDocument()
  })

  it('signs visitors in and returns them to the chosen plan', async () => {
    await renderPlans()

    await userEvent.click(
      screen.getByRole('button', { name: plansCopy.chooseLabel(business.displayName) }),
    )

    expect(auth0Mock.loginWithRedirect).toHaveBeenCalledWith(
      expect.objectContaining({ appState: { returnTo: '/planes?plan=BUSINESS' } }),
    )
  })

  it('sends members to pay the chosen plan with Mercado Pago', async () => {
    const assign = vi.spyOn(browserLocation, 'assign').mockImplementation(() => undefined)
    let body: unknown
    server.use(
      http.post('/api/v1/users/me/subscription/checkout', async ({ request }) => {
        body = await request.json()
        return HttpResponse.json(
          { content: { checkoutId: 'chk_01', checkoutUrl: mockCheckoutUrl }, metadata: {} },
          { status: 201 },
        )
      }),
    )
    signInAs()
    await renderPlans()

    await userEvent.click(
      await screen.findByRole('button', { name: plansCopy.chooseLabel(business.displayName) }),
    )

    await expect.poll(() => assign.mock.calls).toEqual([[mockCheckoutUrl]])
    expect(body).toEqual({ plan: 'BUSINESS' })
  })

  it('explains that Mercado Pago is not answering', async () => {
    server.use(
      http.post('/api/v1/users/me/subscription/checkout', () =>
        HttpResponse.json(
          { errors: [{ code: 'payments_unavailable', description: 'x' }] },
          { status: 503 },
        ),
      ),
    )
    signInAs()
    const { container } = await renderPlans()

    await userEvent.click(
      await screen.findByRole('button', { name: plansCopy.chooseLabel(business.displayName) }),
    )

    expect(await planCard(business.displayName).findByRole('alert')).toHaveTextContent(
      membershipCopy.errors.payments_unavailable,
    )
    expect(await axe(container)).toHaveNoViolations()
  })

  it('never follows a checkout URL outside Mercado Pago or the app', async () => {
    const assign = vi.spyOn(browserLocation, 'assign').mockImplementation(() => undefined)
    server.use(
      http.post('/api/v1/users/me/subscription/checkout', () =>
        HttpResponse.json(
          {
            content: { checkoutId: 'chk_01', checkoutUrl: 'http://example.test/pay' },
            metadata: {},
          },
          { status: 201 },
        ),
      ),
    )
    signInAs()
    await renderPlans()

    await userEvent.click(
      await screen.findByRole('button', { name: plansCopy.chooseLabel(business.displayName) }),
    )

    expect(await screen.findByRole('alert')).toHaveTextContent(membershipCopy.errors.default)
    expect(assign).not.toHaveBeenCalled()
  })

  it("marks the member's current plan and offers the others as a plan change", async () => {
    signInAs(mockSubscriber)
    const { container } = await renderPlans()

    const current = await screen.findByRole('button', {
      name: `Elegir plan Customer: ${plansCopy.currentPlan}`,
    })
    expect(current).toBeDisabled()
    expect(
      screen.getByRole('button', { name: plansCopy.chooseLabel(business.displayName) }),
    ).toBeEnabled()
    expect(await axe(container)).toHaveNoViolations()
  })
})
