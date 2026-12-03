import { http, HttpResponse } from 'msw'

import type {
  AdminMemberSummary,
  AdminPromotionCreateRequest,
  BusinessRequest,
  CategoryRequest,
  ComplimentaryRequest,
  DevSignInRequest,
  DevSignUpRequest,
  PreferencesRequest,
  PromotionRequest,
  RedemptionRequest,
  SuspendBusinessRequest,
} from '@/services/api-types'
import type { RuntimeConfig } from '@/services/config'
import { EXPORT_FILENAME } from '@/services/users'

import {
  mockAdminBusinesses,
  mockAdminMemberDetail,
  mockAdminMembers,
  mockAdminPromotions,
  mockAdminRedemptions,
  mockBillingSubscription,
  mockBusiness,
  mockBusinessAnalytics,
  mockCatalogStats,
  mockCategories,
  mockCredential,
  mockCurrentDevice,
  mockDevices,
  mockDevPreapproval,
  mockDevAccount,
  mockDevToken,
  mockExport,
  mockMe,
  mockMemberStats,
  mockOwnPromotion,
  mockPairingCode,
  mockPayments,
  mockPlans,
  mockPreferences,
  mockPromotionDetail,
  mockPromotions,
  mockPushPublicKey,
  mockPushSubscription,
  mockRedemptionResult,
  mockRedemptionStats,
  mockUploadTicket,
} from './data'

export const mockRuntimeConfig: RuntimeConfig = {
  auth0Domain: '',
  auth0ClientId: '',
  auth0Audience: '',
  environment: 'local',
  launchMode: 'LIVE',
}

const accepted = () => new HttpResponse(null, { status: 202 })
const noContent = () => new HttpResponse(null, { status: 204 })

const apiError = (status: number, code: string) =>
  HttpResponse.json({ errors: [{ code, description: code }] }, { status })

const devToken = (status = 200) =>
  HttpResponse.json({ content: mockDevToken, metadata: {} }, { status })

// The local identity provider (DEC-010): no session until someone signs in; the demo account
// signs in with its password and can't be created again.
const devAuthHandlers = [
  http.post('/api/dev-auth/session', () => apiError(401, 'no_session')),
  http.post('/api/dev-auth/sign-in', async ({ request }) => {
    const body = (await request.json()) as Partial<DevSignInRequest>
    const valid = body.email === mockDevAccount.email && body.password === mockDevAccount.password
    return valid ? devToken() : apiError(401, 'invalid_credentials')
  }),
  http.post('/api/dev-auth/sign-up', async ({ request }) => {
    const body = (await request.json()) as Partial<DevSignUpRequest>
    return body.email === mockDevAccount.email ? apiError(409, 'email_taken') : devToken(201)
  }),
  http.post('/api/dev-auth/sign-out', noContent),
]

const searchKey = (value: string) =>
  value
    .normalize('NFD')
    .replaceAll(/\p{Diacritic}/gu, '')
    .toLowerCase()

function matchesStatus(member: AdminMemberSummary, status: string | null): boolean {
  if (!status) return true
  if (status === 'COMPLIMENTARY') return member.complimentaryUntil !== null
  if (status === 'NONE') return member.subscriptionStatus === null
  return member.subscriptionStatus === status
}

function findAdminMember(memberId: unknown) {
  return mockAdminMembers.find((member) => member.id === memberId)
}

// The members admin API (spec 11): prefix search on name or email, status filter and paging.
const adminHandlers = [
  http.get('/api/v1/admin/stats/members', () =>
    HttpResponse.json({ content: mockMemberStats, metadata: {} }),
  ),
  http.get('/api/v1/admin/members', ({ request }) => {
    const params = new URL(request.url).searchParams
    const q = searchKey(params.get('q') ?? '')
    const offset = Number(params.get('offset') ?? 0)
    const limit = Number(params.get('limit') ?? 20)
    const found = mockAdminMembers.filter(
      (member) =>
        (searchKey(member.displayName).startsWith(q) || member.email.startsWith(q)) &&
        matchesStatus(member, params.get('status')),
    )
    const page = found.slice(offset, offset + limit)
    return HttpResponse.json({
      content: page,
      metadata: {
        contentItemCount: page.length,
        pagination: { offset, limit, total: found.length },
      },
    })
  }),
  http.get('/api/v1/admin/members/:memberId', ({ params }) => {
    const member = findAdminMember(params.memberId)
    if (!member) return apiError(404, 'member_not_found')
    return HttpResponse.json({ content: mockAdminMemberDetail(member), metadata: {} })
  }),
  http.post('/api/v1/admin/members/:memberId/complimentary', async ({ params, request }) => {
    const member = findAdminMember(params.memberId)
    if (!member) return apiError(404, 'member_not_found')
    const body = (await request.json()) as ComplimentaryRequest
    const granted = {
      ...member,
      plan: body.plan,
      entitled: true,
      complimentaryUntil: '2027-06-01T03:00:00.000Z',
    }
    return HttpResponse.json({ content: mockAdminMemberDetail(granted), metadata: {} })
  }),
  http.delete('/api/v1/admin/members/:memberId/complimentary', noContent),
  http.put('/api/v1/admin/members/:memberId/roles/admin', noContent),
  http.delete('/api/v1/admin/members/:memberId/roles/admin', noContent),
]

function findCategory(categoryId: unknown) {
  return mockCategories.find((category) => category.id === categoryId)
}

// Categories (spec 12): the list, and the admin create, update and delete.
const categoryHandlers = [
  http.get('/api/v1/categories', () =>
    HttpResponse.json(
      { content: mockCategories, metadata: { contentItemCount: mockCategories.length } },
      { headers: { 'Cache-Control': 'private, max-age=300' } },
    ),
  ),
  http.post('/api/v1/admin/categories', async ({ request }) => {
    const body = (await request.json()) as CategoryRequest
    const created = { id: 'cat_new', ...body }
    return HttpResponse.json({ content: created, metadata: {} }, { status: 201 })
  }),
  http.put('/api/v1/admin/categories/:categoryId', async ({ params, request }) => {
    if (!findCategory(params.categoryId)) return apiError(404, 'category_not_found')
    const body = (await request.json()) as CategoryRequest
    return HttpResponse.json({ content: { id: params.categoryId, ...body }, metadata: {} })
  }),
  http.delete('/api/v1/admin/categories/:categoryId', ({ params }) =>
    findCategory(params.categoryId) ? noContent() : apiError(404, 'category_not_found'),
  ),
]

const content = (value: unknown, status = 200) =>
  HttpResponse.json({ content: value, metadata: {} }, { status })

// Mercado Pago subscriptions (spec 09): the default member has no subscription to sync; the
// actions answer billing's updated subscription.
export const mockCheckoutUrl =
  'https://www.mercadopago.com.ar/subscriptions/checkout?preapproval_id=pre_01'

const billingHandlers = [
  http.post('/api/v1/users/me/subscription/checkout', () =>
    content({ checkoutId: 'chk_01', checkoutUrl: mockCheckoutUrl }, 201),
  ),
  http.post('/api/v1/users/me/subscription/sync', () => content(null)),
  http.post('/api/v1/users/me/subscription/pause', () =>
    content(mockBillingSubscription({ status: 'PAUSED', pausedUntil: '2027-02-02T03:00:00.000Z' })),
  ),
  http.post('/api/v1/users/me/subscription/resume', () => content(mockBillingSubscription())),
  http.delete('/api/v1/users/me/subscription', () =>
    content(
      mockBillingSubscription({ status: 'CANCELLED', accessUntil: '2027-01-15T03:00:00.000Z' }),
    ),
  ),
  http.get('/api/v1/users/me/payments', ({ request }) => {
    const params = new URL(request.url).searchParams
    const offset = Number(params.get('offset') ?? 0)
    const limit = Number(params.get('limit') ?? 20)
    const page = mockPayments.slice(offset, offset + limit)
    return HttpResponse.json({
      content: page,
      metadata: { pagination: { offset, limit, total: mockPayments.length } },
    })
  }),
]

// Business profile (spec 13): the default member hasn't registered a business.
const businessHandlers = [
  http.get('/api/v1/businesses/me', () => apiError(404, 'business_not_found')),
  http.post('/api/v1/businesses', async ({ request }) => {
    const body = (await request.json()) as BusinessRequest
    return content({ ...mockBusiness, ...body }, 201)
  }),
  http.put('/api/v1/businesses/me', async ({ request }) => {
    const body = (await request.json()) as BusinessRequest
    return content({ ...mockBusiness, ...body })
  }),
]

// The owner's promotion (spec 14): the default business has none yet; the image goes through a
// local upload ticket (DEC-010).
const promotionHandlers = [
  http.get('/api/v1/businesses/me/promotion', () => apiError(404, 'promotion_not_found')),
  http.post('/api/v1/businesses/me/promotion', async ({ request }) => {
    const body = (await request.json()) as PromotionRequest
    return content({ ...mockOwnPromotion, ...body, imageUrl: null, viewCount: 0 }, 201)
  }),
  http.put('/api/v1/businesses/me/promotion', async ({ request }) => {
    const body = (await request.json()) as PromotionRequest
    return content({ ...mockOwnPromotion, ...body })
  }),
  http.delete('/api/v1/businesses/me/promotion', noContent),
  http.post('/api/v1/businesses/me/promotion/image-uploads', () => content(mockUploadTicket, 201)),
  http.put('/api/v1/businesses/me/promotion/image', () =>
    content({ imageUrl: mockOwnPromotion.imageUrl }),
  ),
  http.post('/api/dev/media/upload', () =>
    HttpResponse.json({ public_id: mockUploadTicket.fields.public_id, format: 'jpg' }),
  ),
]

// Promotion discovery (spec 15): category filter, accent-insensitive search on the title and the
// business name, and paging.
const discoveryHandlers = [
  http.get('/api/v1/promotions', ({ request }) => {
    const params = new URL(request.url).searchParams
    const q = searchKey(params.get('q') ?? '')
    const categoryId = params.get('categoryId')
    const offset = Number(params.get('offset') ?? 0)
    const limit = Number(params.get('limit') ?? 20)
    const found = mockPromotions.filter(
      (promotion) =>
        (!categoryId || promotion.categoryId === categoryId) &&
        searchKey(`${promotion.title} ${promotion.businessName}`).includes(q),
    )
    const page = found.slice(offset, offset + limit)
    return HttpResponse.json({
      content: page,
      metadata: { pagination: { offset, limit, total: found.length } },
    })
  }),
  http.get('/api/v1/promotions/:promotionId', ({ params }) => {
    const summary = mockPromotions.find((promotion) => promotion.id === params.promotionId)
    return summary ? content(mockPromotionDetail(summary)) : apiError(404, 'promotion_not_found')
  }),
]

function findAdminBusiness(businessId: unknown) {
  return mockAdminBusinesses.find((business) => business.id === businessId)
}

function findAdminPromotion(promotionId: unknown) {
  return mockAdminPromotions.find((promotion) => promotion.id === promotionId)
}

function paged<Item>(request: Request, items: Item[]) {
  const params = new URL(request.url).searchParams
  const offset = Number(params.get('offset') ?? 0)
  const limit = Number(params.get('limit') ?? 20)
  const page = items.slice(offset, offset + limit)
  return HttpResponse.json({
    content: page,
    metadata: { contentItemCount: page.length, pagination: { offset, limit, total: items.length } },
  })
}

// Catalog moderation (spec 16): name prefix search and status filter on businesses, status and
// business filters on promotions; the writes answer the changed item.
const adminCatalogHandlers = [
  http.get('/api/v1/admin/stats/catalog', () => content(mockCatalogStats)),
  http.get('/api/v1/admin/businesses', ({ request }) => {
    const params = new URL(request.url).searchParams
    const q = searchKey(params.get('q') ?? '')
    const status = params.get('status')
    const found = mockAdminBusinesses.filter(
      (business) =>
        searchKey(business.name).startsWith(q) && (!status || business.status === status),
    )
    return paged(request, found)
  }),
  http.get('/api/v1/admin/businesses/:businessId', ({ params }) => {
    const business = findAdminBusiness(params.businessId)
    return business ? content(business) : apiError(404, 'business_not_found')
  }),
  http.put('/api/v1/admin/businesses/:businessId', async ({ params, request }) => {
    const business = findAdminBusiness(params.businessId)
    if (!business) return apiError(404, 'business_not_found')
    const body = (await request.json()) as BusinessRequest
    return content({ ...business, ...body })
  }),
  http.post('/api/v1/admin/businesses/:businessId/suspend', async ({ params, request }) => {
    const business = findAdminBusiness(params.businessId)
    if (!business) return apiError(404, 'business_not_found')
    const { reason } = (await request.json()) as SuspendBusinessRequest
    return content({
      ...business,
      status: 'SUSPENDED',
      visible: false,
      suspendedReason: reason,
      suspendedAt: '2026-12-02T15:00:00.000Z',
    })
  }),
  http.post('/api/v1/admin/businesses/:businessId/activate', ({ params }) => {
    const business = findAdminBusiness(params.businessId)
    if (!business) return apiError(404, 'business_not_found')
    return content({
      ...business,
      status: 'ACTIVE',
      visible: true,
      suspendedReason: null,
      suspendedAt: null,
    })
  }),
  http.get('/api/v1/admin/promotions', ({ request }) => {
    const params = new URL(request.url).searchParams
    const status = params.get('status')
    const businessId = params.get('businessId')
    const found = mockAdminPromotions.filter(
      (promotion) =>
        (!status || promotion.status === status) &&
        (!businessId || promotion.businessId === businessId),
    )
    return paged(request, found)
  }),
  http.post('/api/v1/admin/promotions', async ({ request }) => {
    const body = (await request.json()) as AdminPromotionCreateRequest
    const business = findAdminBusiness(body.businessId)
    if (!business) return apiError(404, 'business_not_found')
    return content(
      {
        ...mockAdminPromotions[0],
        ...body,
        id: 'pro_new',
        imageUrl: null,
        viewCount: 0,
        lastEditedByAdmin: true,
        businessName: business.name,
      },
      201,
    )
  }),
  http.put('/api/v1/admin/promotions/:promotionId', async ({ params, request }) => {
    const promotion = findAdminPromotion(params.promotionId)
    if (!promotion) return apiError(404, 'promotion_not_found')
    const body = (await request.json()) as PromotionRequest
    return content({ ...promotion, ...body, lastEditedByAdmin: true })
  }),
  http.delete('/api/v1/admin/promotions/:promotionId', ({ params }) =>
    findAdminPromotion(params.promotionId) ? noContent() : apiError(404, 'promotion_not_found'),
  ),
  http.post('/api/v1/admin/promotions/:promotionId/image-uploads', () =>
    content(mockUploadTicket, 201),
  ),
  http.put('/api/v1/admin/promotions/:promotionId/image', () =>
    content({ imageUrl: mockOwnPromotion.imageUrl }),
  ),
]

// The live credential (spec 17): the default member gets one; the not-entitled case is per test.
const credentialHandlers = [
  http.post('/api/v1/users/me/credential', () => content(mockCredential(), 201)),
]

const PAIRING_CODE_TTL_MS = 10 * 60_000

// Counter devices and redemption (spec 18): the owner's code lasts 10 minutes from now; this phone
// is paired by default (the unpaired case is per test) and every redemption is green.
const deviceHandlers = [
  http.post('/api/v1/businesses/me/devices/pairing-codes', () =>
    content(
      mockPairingCode({ expiresAt: new Date(Date.now() + PAIRING_CODE_TTL_MS).toISOString() }),
      201,
    ),
  ),
  http.get('/api/v1/businesses/me/devices', () => content(mockDevices)),
  http.delete('/api/v1/businesses/me/devices/:deviceId', ({ params }) =>
    mockDevices.some((device) => device.id === params.deviceId)
      ? noContent()
      : apiError(404, 'device_not_found'),
  ),
  http.post('/api/v1/devices', () =>
    content({ deviceId: 'dev_03', businessName: mockCurrentDevice.businessName }, 201),
  ),
  http.get('/api/v1/devices/me', () => content(mockCurrentDevice)),
  http.delete('/api/v1/devices/me', noContent),
  http.post('/api/v1/redemptions', async ({ request }) => {
    const body = (await request.json()) as Partial<RedemptionRequest>
    return content(mockRedemptionResult({ method: 'words' in body ? 'WORDS' : 'QR' }), 201)
  }),
]

// Redemption insights (spec 19): the owner's analytics, the admin report (business filter and
// paging) with its CSV, and the dashboard counts.
const insightsHandlers = [
  http.get('/api/v1/businesses/me/analytics', () => content(mockBusinessAnalytics)),
  http.get('/api/v1/admin/stats/redemptions', () => content(mockRedemptionStats)),
  http.get('/api/v1/admin/redemptions', ({ request }) => {
    const businessId = new URL(request.url).searchParams.get('businessId')
    const found = mockAdminRedemptions.filter(
      (redemption) => !businessId || redemption.businessId === businessId,
    )
    return paged(request, found)
  }),
  http.get('/api/v1/admin/redemptions/export', ({ request }) => {
    const params = new URL(request.url).searchParams
    const filename = `canjes-${params.get('from')}-${params.get('to')}.csv`
    return new HttpResponse('\uFEFFFecha;Comercio;Promoción;Socio;Método\n', {
      headers: {
        'Content-Type': 'text/csv; charset=utf-8',
        'Content-Disposition': `attachment; filename="${filename}"`,
      },
    })
  }),
]

// Preferences and push (spec 20): the defaults, a PUT answers what it got, push is configured.
const preferencesHandlers = [
  http.get('/api/v1/users/me/preferences', () => content(mockPreferences)),
  http.put('/api/v1/users/me/preferences', async ({ request }) =>
    content((await request.json()) as PreferencesRequest),
  ),
  http.get('/api/v1/push/public-key', () => content({ publicKey: mockPushPublicKey })),
  http.post('/api/v1/users/me/push-subscriptions', () => content(mockPushSubscription, 201)),
  http.delete('/api/v1/users/me/push-subscriptions', noContent),
]

// The local fake Mercado Pago checkout (DEC-010).
const devCheckoutHandlers = [
  http.get('/api/dev/mercado-pago/preapprovals/:id', () => content(mockDevPreapproval)),
  http.post('/api/dev/mercado-pago/preapprovals/:id/authorize', () =>
    content({ backUrl: mockDevPreapproval.backUrl }),
  ),
  http.post('/api/dev/mercado-pago/preapprovals/:id/reject', () =>
    content({ backUrl: mockDevPreapproval.backUrl }),
  ),
]

// Every API endpoint the app calls needs a handler here; unit tests fail on unhandled requests.
export const handlers = [
  ...devAuthHandlers,
  ...adminHandlers,
  ...categoryHandlers,
  ...billingHandlers,
  ...businessHandlers,
  ...promotionHandlers,
  ...discoveryHandlers,
  ...adminCatalogHandlers,
  ...credentialHandlers,
  ...deviceHandlers,
  ...insightsHandlers,
  ...preferencesHandlers,
  ...devCheckoutHandlers,
  http.get('/config.json', () => HttpResponse.json(mockRuntimeConfig)),
  http.get('/api/v1/plans', () =>
    HttpResponse.json({ content: mockPlans, metadata: { contentItemCount: mockPlans.length } }),
  ),
  http.get('/api/v1/users/me', () => HttpResponse.json({ content: mockMe, metadata: {} })),
  http.post('/api/v1/users/me/verification-email', accepted),
  http.get('/api/v1/users/me/export', () =>
    HttpResponse.json(mockExport, {
      headers: { 'Content-Disposition': `attachment; filename="${EXPORT_FILENAME}"` },
    }),
  ),
  http.delete('/api/v1/users/me', accepted),
  http.post('/api/v1/client-errors', accepted),
]
