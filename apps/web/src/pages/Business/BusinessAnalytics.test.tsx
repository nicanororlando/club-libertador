import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { axe } from 'vitest-axe'

import { businessCopy } from '@/data/es-AR/business'
import { insightsCopy } from '@/data/es-AR/insights'
import { paths } from '@/data/paths'
import { mockBusiness, mockBusinessAnalytics, mockSubscriber, mockSubscription } from '@/mocks/data'
import { server } from '@/mocks/server'
import type { MeResponse } from '@/services/api-types'
import { renderApp, signInAs } from '@/test/renderApp'

const copy = insightsCopy.analytics

const owner: MeResponse = {
  ...mockSubscriber,
  plan: 'BUSINESS',
  subscription: { ...mockSubscription, plan: 'BUSINESS' },
}

function serveBusiness() {
  server.use(
    http.get('/api/v1/businesses/me', () =>
      HttpResponse.json({ content: mockBusiness, metadata: {} }),
    ),
  )
}

async function renderBusiness() {
  signInAs(owner)
  serveBusiness()
  const view = renderApp(paths.business)
  await screen.findByRole('heading', { level: 2, name: mockBusiness.name })
  return view
}

function figure(label: string) {
  return screen.getByText(label).nextElementSibling
}

describe('owner analytics on /comercio', () => {
  it('shows the redemptions today, in 7 and 30 days, the views, the chart and its data table', async () => {
    const { container } = await renderBusiness()

    const section = await screen.findByRole('region', { name: copy.title })
    await within(section).findByText(copy.today)
    expect(figure(copy.today)).toHaveTextContent('3')
    expect(figure(copy.last7Days)).toHaveTextContent('18')
    expect(figure(copy.last30Days)).toHaveTextContent('64')
    expect(figure(copy.views)).toHaveTextContent('1.234')
    const total = mockBusinessAnalytics.daily.reduce((sum, day) => sum + day.count, 0)
    expect(within(section).getByRole('img', { name: copy.chartLabel(String(total)) })).toBeVisible()
    expect(container.querySelectorAll('svg rect[height]').length).toBeGreaterThan(1)
    expect(await axe(container)).toHaveNoViolations()

    await userEvent.click(within(section).getByText(copy.showData))

    const table = within(section).getByRole('table', { name: copy.tableCaption })
    expect(within(table).getAllByRole('row')).toHaveLength(31)
    expect(within(table).getByRole('rowheader', { name: '2 dic' })).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('says when there is no promotion to count views for', async () => {
    server.use(
      http.get('/api/v1/businesses/me/analytics', () =>
        HttpResponse.json({
          content: { ...mockBusinessAnalytics, promotion: null },
          metadata: {},
        }),
      ),
    )
    await renderBusiness()

    expect(await screen.findByText(copy.noPromotion)).toBeVisible()
  })

  it('fails on its own and retries, keeping the business', async () => {
    let failing = true
    server.use(
      http.get('/api/v1/businesses/me/analytics', () =>
        failing
          ? HttpResponse.json(
              { errors: [{ code: 'server_error', description: 'x' }] },
              { status: 500 },
            )
          : HttpResponse.json({ content: mockBusinessAnalytics, metadata: {} }),
      ),
    )
    const { container } = await renderBusiness()

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.loadError)
    expect(screen.getByRole('link', { name: businessCopy.summary.devices })).toHaveAttribute(
      'href',
      paths.businessDevices,
    )
    expect(await axe(container)).toHaveNoViolations()
    failing = false
    await userEvent.click(screen.getByRole('button', { name: copy.retry }))

    expect(await screen.findByText(copy.today)).toBeVisible()
  })
})
