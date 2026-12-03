import { screen } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { beforeAll, describe, expect, it } from 'vitest'
import { axe } from 'vitest-axe'

import { businessDays } from '@/data/es-AR/business'
import { discoveryCopy } from '@/data/es-AR/discovery'
import { plansCopy } from '@/data/es-AR/plans'
import { redemptionLimitBadges } from '@/data/es-AR/promotion'
import { paths, promotionPath } from '@/data/paths'
import { formatDate } from '@/lib/format'
import { mockBusiness, mockPromotionDetail, mockPromotions, mockSubscriber } from '@/mocks/data'
import { server } from '@/mocks/server'
import { renderApp, signInAs } from '@/test/renderApp'

const copy = discoveryCopy.detail
const summary = mockPromotions[0]!
const detail = mockPromotionDetail(summary)

// Loads the lazy page chunks once, so the first test doesn't pay for their transform.
beforeAll(async () => {
  await Promise.all([import('./PromotionPage'), import('@/pages/Plans/PlansPage')])
})

describe('PromotionPage', () => {
  it('shows the promotion with how to reach the business and the credential note', async () => {
    signInAs(mockSubscriber)
    const { container } = renderApp(promotionPath(summary.id))

    expect(await screen.findByRole('heading', { level: 1, name: detail.title })).toBeVisible()
    expect(screen.getByText(detail.description)).toBeVisible()
    expect(screen.getByText(copy.expires(formatDate(detail.expiresAt)))).toBeVisible()
    const map = screen.getByRole('link', { name: copy.openMap(mockBusiness.address) })
    expect(map).toHaveAttribute('href', expect.stringContaining('Av.%20San%20Mart%C3%ADn%20123'))
    expect(map).toHaveAttribute('target', '_blank')
    expect(map).toHaveAttribute('rel', 'noopener noreferrer')
    expect(screen.getByRole('link', { name: copy.call(mockBusiness.phone) })).toHaveAttribute(
      'href',
      'tel:+543434001234',
    )
    expect(screen.getByText(businessDays.SUNDAY).nextSibling).toHaveTextContent(copy.closed)
    expect(screen.getByRole('heading', { name: copy.redeemTitle })).toBeVisible()
    expect(screen.getByRole('link', { name: copy.showCredential })).toHaveAttribute(
      'href',
      paths.credential,
    )
    const image = container.querySelector('article img')
    expect(image).toHaveAttribute('fetchpriority', 'high')
    expect(image).toHaveAttribute('width', '1200')
    expect(screen.getByRole('link', { name: copy.back })).toHaveAttribute('href', paths.home)
    expect(document.title).toBe(copy.documentTitle(detail.title))
    expect(await axe(container)).toHaveNoViolations()
  })

  it('shows the limit per member when the promotion has one', async () => {
    server.use(
      http.get('/api/v1/promotions/:promotionId', () =>
        HttpResponse.json({
          content: { ...detail, redemptionLimit: 'ONCE_PER_DAY' },
          metadata: {},
        }),
      ),
    )
    signInAs(mockSubscriber)
    const { container } = renderApp(promotionPath(summary.id))

    expect(await screen.findByText(redemptionLimitBadges.ONCE_PER_DAY)).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('says a hidden or expired promotion is no longer available', async () => {
    signInAs(mockSubscriber)
    const { container } = renderApp(promotionPath('pro_vencida'))

    expect(await screen.findByRole('heading', { level: 1, name: copy.notFound })).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('shows an error with a retry when the promotion fails to load', async () => {
    server.use(
      http.get('/api/v1/promotions/:promotionId', () => new HttpResponse(null, { status: 500 })),
    )
    signInAs(mockSubscriber)
    renderApp(promotionPath(summary.id))

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.loadError)
    expect(screen.getByRole('button', { name: copy.retry })).toBeVisible()
  })

  it('links the plans when the API says the membership ended', async () => {
    server.use(
      http.get('/api/v1/promotions/:promotionId', () =>
        HttpResponse.json(
          { errors: [{ code: 'subscription_required', description: 'x' }] },
          { status: 403 },
        ),
      ),
    )
    signInAs(mockSubscriber)
    renderApp(promotionPath(summary.id))

    expect(
      await screen.findByRole('heading', {
        level: 1,
        name: discoveryCopy.subscriptionRequired.title,
      }),
    ).toBeVisible()
  })

  it('sends members without a membership to the plans', async () => {
    signInAs()
    const { router } = renderApp(promotionPath(summary.id))

    expect(await screen.findByRole('heading', { level: 1, name: plansCopy.title })).toBeVisible()
    expect(router.state.location.pathname).toBe(paths.plans)
  })
})
