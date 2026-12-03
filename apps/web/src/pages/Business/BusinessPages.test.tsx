import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeAll, describe, expect, it } from 'vitest'
import { axe } from 'vitest-axe'

import { businessCopy as copy, businessDays } from '@/data/es-AR/business'
import { plansCopy } from '@/data/es-AR/plans'
import { paths } from '@/data/paths'
import { mockBusiness, mockMe, mockSubscriber, mockSubscription } from '@/mocks/data'
import { server } from '@/mocks/server'
import { BUSINESS_DAYS, type BusinessResponse, type MeResponse } from '@/services/api-types'
import { renderApp, signInAs } from '@/test/renderApp'

const form = copy.form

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
        : HttpResponse.json(
            { errors: [{ code: 'business_not_found', description: 'x' }] },
            { status: 404 },
          ),
    ),
  )
}

function apiError(status: number, code: string, field?: string) {
  return HttpResponse.json({ errors: [{ code, description: 'x', field }] }, { status })
}

async function renderPage(path: string, title: string) {
  const view = renderApp(path)
  await screen.findByRole('heading', { level: 1, name: title })
  return view
}

// Loads the lazy page chunks once, so the first test doesn't pay for their transform.
beforeAll(async () => {
  await Promise.all([
    import('./BusinessPage'),
    import('./BusinessRegisterPage'),
    import('./BusinessProfilePage'),
    import('@/pages/Plans/PlansPage'),
  ])
})

describe('BusinessPage', () => {
  it('explains how to add a business to members without a business plan', async () => {
    signInAs(mockSubscriber)
    const { container } = await renderPage(paths.business, copy.title)

    expect(await screen.findByRole('heading', { name: copy.noPlan.title })).toBeVisible()
    expect(screen.getByRole('link', { name: copy.noPlan.action })).toHaveAttribute(
      'href',
      paths.plans,
    )
    expect(await axe(container)).toHaveNoViolations()
  })

  it('invites owners with a business plan to register their business', async () => {
    signInAs(owner)
    await renderPage(paths.business, copy.title)

    expect(await screen.findByRole('link', { name: copy.registerCta.action })).toHaveAttribute(
      'href',
      paths.businessRegister,
    )
  })

  it('summarizes a visible business with its hours and an edit link', async () => {
    signInAs(owner)
    serveBusiness(mockBusiness)
    const { container } = await renderPage(paths.business, copy.title)

    expect(await screen.findByRole('heading', { name: mockBusiness.name })).toBeVisible()
    expect(screen.getByText(copy.summary.visible)).toBeVisible()
    expect(screen.getByText(mockBusiness.categoryName)).toBeVisible()
    expect(screen.getByText(businessDays.SUNDAY).nextSibling).toHaveTextContent(copy.summary.closed)
    expect(screen.getByRole('link', { name: copy.summary.edit })).toHaveAttribute(
      'href',
      paths.businessProfile,
    )
    expect(screen.getByRole('link', { name: copy.summary.promotion })).toHaveAttribute(
      'href',
      paths.businessPromotion,
    )
    expect(await axe(container)).toHaveNoViolations()
  })

  it('explains why the business is hidden once the business plan lapsed', async () => {
    signInAs({ ...mockMe, plan: 'BUSINESS', entitled: false })
    serveBusiness({ ...mockBusiness, visible: false })
    const { container } = await renderPage(paths.business, copy.title)

    expect(await screen.findByText(copy.summary.planLapsed)).toBeVisible()
    expect(screen.getByText(copy.summary.hidden)).toBeVisible()
    expect(screen.getByRole('link', { name: copy.summary.renew })).toHaveAttribute(
      'href',
      paths.plans,
    )
    expect(screen.queryByRole('link', { name: copy.summary.edit })).not.toBeInTheDocument()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('explains a suspended business', async () => {
    signInAs(owner)
    serveBusiness({ ...mockBusiness, status: 'SUSPENDED', visible: false })
    await renderPage(paths.business, copy.title)

    expect(await screen.findByText(copy.summary.suspended)).toBeVisible()
    expect(screen.queryByRole('link', { name: copy.summary.edit })).not.toBeInTheDocument()
  })

  it('shows an error with a retry when the business fails to load', async () => {
    signInAs(owner)
    server.use(http.get('/api/v1/businesses/me', () => new HttpResponse(null, { status: 500 })))
    await renderPage(paths.business, copy.title)

    expect(await screen.findByRole('alert', {}, { timeout: 3000 })).toHaveTextContent(
      copy.loadError,
    )
    expect(screen.getByRole('button', { name: copy.retry })).toBeVisible()
  })
})

async function fillBusinessForm() {
  await userEvent.type(screen.getByLabelText(form.name), mockBusiness.name)
  await userEvent.selectOptions(
    screen.getByLabelText(form.category),
    await screen.findByRole('option', { name: mockBusiness.categoryName }),
  )
  await userEvent.type(screen.getByLabelText(form.address), mockBusiness.address)
  await userEvent.type(screen.getByLabelText(form.phone), mockBusiness.phone)
  await userEvent.type(screen.getByLabelText(businessDays.MONDAY), '8 a 13')
  for (const day of BUSINESS_DAYS.slice(1)) {
    await userEvent.click(screen.getByRole('checkbox', { name: form.closedOn(businessDays[day]) }))
  }
}

describe('BusinessRegisterPage', () => {
  const title = copy.registerPage.title

  it('checks every field before submitting', async () => {
    let posts = 0
    server.use(
      http.post('/api/v1/businesses', () => {
        posts += 1
        return new HttpResponse(null, { status: 500 })
      }),
    )
    signInAs(owner)
    const { container } = await renderPage(paths.businessRegister, title)
    await screen.findByLabelText(form.name)

    await userEvent.type(screen.getByLabelText(form.phone), 'abc')
    await userEvent.click(screen.getByRole('button', { name: copy.registerPage.submit }))

    expect(screen.getByLabelText(form.name)).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByLabelText(form.name)).toHaveFocus()
    expect(screen.getByText(form.nameInvalid)).toBeVisible()
    expect(screen.getByText(form.categoryInvalid)).toBeVisible()
    expect(screen.getByText(form.addressInvalid)).toBeVisible()
    expect(screen.getByText(form.phoneInvalid)).toBeVisible()
    expect(screen.getAllByText(form.hoursInvalid)).toHaveLength(BUSINESS_DAYS.length)
    expect(posts).toBe(0)
    expect(await axe(container)).toHaveNoViolations()
  })

  it('registers the business and shows it', async () => {
    let body: unknown
    let registered = false
    server.use(
      http.post('/api/v1/businesses', async ({ request }) => {
        body = await request.json()
        registered = true
        return HttpResponse.json({ content: mockBusiness, metadata: {} }, { status: 201 })
      }),
      http.get('/api/v1/businesses/me', () =>
        registered
          ? HttpResponse.json({ content: mockBusiness, metadata: {} })
          : apiError(404, 'business_not_found'),
      ),
    )
    signInAs(owner)
    const { router } = await renderPage(paths.businessRegister, title)
    await screen.findByLabelText(form.name)

    await fillBusinessForm()
    await userEvent.click(screen.getByRole('button', { name: copy.registerPage.submit }))

    expect(await screen.findByText(copy.registerPage.done)).toBeVisible()
    expect(router.state.location.pathname).toBe(paths.business)
    expect(await screen.findByRole('heading', { name: mockBusiness.name })).toBeVisible()
    expect(body).toEqual({
      name: mockBusiness.name,
      categoryId: mockBusiness.categoryId,
      address: mockBusiness.address,
      phone: mockBusiness.phone,
      hours: { MONDAY: '8 a 13' },
    })
  })

  it('shows the API validation errors on their fields', async () => {
    server.use(
      http.post('/api/v1/businesses', () =>
        HttpResponse.json(
          {
            errors: [
              { code: 'invalid_field', description: 'x', field: 'phone' },
              { code: 'invalid_field', description: 'x', field: 'hours[MONDAY]' },
            ],
          },
          { status: 400 },
        ),
      ),
    )
    signInAs(owner)
    const { container } = await renderPage(paths.businessRegister, title)
    await screen.findByLabelText(form.name)

    await fillBusinessForm()
    await userEvent.click(screen.getByRole('button', { name: copy.registerPage.submit }))

    expect(await screen.findByText(form.phoneInvalid)).toBeVisible()
    expect(screen.getByText(form.hoursServer)).toBeVisible()
    expect(screen.getByRole('alert')).toHaveTextContent(form.validation)
    expect(await axe(container)).toHaveNoViolations()
  })

  it('explains that the owner already registered a business', async () => {
    server.use(http.post('/api/v1/businesses', () => apiError(409, 'business_already_registered')))
    signInAs(owner)
    await renderPage(paths.businessRegister, title)
    await screen.findByLabelText(form.name)

    await fillBusinessForm()
    await userEvent.click(screen.getByRole('button', { name: copy.registerPage.submit }))

    expect(await screen.findByRole('alert')).toHaveTextContent(
      copy.errors.business_already_registered,
    )
  })

  it('links to the registered business instead of a second form', async () => {
    signInAs(owner)
    serveBusiness(mockBusiness)
    await renderPage(paths.businessRegister, title)

    expect(await screen.findByText(copy.registerPage.alreadyRegistered)).toBeVisible()
    expect(screen.queryByLabelText(form.name)).not.toBeInTheDocument()
  })

  it('sends members without a business plan to the plans', async () => {
    signInAs(mockSubscriber)
    const { router } = renderApp(paths.businessRegister)

    expect(await screen.findByRole('heading', { level: 1, name: plansCopy.title })).toBeVisible()
    expect(router.state.location.pathname).toBe(paths.plans)
  })
})

describe('BusinessProfilePage', () => {
  const title = copy.profilePage.title

  it('edits the saved profile', async () => {
    let body: unknown
    server.use(
      http.put('/api/v1/businesses/me', async ({ request }) => {
        body = await request.json()
        return HttpResponse.json({ content: { ...mockBusiness, name: 'Panadería Centro' } })
      }),
    )
    signInAs(owner)
    serveBusiness(mockBusiness)
    const { container } = await renderPage(paths.businessProfile, title)
    const name = await screen.findByLabelText(form.name)
    expect(name).toHaveValue(mockBusiness.name)
    expect(screen.getByRole('checkbox', { name: form.closedOn(businessDays.SUNDAY) })).toBeChecked()
    expect(screen.getByLabelText(businessDays.SUNDAY)).toBeDisabled()

    await userEvent.clear(name)
    await userEvent.type(name, 'Panadería Centro')
    await userEvent.click(screen.getByRole('button', { name: copy.profilePage.submit }))

    expect(await screen.findByText(copy.profilePage.done)).toBeVisible()
    expect(body).toEqual({
      name: 'Panadería Centro',
      categoryId: mockBusiness.categoryId,
      address: mockBusiness.address,
      phone: mockBusiness.phone,
      hours: mockBusiness.hours,
    })
    expect(await axe(container)).toHaveNoViolations()
  })

  it('explains a conflicting edit', async () => {
    server.use(http.put('/api/v1/businesses/me', () => apiError(409, 'concurrent_update')))
    signInAs(owner)
    serveBusiness(mockBusiness)
    await renderPage(paths.businessProfile, title)
    await screen.findByLabelText(form.name)

    await userEvent.click(screen.getByRole('button', { name: copy.profilePage.submit }))

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.errors.concurrent_update)
  })

  it('keeps a suspended business read-only', async () => {
    signInAs(owner)
    serveBusiness({ ...mockBusiness, status: 'SUSPENDED', visible: false })
    const { container } = await renderPage(paths.businessProfile, title)

    expect(await screen.findByLabelText(form.name)).toBeDisabled()
    expect(screen.getByText(copy.summary.suspended)).toBeVisible()
    expect(screen.getByRole('button', { name: copy.profilePage.submit })).toBeDisabled()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('links to the registration when there is no business yet', async () => {
    signInAs(owner)
    await renderPage(paths.businessProfile, title)

    expect(await screen.findByRole('link', { name: copy.profilePage.register })).toHaveAttribute(
      'href',
      paths.businessRegister,
    )
  })
})
