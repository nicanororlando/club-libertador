import type { Page, Route } from '@playwright/test'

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
  mockDevAccount,
  mockMe,
  mockMemberStats,
  mockOwnPromotion,
  mockPayments,
  mockPlans as plans,
  mockPairingCode,
  mockPreferences,
  mockPromotionDetail,
  mockPromotions,
  mockPushPublicKey,
  mockPushSubscription,
  mockRedemptionResult,
  mockRedemptionStats,
  mockUploadTicket,
} from '@/mocks/data'
import type {
  AdminBusinessResponse,
  AdminPromotionCreateRequest,
  AdminPromotionResponse,
  BusinessRequest,
  BusinessResponse,
  CategoryRequest,
  CategoryResponse,
  CurrentDeviceResponse,
  DeviceResponse,
  MeResponse,
  OwnPromotionResponse,
  PlanCode,
  PreferencesRequest,
  PreferencesResponse,
  PromotionRequest,
  PushSubscriptionRequest,
  SubscriptionResponse,
} from '@/services/api-types'
import type { RuntimeConfig } from '@/services/config'

import { solidPng } from './images'

// MSW doesn't run in e2e: these helpers answer the app's requests with page.route().

const appOrigin = 'http://localhost:4173'

// The n2a tenant's custom domain, which the CSP in public/_headers allows.
export const auth0Domain = 'auth.n2a.clublibertador.com'

const baseConfig: RuntimeConfig = {
  auth0Domain: '',
  auth0ClientId: '',
  auth0Audience: '',
  environment: 'e2e',
  launchMode: 'LIVE',
}

export const signInConfig: RuntimeConfig = {
  ...baseConfig,
  auth0Domain,
  auth0ClientId: 'e2e-web-client',
  auth0Audience: 'https://n2a.clublibertador.com/api',
}

// The local development environment, signing in with the API's local identity provider (DEC-010).
export const localConfig: RuntimeConfig = {
  ...baseConfig,
  environment: 'local',
  identityProvider: 'local',
}

// The default for every test (fixtures.ts): no sign-in configured, whatever public/config.json says.
export async function mockConfig(page: Page, config: Partial<RuntimeConfig> = {}) {
  await page.route('**/config.json', (route) =>
    route.fulfill({ json: { ...baseConfig, ...config } }),
  )
}

export async function mockPlans(page: Page, status = 200) {
  await page.route('**/api/v1/plans', (route) =>
    status === 200
      ? route.fulfill({ json: { content: plans, metadata: { contentItemCount: plans.length } } })
      : route.fulfill({
          status,
          json: { errors: [{ code: 'server_error', description: 'Plans failed' }] },
        }),
  )
}

function base64Url(value: object | string): string {
  const text = typeof value === 'string' ? value : JSON.stringify(value)
  return Buffer.from(text).toString('base64url')
}

// An ID token with the claims the Auth0 SDK checks (it validates claims, not the signature,
// because the token comes straight from the token endpoint over TLS).
function idToken(nonce: string, me: MeResponse): string {
  const now = Math.floor(Date.now() / 1000)
  const header = { alg: 'RS256', typ: 'JWT', kid: 'e2e' }
  const claims = {
    iss: `https://${auth0Domain}/`,
    aud: signInConfig.auth0ClientId,
    sub: 'auth0|e2e-member',
    iat: now,
    exp: now + 3600,
    nonce,
    name: me.displayName,
    email: me.email,
  }
  return `${base64Url(header)}.${base64Url(claims)}.${base64Url('signature')}`
}

function redirect(route: Route, location: string) {
  return route.fulfill({ status: 302, headers: { location } })
}

// Mocks the Auth0 tenant end to end: /authorize returns at once to /callback with a code,
// /oauth/token answers with tokens, and /v2/logout returns to the app. Signing in or out passes
// through the visitor's landing, which may ask for the plans, so those are mocked too (a test
// that needs them to fail calls mockPlans() after this).
export async function mockAuth0(page: Page, me: MeResponse = mockMe) {
  let nonce = ''
  await mockConfig(page, signInConfig)
  await mockPlans(page)
  await page.route(`https://${auth0Domain}/authorize?**`, (route) => {
    const params = new URL(route.request().url()).searchParams
    nonce = params.get('nonce') ?? ''
    const callback = new URL(params.get('redirect_uri') ?? `${appOrigin}/callback`)
    callback.searchParams.set('code', 'e2e-code')
    callback.searchParams.set('state', params.get('state') ?? '')
    return redirect(route, callback.toString())
  })
  // The token request comes from the SDK's worker, so it's routed on the browser context.
  await page.context().route(`https://${auth0Domain}/oauth/token`, (route) =>
    route.fulfill({
      headers: { 'Access-Control-Allow-Origin': appOrigin },
      json: {
        access_token: 'e2e-access-token',
        id_token: idToken(nonce, me),
        refresh_token: 'e2e-refresh-token',
        expires_in: 600,
        token_type: 'Bearer',
        scope: 'openid profile email offline_access',
      },
    }),
  )
  await page.route(`https://${auth0Domain}/v2/logout?**`, (route) => {
    const returnTo = new URL(route.request().url()).searchParams.get('returnTo')
    return redirect(route, returnTo ?? appOrigin)
  })
  await page.route('**/api/v1/users/me', (route) =>
    route.request().method() === 'GET'
      ? route.fulfill({ json: { content: me, metadata: {} } })
      : route.fallback(),
  )
  await mockPreferencesApi(page)
}

function apiError(route: Route, status: number, code: string) {
  return route.fulfill({ status, json: { errors: [{ code, description: code }] } })
}

const devToken = { content: { accessToken: 'e2e-dev-token', expiresIn: 900 }, metadata: {} }

// Mocks the local identity provider (/api/dev-auth/*): no session until the demo account signs in
// (mockDevAccount), which can't be created again; GET /users/me answers `me` once signed in.
export async function mockLocalIdentity(page: Page, me: MeResponse = mockMe) {
  let signedIn = false
  await mockConfig(page, localConfig)
  await page.route('**/api/dev-auth/session', (route) =>
    signedIn ? route.fulfill({ json: devToken }) : apiError(route, 401, 'no_session'),
  )
  await page.route('**/api/dev-auth/sign-in', (route) => {
    const body = route.request().postDataJSON() as { email?: string; password?: string }
    signedIn = body.email === mockDevAccount.email && body.password === mockDevAccount.password
    return signedIn
      ? route.fulfill({ json: devToken })
      : apiError(route, 401, 'invalid_credentials')
  })
  await page.route('**/api/dev-auth/sign-up', (route) => {
    const body = route.request().postDataJSON() as { email?: string }
    if (body.email === mockDevAccount.email) return apiError(route, 409, 'email_taken')
    signedIn = true
    return route.fulfill({ status: 201, json: devToken })
  })
  await page.route('**/api/dev-auth/sign-out', (route) => {
    signedIn = false
    return route.fulfill({ status: 204 })
  })
  await page.route('**/api/v1/users/me', (route) =>
    route.request().method() === 'GET' && signedIn
      ? route.fulfill({ json: { content: me, metadata: {} } })
      : route.fallback(),
  )
  await mockPreferencesApi(page)
}

// The signed-in admin of the admin e2e specs (synthetic data).
export const adminMe: MeResponse = {
  ...mockMe,
  id: 'mem_02',
  email: 'admin@example.com',
  displayName: 'Admin Club',
  isAdmin: true,
  plan: 'PREMIUM',
  entitled: true,
}

export interface AdminApiCalls {
  listQueries: URLSearchParams[]
  complimentary: unknown[]
}

// Mocks the members admin API (spec 11) with the members of src/mocks/data.ts.
export async function mockAdminApi(page: Page, statsStatus = 200): Promise<AdminApiCalls> {
  const calls: AdminApiCalls = { listQueries: [], complimentary: [] }
  await page.route('**/api/v1/client-errors', (route) => route.fulfill({ status: 202 }))
  await page.route('**/api/v1/admin/stats/members', (route) =>
    statsStatus === 200
      ? route.fulfill({ json: { content: mockMemberStats, metadata: {} } })
      : apiError(route, statsStatus, 'server_error'),
  )
  await page.route('**/api/v1/admin/stats/catalog', (route) =>
    route.fulfill({ json: { content: mockCatalogStats, metadata: {} } }),
  )
  await page.route('**/api/v1/admin/stats/redemptions', (route) =>
    route.fulfill({ json: { content: mockRedemptionStats, metadata: {} } }),
  )
  await page.route(/\/api\/v1\/admin\/members(\?.*)?$/, (route) => {
    const params = new URL(route.request().url()).searchParams
    calls.listQueries.push(params)
    const q = (params.get('q') ?? '').toLowerCase()
    const found = mockAdminMembers.filter(
      (member) => member.displayName.toLowerCase().startsWith(q) || member.email.startsWith(q),
    )
    return route.fulfill({
      json: {
        content: found,
        metadata: { pagination: { offset: 0, limit: 20, total: found.length } },
      },
    })
  })
  await page.route(/\/api\/v1\/admin\/members\/[^/?]+$/, (route) => {
    const id = new URL(route.request().url()).pathname.split('/').at(-1)
    const member = mockAdminMembers.find((candidate) => candidate.id === id)
    if (!member) return apiError(route, 404, 'member_not_found')
    return route.fulfill({ json: { content: mockAdminMemberDetail(member), metadata: {} } })
  })
  await page.route(/\/api\/v1\/admin\/members\/[^/]+\/complimentary$/, (route) => {
    if (route.request().method() !== 'POST') return route.fulfill({ status: 204 })
    const body = route.request().postDataJSON() as { plan: PlanCode }
    calls.complimentary.push(body)
    const url = route.request().url()
    const member = mockAdminMembers.find((candidate) => url.includes(`/${candidate.id}/`))
    if (!member) return apiError(route, 404, 'member_not_found')
    const granted = {
      ...member,
      plan: body.plan,
      entitled: true,
      complimentaryUntil: '2027-03-02T03:00:00.000Z',
    }
    return route.fulfill({ json: { content: mockAdminMemberDetail(granted), metadata: {} } })
  })
  await page.route(/\/api\/v1\/admin\/members\/[^/]+\/roles\/admin$/, (route) =>
    route.request().method() === 'DELETE' && route.request().url().includes(adminMe.id)
      ? apiError(route, 409, 'cannot_revoke_own_admin')
      : route.fulfill({ status: 204 }),
  )
  return calls
}

export interface CategoryApiCalls {
  writes: { method: string; path: string; body: unknown }[]
}

// Mocks the categories API (spec 12) with a copy of the categories of src/mocks/data.ts that the
// admin routes change; deleting `inUseCategoryId` answers 409 category_in_use.
export async function mockCategoriesApi(
  page: Page,
  inUseCategoryId = mockCategories[0]?.id,
): Promise<CategoryApiCalls> {
  const calls: CategoryApiCalls = { writes: [] }
  let categories: CategoryResponse[] = mockCategories.map((category) => ({ ...category }))
  let created = 0
  const sorted = () =>
    categories.toSorted((a, b) => a.sortOrder - b.sortOrder || a.id.localeCompare(b.id))
  await page.route('**/api/v1/categories', (route) =>
    route.fulfill({ json: { content: sorted(), metadata: {} } }),
  )
  await page.route(/\/api\/v1\/admin\/categories(\/[^/?]+)?$/, (route) => {
    const request = route.request()
    const path = new URL(request.url()).pathname
    const id = path.split('/').at(-1) ?? ''
    const body = request.postDataJSON() as CategoryRequest | null
    calls.writes.push({ method: request.method(), path, body: body ?? undefined })
    if (request.method() === 'POST' && body) {
      created += 1
      const category = { id: `cat_new_${created}`, ...body }
      categories.push(category)
      return route.fulfill({ status: 201, json: { content: category, metadata: {} } })
    }
    if (request.method() === 'PUT' && body) {
      categories = categories.map((category) =>
        category.id === id ? { ...category, ...body } : category,
      )
      return route.fulfill({ json: { content: { id, ...body }, metadata: {} } })
    }
    if (id === inUseCategoryId) return apiError(route, 409, 'category_in_use')
    categories = categories.filter((category) => category.id !== id)
    return route.fulfill({ status: 204 })
  })
  return calls
}

// Serves GET /api/v1/users/me with member.current at the time of each read, so a test can make
// the member catch up with a billing change later (members applies billing events asynchronously).
export async function serveMember(page: Page, initial: MeResponse) {
  const member = { current: initial }
  await page.route('**/api/v1/users/me', (route) =>
    route.request().method() === 'GET'
      ? route.fulfill({ json: { content: member.current, metadata: {} } })
      : route.fallback(),
  )
  return member
}

export const mercadoPagoCheckoutUrl =
  'https://www.mercadopago.com.ar/subscriptions/checkout?preapproval_id=pre_01'

export interface BillingApiCalls {
  checkout: unknown[]
  pause: unknown[]
  cancellations: number
}

interface BillingApiOptions {
  // What sync answers (the member's current subscription at Mercado Pago).
  synced?: SubscriptionResponse | null
  checkoutStatus?: number
}

function envelope(content: unknown) {
  return { json: { content, metadata: {} } }
}

// Mocks the subscription routes (spec 09): checkout answers Mercado Pago's URL, the actions answer
// billing's updated subscription, and payments lists src/mocks/data.ts's.
export async function mockBillingApi(
  page: Page,
  { synced = null, checkoutStatus = 201 }: BillingApiOptions = {},
): Promise<BillingApiCalls> {
  const calls: BillingApiCalls = { checkout: [], pause: [], cancellations: 0 }
  await page.route('**/api/v1/client-errors', (route) => route.fulfill({ status: 202 }))
  await page.route('**/api/v1/users/me/subscription/checkout', (route) => {
    calls.checkout.push(route.request().postDataJSON())
    if (checkoutStatus !== 201) return apiError(route, checkoutStatus, 'payments_unavailable')
    return route.fulfill({
      status: 201,
      ...envelope({ checkoutId: 'chk_01', checkoutUrl: mercadoPagoCheckoutUrl }),
    })
  })
  await page.route('**/api/v1/users/me/subscription/sync', (route) =>
    route.fulfill(envelope(synced)),
  )
  await page.route('**/api/v1/users/me/subscription/pause', (route) => {
    calls.pause.push(route.request().postDataJSON())
    return route.fulfill(
      envelope(
        mockBillingSubscription({ status: 'PAUSED', pausedUntil: '2027-02-02T03:00:00.000Z' }),
      ),
    )
  })
  await page.route('**/api/v1/users/me/subscription', (route) => {
    if (route.request().method() !== 'DELETE') return route.fallback()
    calls.cancellations += 1
    return route.fulfill(
      envelope(
        mockBillingSubscription({ status: 'CANCELLED', accessUntil: '2099-01-15T03:00:00.000Z' }),
      ),
    )
  })
  await page.route('**/api/v1/users/me/payments?**', (route) =>
    route.fulfill({
      json: {
        content: mockPayments,
        metadata: { pagination: { offset: 0, limit: 10, total: mockPayments.length } },
      },
    }),
  )
  return calls
}

export interface BusinessApiCalls {
  writes: { method: string; body: BusinessRequest }[]
}

// Mocks the business routes (spec 13): GET /businesses/me answers the owner's business (404
// until one is registered), POST registers it and PUT edits it; the owner's analytics (spec 19)
// answer src/mocks/data.ts's.
export async function mockBusinessApi(
  page: Page,
  initial: BusinessResponse | null = null,
): Promise<BusinessApiCalls> {
  const calls: BusinessApiCalls = { writes: [] }
  let business = initial
  await page.route('**/api/v1/businesses/me/analytics', (route) =>
    route.fulfill(envelope(mockBusinessAnalytics)),
  )
  await page.route('**/api/v1/categories', (route) =>
    route.fulfill({ json: { content: mockCategories, metadata: {} } }),
  )
  await page.route('**/api/v1/businesses/me', (route) => {
    const request = route.request()
    if (request.method() === 'PUT' && business) {
      const body = request.postDataJSON() as BusinessRequest
      calls.writes.push({ method: 'PUT', body })
      business = { ...business, ...body }
      return route.fulfill(envelope(business))
    }
    return business ? route.fulfill(envelope(business)) : apiError(route, 404, 'business_not_found')
  })
  await page.route('**/api/v1/businesses', (route) => {
    const body = route.request().postDataJSON() as BusinessRequest
    calls.writes.push({ method: 'POST', body })
    const category = mockCategories.find((candidate) => candidate.id === body.categoryId)
    business = { ...mockBusiness, ...body, categoryName: category?.name ?? '' }
    return route.fulfill({ status: 201, ...envelope(business) })
  })
  return calls
}

// Serves every Cloudinary delivery URL (the promotion images) with a small 16:9 PNG; the CSP in
// public/_headers allows https://res.cloudinary.com in img-src.
export async function mockCloudinaryImages(page: Page) {
  const png = solidPng(64, 36)
  await page.route('https://res.cloudinary.com/**', (route) =>
    route.fulfill({ contentType: 'image/png', body: png }),
  )
}

export interface PromotionApiCalls {
  writes: { method: string; body?: PromotionRequest }[]
  // The multipart bodies posted to the local image storage.
  uploads: Buffer[]
  confirmed: unknown[]
}

// Mocks the owner's promotion routes (spec 14) with the local image storage (DEC-010): GET answers
// the current promotion (404 until one is published), POST/PUT/DELETE change it, and the photo
// goes through a ticket, the upload and the confirmation.
export async function mockPromotionApi(
  page: Page,
  initial: OwnPromotionResponse | null = null,
): Promise<PromotionApiCalls> {
  const calls: PromotionApiCalls = { writes: [], uploads: [], confirmed: [] }
  let promotion = initial
  await mockCloudinaryImages(page)
  await page.route('**/api/v1/businesses/me/promotion', (route) => {
    const request = route.request()
    const method = request.method()
    if (method === 'GET') {
      return promotion
        ? route.fulfill(envelope(promotion))
        : apiError(route, 404, 'promotion_not_found')
    }
    if (method === 'DELETE') {
      calls.writes.push({ method })
      promotion = null
      return route.fulfill({ status: 204 })
    }
    const body = request.postDataJSON() as PromotionRequest
    calls.writes.push({ method, body })
    const base = method === 'POST' || !promotion ? { imageUrl: null, viewCount: 0 } : promotion
    promotion = { ...mockOwnPromotion, ...base, ...body }
    return route.fulfill({ status: method === 'POST' ? 201 : 200, ...envelope(promotion) })
  })
  await page.route('**/api/v1/businesses/me/promotion/image-uploads', (route) =>
    route.fulfill({ status: 201, ...envelope(mockUploadTicket) }),
  )
  await page.route('**/api/dev/media/upload', (route) => {
    calls.uploads.push(route.request().postDataBuffer() ?? Buffer.alloc(0))
    return route.fulfill({ json: { public_id: mockUploadTicket.fields.public_id } })
  })
  await page.route('**/api/v1/businesses/me/promotion/image', (route) => {
    calls.confirmed.push(route.request().postDataJSON())
    const imageUrl = mockOwnPromotion.imageUrl
    if (promotion) promotion = { ...promotion, imageUrl }
    return route.fulfill(envelope({ imageUrl }))
  })
  return calls
}

const searchKey = (value: string) =>
  value
    .normalize('NFD')
    .replaceAll(/\p{Diacritic}/gu, '')
    .toLowerCase()

// Mocks promotion discovery (spec 15) with the promotions of src/mocks/data.ts: the feed filters
// by category and searches title and business name without accents; the detail answers 404 for
// unknown ids.
export async function mockDiscoveryApi(page: Page) {
  await mockCloudinaryImages(page)
  await page.route('**/api/v1/categories', (route) =>
    route.fulfill({ json: { content: mockCategories, metadata: {} } }),
  )
  await page.route(/\/api\/v1\/promotions(\?.*)?$/, (route) => {
    const params = new URL(route.request().url()).searchParams
    const q = searchKey(params.get('q') ?? '')
    const categoryId = params.get('categoryId')
    const found = mockPromotions.filter(
      (promotion) =>
        (!categoryId || promotion.categoryId === categoryId) &&
        searchKey(`${promotion.title} ${promotion.businessName}`).includes(q),
    )
    return route.fulfill({
      json: {
        content: found,
        metadata: { pagination: { offset: 0, limit: 20, total: found.length } },
      },
    })
  })
  await page.route(/\/api\/v1\/promotions\/[^/?]+$/, (route) => {
    const id = new URL(route.request().url()).pathname.split('/').at(-1)
    const summary = mockPromotions.find((promotion) => promotion.id === id)
    return summary
      ? route.fulfill(envelope(mockPromotionDetail(summary)))
      : apiError(route, 404, 'promotion_not_found')
  })
}

export interface AdminCatalogApiCalls {
  suspensions: unknown[]
  created: AdminPromotionCreateRequest[]
}

function paged(items: unknown[]) {
  return {
    json: {
      content: items,
      metadata: { pagination: { offset: 0, limit: 20, total: items.length } },
    },
  }
}

// Mocks catalog moderation (spec 16) with copies of the businesses and promotions of
// src/mocks/data.ts that suspend, activate and create change.
export async function mockAdminCatalogApi(page: Page): Promise<AdminCatalogApiCalls> {
  const calls: AdminCatalogApiCalls = { suspensions: [], created: [] }
  let businesses: AdminBusinessResponse[] = mockAdminBusinesses.map((business) => ({ ...business }))
  const promotions: AdminPromotionResponse[] = mockAdminPromotions.map((item) => ({ ...item }))
  await mockCloudinaryImages(page)
  await page.route('**/api/v1/client-errors', (route) => route.fulfill({ status: 202 }))
  await page.route('**/api/v1/categories', (route) =>
    route.fulfill({ json: { content: mockCategories, metadata: {} } }),
  )
  await page.route(/\/api\/v1\/admin\/businesses(\?.*)?$/, (route) => {
    const params = new URL(route.request().url()).searchParams
    const q = searchKey(params.get('q') ?? '')
    const status = params.get('status')
    return route.fulfill(
      paged(
        businesses.filter(
          (business) =>
            searchKey(business.name).startsWith(q) && (!status || business.status === status),
        ),
      ),
    )
  })
  await page.route(/\/api\/v1\/admin\/businesses\/[^/?]+(\/(suspend|activate))?$/, (route) => {
    const parts = new URL(route.request().url()).pathname.split('/')
    const action = parts.at(-1)
    const id = action === 'suspend' || action === 'activate' ? parts.at(-2) : action
    const business = businesses.find((candidate) => candidate.id === id)
    if (!business) return apiError(route, 404, 'business_not_found')
    if (action !== 'suspend' && action !== 'activate') return route.fulfill(envelope(business))
    const suspend = action === 'suspend'
    const body = suspend ? (route.request().postDataJSON() as { reason: string }) : null
    if (body) calls.suspensions.push(body)
    const updated: AdminBusinessResponse = {
      ...business,
      status: suspend ? 'SUSPENDED' : 'ACTIVE',
      visible: !suspend,
      suspendedReason: body?.reason ?? null,
      suspendedAt: suspend ? '2026-12-02T15:00:00.000Z' : null,
    }
    businesses = businesses.map((candidate) => (candidate.id === id ? updated : candidate))
    return route.fulfill(envelope(updated))
  })
  await page.route(/\/api\/v1\/admin\/promotions(\?.*)?$/, (route) => {
    if (route.request().method() === 'GET') return route.fulfill(paged(promotions))
    const body = route.request().postDataJSON() as AdminPromotionCreateRequest
    calls.created.push(body)
    const business = businesses.find((candidate) => candidate.id === body.businessId)
    const created: AdminPromotionResponse = {
      ...mockAdminPromotions[0]!,
      ...body,
      id: 'pro_new',
      imageUrl: null,
      viewCount: 0,
      lastEditedByAdmin: true,
      createdAt: '2026-12-02T15:00:00.000Z',
      businessName: business?.name ?? '',
    }
    promotions.unshift(created)
    return route.fulfill({ status: 201, ...envelope(created) })
  })
  return calls
}

export interface CredentialApiCalls {
  issued: number
}

const credentialWords = [
  ['manzana', 'dorada'],
  ['tren', 'veloz'],
  ['nube', 'blanca'],
]

// Mocks the live credential (spec 17): each request answers new words and a new token, valid 45 s
// from the browser's (possibly mocked) clock; status answers an error instead.
export async function mockCredentialApi(page: Page, status = 201): Promise<CredentialApiCalls> {
  const calls: CredentialApiCalls = { issued: 0 }
  await page.route('**/api/v1/client-errors', (route) => route.fulfill({ status: 202 }))
  await page.route('**/api/v1/users/me/credential', (route) => {
    if (status === 403) return apiError(route, 403, 'subscription_required')
    if (status !== 201) return apiError(route, status, 'credential_unavailable')
    const words = credentialWords[calls.issued % credentialWords.length]!
    calls.issued += 1
    const credential = mockCredential({
      words,
      qrUrl: `${appOrigin}/r/v1.e2eToken${calls.issued}.1796223645.c2lnbmF0dXJl`,
      expiresAt: new Date(Date.now() + 45_000).toISOString(),
    })
    return route.fulfill({ status: 201, ...envelope(credential) })
  })
  return calls
}

export interface CounterApiCalls {
  redemptions: unknown[]
  pairings: unknown[]
  unpaired: number
}

interface CounterApiOptions {
  // Whether this phone holds a paired-device cookie (GET /devices/me answers 401 otherwise).
  paired?: boolean
  device?: CurrentDeviceResponse
  // What POST /redemptions answers: green, or an error (status, code and detail).
  redemption?: 'green' | { status: number; code: string; detail?: Record<string, unknown> }
}

// Mocks a shop's counter phone (spec 18): pairing sets it paired, unpairing clears it, and every
// redemption answers `redemption` (401 device_not_paired while unpaired).
export async function mockCounterApi(
  page: Page,
  { paired = true, device = mockCurrentDevice, redemption = 'green' }: CounterApiOptions = {},
): Promise<CounterApiCalls> {
  const calls: CounterApiCalls = { redemptions: [], pairings: [], unpaired: 0 }
  let isPaired = paired
  await page.route('**/api/v1/client-errors', (route) => route.fulfill({ status: 202 }))
  await page.route('**/api/v1/devices', (route) => {
    calls.pairings.push(route.request().postDataJSON())
    isPaired = true
    return route.fulfill({
      status: 201,
      ...envelope({ deviceId: 'dev_03', businessName: device.businessName }),
    })
  })
  await page.route('**/api/v1/devices/me', (route) => {
    if (!isPaired) return apiError(route, 401, 'device_not_paired')
    if (route.request().method() === 'GET') return route.fulfill(envelope(device))
    calls.unpaired += 1
    isPaired = false
    return route.fulfill({ status: 204 })
  })
  await page.route('**/api/v1/redemptions', (route) => {
    const body = route.request().postDataJSON() as { words?: unknown }
    calls.redemptions.push(body)
    if (!isPaired) return apiError(route, 401, 'device_not_paired')
    if (redemption !== 'green') {
      return route.fulfill({
        status: redemption.status,
        json: {
          errors: [
            { code: redemption.code, description: redemption.code, detail: redemption.detail },
          ],
        },
      })
    }
    const result = mockRedemptionResult({
      method: body.words ? 'WORDS' : 'QR',
      redeemedAt: new Date().toISOString(),
    })
    return route.fulfill({ status: 201, ...envelope(result) })
  })
  return calls
}

export interface OwnerDevicesApiCalls {
  codes: number
  revoked: string[]
}

// Mocks the owner's counter devices (spec 18): each code lasts 10 minutes from the browser's clock;
// revoking removes the device from the list.
export async function mockOwnerDevicesApi(page: Page): Promise<OwnerDevicesApiCalls> {
  const calls: OwnerDevicesApiCalls = { codes: 0, revoked: [] }
  let devices: DeviceResponse[] = mockDevices.map((device) => ({ ...device }))
  await page.route('**/api/v1/businesses/me/devices/pairing-codes', (route) => {
    calls.codes += 1
    const code = mockPairingCode({ expiresAt: new Date(Date.now() + 10 * 60_000).toISOString() })
    return route.fulfill({ status: 201, ...envelope(code) })
  })
  await page.route('**/api/v1/businesses/me/devices', (route) => route.fulfill(envelope(devices)))
  await page.route(/\/api\/v1\/businesses\/me\/devices\/[^/?]+$/, (route) => {
    const id = new URL(route.request().url()).pathname.split('/').at(-1) ?? ''
    if (id === 'pairing-codes') return route.fallback()
    calls.revoked.push(id)
    devices = devices.filter((device) => device.id !== id)
    return route.fulfill({ status: 204 })
  })
  return calls
}

export interface AdminRedemptionsApiCalls {
  listQueries: URLSearchParams[]
  exportQueries: URLSearchParams[]
}

// Mocks the admin redemption report (spec 19) with src/mocks/data.ts's redemptions: business
// filter, and a CSV export named after the date range.
export async function mockAdminRedemptionsApi(page: Page): Promise<AdminRedemptionsApiCalls> {
  const calls: AdminRedemptionsApiCalls = { listQueries: [], exportQueries: [] }
  await page.route(/\/api\/v1\/admin\/redemptions(\?.*)?$/, (route) => {
    const params = new URL(route.request().url()).searchParams
    calls.listQueries.push(params)
    const businessId = params.get('businessId')
    return route.fulfill(
      paged(mockAdminRedemptions.filter((item) => !businessId || item.businessId === businessId)),
    )
  })
  await page.route(/\/api\/v1\/admin\/redemptions\/export(\?.*)?$/, (route) => {
    const params = new URL(route.request().url()).searchParams
    calls.exportQueries.push(params)
    return route.fulfill({
      contentType: 'text/csv; charset=utf-8',
      headers: {
        'Content-Disposition': `attachment; filename="canjes-${params.get('from')}-${params.get('to')}.csv"`,
      },
      body: '\uFEFFFecha;Comercio;Promoción;Socio;Método\n',
    })
  })
  return calls
}

export interface PreferencesApiCalls {
  saves: PreferencesRequest[]
  subscriptions: PushSubscriptionRequest[]
  unsubscriptions: { endpoint: string }[]
}

// The member's preferences (spec 20): GET answers the last saved set; push is configured (or not,
// with `pushAvailable: false`). mockAuth0 and mockLocalIdentity install the defaults.
export async function mockPreferencesApi(
  page: Page,
  initial: Partial<PreferencesResponse> = {},
  { pushAvailable = true } = {},
): Promise<PreferencesApiCalls> {
  const calls: PreferencesApiCalls = { saves: [], subscriptions: [], unsubscriptions: [] }
  let current: PreferencesResponse = { ...mockPreferences, ...initial }
  // The favorite categories field lists them (admin specs mock their own list afterwards).
  await page.route('**/api/v1/categories', (route) =>
    route.request().method() === 'GET' ? route.fulfill(envelope(mockCategories)) : route.fallback(),
  )
  await page.route('**/api/v1/users/me/preferences', (route) => {
    if (route.request().method() === 'PUT') {
      current = route.request().postDataJSON() as PreferencesRequest
      calls.saves.push(current)
    }
    return route.fulfill(envelope(current))
  })
  await page.route('**/api/v1/push/public-key', (route) =>
    pushAvailable
      ? route.fulfill(envelope({ publicKey: mockPushPublicKey }))
      : apiError(route, 503, 'push_unavailable'),
  )
  await page.route('**/api/v1/users/me/push-subscriptions', (route) => {
    const body = route.request().postDataJSON() as PushSubscriptionRequest & { endpoint: string }
    if (route.request().method() === 'DELETE') {
      calls.unsubscriptions.push({ endpoint: body.endpoint })
      return route.fulfill({ status: 204 })
    }
    calls.subscriptions.push(body)
    return route.fulfill({ ...envelope(mockPushSubscription), status: 201 })
  })
  return calls
}

// Neither the permission prompt nor the browser's push service can run in tests: the member allows
// notifications, and this browser's PushManager hands out a fake subscription.
export const fakePushSubscription = {
  endpoint: 'https://fcm.googleapis.com/fcm/send/e2e-subscription',
  keys: { p256dh: 'BE2eP256dhKey', auth: 'e2eAuthSecret' },
}

export async function fakePushService(page: Page) {
  await page.addInitScript((subscription) => {
    let permission: NotificationPermission = 'default'
    Object.defineProperty(Notification, 'permission', { get: () => permission })
    Notification.requestPermission = () => {
      permission = 'granted'
      return Promise.resolve(permission)
    }
    let current: PushSubscription | null = null
    const fake = {
      endpoint: subscription.endpoint,
      toJSON: () => subscription,
      unsubscribe: () => {
        current = null
        return Promise.resolve(true)
      },
    } as unknown as PushSubscription
    PushManager.prototype.subscribe = () => {
      current = fake
      return Promise.resolve(fake)
    }
    PushManager.prototype.getSubscription = () => Promise.resolve(current)
  }, fakePushSubscription)
}
