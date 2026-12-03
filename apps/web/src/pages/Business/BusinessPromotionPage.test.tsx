import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { axe } from 'vitest-axe'

import {
  promotionCopy as copy,
  redemptionLimitBadges,
  redemptionLimitLabels,
} from '@/data/es-AR/promotion'
import { plansCopy } from '@/data/es-AR/plans'
import { paths } from '@/data/paths'
import { clock } from '@/lib/clock'
import { cropToBlob, imageSize } from '@/lib/cropImage'
import { formatDate } from '@/lib/format'
import {
  mockBusiness,
  mockOwnPromotion,
  mockSubscriber,
  mockSubscription,
  mockUploadTicket,
} from '@/mocks/data'
import { server } from '@/mocks/server'
import type { MeResponse, OwnPromotionResponse } from '@/services/api-types'
import { renderApp, signInAs } from '@/test/renderApp'

// jsdom can't decode or draw images: the photo checks and the canvas crop are stubbed, and the
// cropper reports a 16:9 area of the photo as soon as it mounts.
vi.mock('@/lib/cropImage', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/lib/cropImage')>()),
  imageSize: vi.fn<typeof imageSize>(),
  cropToBlob: vi.fn<typeof cropToBlob>(),
}))

vi.mock('react-easy-crop', () => import('@/test/cropperStub'))

const form = copy.form
const cropped = new Blob(['cropped'], { type: 'image/jpeg' })
const photo = new File(['photo'], 'foto.png', { type: 'image/png' })

const owner: MeResponse = {
  ...mockSubscriber,
  plan: 'BUSINESS',
  subscription: { ...mockSubscription, plan: 'BUSINESS' },
}

// A promise the test settles, to hold a request open (for example while checking progress).
function deferred() {
  let settle: (() => void) | undefined
  const promise = new Promise<void>((resolve) => {
    settle = resolve
  })
  return { promise, resolve: () => settle?.() }
}

function apiError(status: number, code: string, field?: string) {
  return HttpResponse.json({ errors: [{ code, description: 'x', field }] }, { status })
}

function servePromotion(promotion: () => OwnPromotionResponse | null) {
  server.use(
    http.get('/api/v1/businesses/me', () =>
      HttpResponse.json({ content: mockBusiness, metadata: {} }),
    ),
    http.get('/api/v1/businesses/me/promotion', () => {
      const current = promotion()
      return current
        ? HttpResponse.json({ content: current, metadata: {} })
        : apiError(404, 'promotion_not_found')
    }),
  )
}

async function renderPage() {
  signInAs(owner)
  const view = renderApp(paths.businessPromotion)
  await screen.findByRole('heading', { level: 1, name: copy.title })
  return view
}

async function openCreateForm() {
  await userEvent.click(await screen.findByRole('button', { name: copy.empty.action }))
  return screen.findByLabelText(form.title)
}

async function cropPhoto() {
  await userEvent.upload(screen.getByLabelText(form.image), photo)
  expect(await screen.findByTestId('cropper')).toHaveAttribute('data-aspect', String(16 / 9))
  await userEvent.click(screen.getByRole('button', { name: copy.crop.confirm }))
  await waitFor(() => expect(screen.queryByTestId('cropper')).not.toBeInTheDocument())
}

beforeAll(async () => {
  await Promise.all([
    import('./BusinessPromotionPage'),
    import('@/components/sections/promotion/ImageCropper'),
    import('@/pages/Plans/PlansPage'),
  ])
})

beforeEach(() => {
  // 2026-12-02 12:00 in Buenos Aires.
  vi.spyOn(clock, 'now').mockReturnValue(Date.parse('2026-12-02T15:00:00.000Z'))
  vi.mocked(imageSize).mockResolvedValue({ width: 1600, height: 1200 })
  vi.mocked(cropToBlob).mockResolvedValue(cropped)
})

describe('BusinessPromotionPage', () => {
  it('checks every field before publishing', async () => {
    let posts = 0
    server.use(
      http.post('/api/v1/businesses/me/promotion', () => {
        posts += 1
        return apiError(500, 'server_error')
      }),
    )
    servePromotion(() => null)
    const { container } = await renderPage()
    expect(await screen.findByText(copy.empty.title)).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
    await openCreateForm()

    await userEvent.click(screen.getByRole('button', { name: form.publish }))

    expect(screen.getByLabelText(form.title)).toHaveFocus()
    expect(screen.getByText(form.titleInvalid)).toBeVisible()
    expect(screen.getByText(form.expiresAtInvalid)).toBeVisible()
    expect(screen.getByText(form.imageRequired)).toBeVisible()
    expect(screen.getByLabelText(form.expiresAt)).toHaveAttribute('max', '2027-12-01')
    expect(posts).toBe(0)
    expect(await axe(container)).toHaveNoViolations()
  })

  it('publishes the promotion, then uploads the cropped 16:9 photo with progress', async () => {
    let created: unknown
    let confirmed: unknown
    let current: OwnPromotionResponse | null = null
    const upload = deferred()
    server.use(
      http.post('/api/v1/businesses/me/promotion', async ({ request }) => {
        created = await request.json()
        current = { ...mockOwnPromotion, imageUrl: null }
        return HttpResponse.json({ content: current, metadata: {} }, { status: 201 })
      }),
      http.post('/api/dev/media/upload', async () => {
        await upload.promise
        return HttpResponse.json({ public_id: mockUploadTicket.fields.public_id })
      }),
      http.put('/api/v1/businesses/me/promotion/image', async ({ request }) => {
        confirmed = await request.json()
        return HttpResponse.json({ content: { imageUrl: mockOwnPromotion.imageUrl }, metadata: {} })
      }),
    )
    servePromotion(() => current)
    const { container } = await renderPage()
    await openCreateForm()

    await userEvent.type(screen.getByLabelText(form.title), ' 20% en panificados ')
    await userEvent.type(screen.getByLabelText(form.description), 'De lunes a viernes.')
    await userEvent.type(screen.getByLabelText(form.expiresAt), '2027-03-30')
    await userEvent.selectOptions(
      screen.getByRole('combobox', { name: form.redemptionLimit }),
      redemptionLimitLabels.ONCE_PER_DAY,
    )
    await cropPhoto()
    expect(cropToBlob).toHaveBeenCalledWith('blob:test', { x: 0, y: 150, width: 1600, height: 900 })
    const preview = screen.getByRole('region', { name: form.preview })
    expect(within(preview).getByRole('heading', { name: '20% en panificados' })).toBeVisible()
    expect(preview.querySelector('img')).toHaveAttribute('src', 'blob:test')
    expect(await axe(container)).toHaveNoViolations()

    await userEvent.click(screen.getByRole('button', { name: form.publish }))

    expect(await screen.findByRole('progressbar', { name: copy.upload.progress })).toBeVisible()
    expect(screen.getByRole('button', { name: form.publishing })).toBeDisabled()
    expect(await axe(container)).toHaveNoViolations()
    upload.resolve()

    expect(await screen.findByText(copy.upload.published)).toBeVisible()
    expect(created).toEqual({
      title: '20% en panificados',
      description: 'De lunes a viernes.',
      expiresAt: '2027-03-31T02:59:59.000Z',
      redemptionLimit: 'ONCE_PER_DAY',
    })
    expect(confirmed).toEqual({ storageId: mockUploadTicket.fields.public_id })
    expect(screen.getByText(copy.active.badge)).toBeVisible()
    expect(screen.queryByText(copy.active.noImage)).not.toBeInTheDocument()
  })

  it('keeps the published promotion and explains a rejected photo', async () => {
    let current: OwnPromotionResponse | null = null
    server.use(
      http.post('/api/v1/businesses/me/promotion', () => {
        current = { ...mockOwnPromotion, imageUrl: null }
        return HttpResponse.json({ content: current, metadata: {} }, { status: 201 })
      }),
      http.put('/api/v1/businesses/me/promotion/image', () => apiError(400, 'invalid_image')),
    )
    servePromotion(() => current)
    await renderPage()
    await openCreateForm()
    await userEvent.type(screen.getByLabelText(form.title), '2x1 en café')
    await userEvent.type(screen.getByLabelText(form.expiresAt), '2027-01-31')
    await cropPhoto()

    await userEvent.click(screen.getByRole('button', { name: form.publish }))

    expect(
      await screen.findByText(`${copy.upload.imageFailed} ${copy.errors.invalid_image}`),
    ).toBeVisible()
    expect(screen.getByText(copy.active.noImage)).toBeVisible()
  })

  it('explains that the business already has an active promotion', async () => {
    server.use(
      http.post('/api/v1/businesses/me/promotion', () => apiError(409, 'promotion_already_active')),
    )
    servePromotion(() => null)
    await renderPage()
    await openCreateForm()
    await userEvent.type(screen.getByLabelText(form.title), '2x1 en café')
    await userEvent.type(screen.getByLabelText(form.expiresAt), '2027-01-31')
    await cropPhoto()

    await userEvent.click(screen.getByRole('button', { name: form.publish }))

    expect(await screen.findByRole('alert')).toHaveTextContent(copy.errors.promotion_already_active)
  })

  it('explains a photo that fails to crop, and cancels the crop', async () => {
    vi.mocked(cropToBlob).mockRejectedValue(new Error('canvas'))
    servePromotion(() => null)
    await renderPage()
    await openCreateForm()
    await userEvent.upload(screen.getByLabelText(form.image), photo)
    await screen.findByTestId('cropper')

    await userEvent.click(screen.getByRole('button', { name: copy.crop.confirm }))
    expect(await screen.findByRole('alert')).toHaveTextContent(copy.crop.failed)
    const cropper = screen.getByRole('region', { name: copy.crop.title })
    await userEvent.click(within(cropper).getByRole('button', { name: copy.crop.cancel }))

    expect(screen.queryByTestId('cropper')).not.toBeInTheDocument()
  })

  it('rejects photos that are not images or too narrow', async () => {
    servePromotion(() => null)
    await renderPage()
    await openCreateForm()
    const user = userEvent.setup({ applyAccept: false })

    await user.upload(
      screen.getByLabelText(form.image),
      new File(['gif'], 'a.gif', { type: 'image/gif' }),
    )
    expect(screen.getByText(form.imageType)).toBeVisible()

    vi.mocked(imageSize).mockResolvedValue({ width: 640, height: 360 })
    await user.upload(screen.getByLabelText(form.image), photo)

    expect(await screen.findByText(form.imageTooSmall)).toBeVisible()
    expect(screen.getByLabelText(form.image)).toHaveAttribute('aria-invalid', 'true')
    expect(screen.queryByTestId('cropper')).not.toBeInTheDocument()
  })

  it('edits the active promotion without changing its photo', async () => {
    let body: unknown
    let current: OwnPromotionResponse = mockOwnPromotion
    server.use(
      http.put('/api/v1/businesses/me/promotion', async ({ request }) => {
        body = await request.json()
        current = { ...mockOwnPromotion, title: '25% en panificados' }
        return HttpResponse.json({ content: current, metadata: {} })
      }),
    )
    servePromotion(() => current)
    const { container } = await renderPage()
    expect(await screen.findByText(copy.oneActive)).toBeVisible()
    expect(screen.getByText(copy.active.views('1.234'))).toBeVisible()
    expect(screen.queryByText(copy.active.editedByAdmin)).not.toBeInTheDocument()
    expect(await axe(container)).toHaveNoViolations()

    await userEvent.click(screen.getByRole('button', { name: copy.active.edit }))
    const title = await screen.findByLabelText(form.title)
    expect(title).toHaveValue(mockOwnPromotion.title)
    expect(screen.getByLabelText(form.expiresAt)).toHaveValue('2027-03-30')
    await userEvent.clear(title)
    await userEvent.type(title, '25% en panificados')
    await userEvent.click(screen.getByRole('button', { name: form.save }))

    expect(await screen.findByText(copy.upload.saved)).toBeVisible()
    expect(body).toEqual({
      title: '25% en panificados',
      description: mockOwnPromotion.description,
      expiresAt: mockOwnPromotion.expiresAt,
      redemptionLimit: 'NONE',
    })
  })

  it('shows the limit per member and keeps it when editing', async () => {
    servePromotion(() => ({ ...mockOwnPromotion, redemptionLimit: 'ONCE_PER_PROMOTION' }))
    const { container } = await renderPage()

    expect(await screen.findByText(redemptionLimitBadges.ONCE_PER_PROMOTION)).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
    await userEvent.click(screen.getByRole('button', { name: copy.active.edit }))

    expect(await screen.findByRole('combobox', { name: form.redemptionLimit })).toHaveValue(
      'ONCE_PER_PROMOTION',
    )
  })

  it('tells the owner when the administration edited the promotion last', async () => {
    servePromotion(() => ({ ...mockOwnPromotion, lastEditedByAdmin: true }))
    const { container } = await renderPage()

    expect(await screen.findByText(copy.active.editedByAdmin)).toBeVisible()
    expect(screen.getByText(copy.active.editedByAdminNote)).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('deletes the promotion after confirming', async () => {
    let current: OwnPromotionResponse | null = mockOwnPromotion
    let deletions = 0
    server.use(
      http.delete('/api/v1/businesses/me/promotion', () => {
        deletions += 1
        current = null
        return new HttpResponse(null, { status: 204 })
      }),
    )
    servePromotion(() => current)
    await renderPage()

    await userEvent.click(await screen.findByRole('button', { name: copy.active.delete }))
    const dialog = screen.getByRole('dialog', { name: copy.deleteDialog.title })
    expect(within(dialog).getByRole('button', { name: copy.deleteDialog.cancel })).toHaveFocus()
    expect(await axe(document.body)).toHaveNoViolations()
    await userEvent.click(within(dialog).getByRole('button', { name: copy.deleteDialog.confirm }))

    expect(await screen.findByText(copy.deleteDialog.done)).toBeVisible()
    expect(await screen.findByText(copy.empty.title)).toBeVisible()
    expect(deletions).toBe(1)
  })

  it('tells when the last promotion ended', async () => {
    servePromotion(() => ({ ...mockOwnPromotion, status: 'ENDED' }))
    await renderPage()

    expect(
      await screen.findByText(copy.empty.ended(formatDate(mockOwnPromotion.expiresAt)), {
        exact: false,
      }),
    ).toBeVisible()
  })

  it('keeps a suspended business read-only', async () => {
    server.use(
      http.get('/api/v1/businesses/me', () =>
        HttpResponse.json({
          content: { ...mockBusiness, status: 'SUSPENDED', visible: false },
          metadata: {},
        }),
      ),
      http.get('/api/v1/businesses/me/promotion', () =>
        HttpResponse.json({ content: mockOwnPromotion, metadata: {} }),
      ),
    )
    const { container } = await renderPage()

    expect(await screen.findByText(copy.suspended)).toBeVisible()
    expect(await screen.findByText(copy.active.badge)).toBeVisible()
    expect(screen.queryByRole('button', { name: copy.active.edit })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: copy.active.delete })).not.toBeInTheDocument()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('asks owners without a business to register it first', async () => {
    await renderPage()

    expect(await screen.findByRole('link', { name: copy.register })).toHaveAttribute(
      'href',
      paths.businessRegister,
    )
  })

  it('sends members without a business plan to the plans', async () => {
    signInAs(mockSubscriber)
    const { router } = renderApp(paths.businessPromotion)

    expect(await screen.findByRole('heading', { level: 1, name: plansCopy.title })).toBeVisible()
    expect(router.state.location.pathname).toBe(paths.plans)
  })
})
