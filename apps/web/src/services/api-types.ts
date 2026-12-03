// API response and request shapes used by the web app.
//
// `npm run gen:api` generates `api-schema.generated.ts` from services/club-api/openapi/v1.json;
// the types below come from it. Endpoints not in that contract (the Development-only routes) are
// written by hand from their club-api source.
import type { components, operations } from './api-schema.generated'

type Schemas = components['schemas']

// The contract marks request fields nullable (the API answers 400 when one is missing); the web
// always sends them.
type Complete<T> = { [K in keyof T]-?: NonNullable<T[K]> }

type JsonRequestBody<Operation extends keyof operations> = NonNullable<
  operations[Operation]['requestBody']
>['content']['application/json']

export type PlanCode = Schemas['PlanCode']
export type SubscriptionStatus = Schemas['SubscriptionStatus']
export type MeSubscription = Schemas['MeSubscription']
export type MeComplimentary = Schemas['MeComplimentary']
export type MeResponse = Schemas['MeResponse']
export type ClientErrorRequest = Schemas['ClientErrorRequest']
export type PlanResponse = Schemas['PlanResponse']
export type AdminMemberSummary = Schemas['AdminMemberSummary']
export type AdminMemberDetail = Schemas['AdminMemberDetail']
export type AdminComplimentary = Schemas['AdminComplimentary']
export type MemberStatsResponse = Schemas['MemberStatsResponse']
export type PersonalDataExport = Schemas['PersonalDataExport']
export type CategoryResponse = Schemas['CategoryResponse']
export type CategoryRequest = Complete<Schemas['CategoryRequest']>

export type ComplimentaryRequest = Omit<Complete<Schemas['ComplimentaryRequest']>, 'plan'> & {
  plan: PlanCode
}

export const COMPLIMENTARY_MONTHS = { min: 1, max: 24 } as const

// The `status` filter of GET /api/v1/admin/members (a plain string in the contract).
export type AdminMemberStatus = 'NONE' | SubscriptionStatus | 'COMPLIMENTARY'

export const ADMIN_MEMBERS_QUERY_MAX = 100

// Category validation in club-api (CategoryDocument): the name is trimmed.
export const CATEGORY_LIMITS = {
  nameMin: 2,
  nameMax: 40,
  sortOrderMin: 0,
  sortOrderMax: 999,
} as const

// Mercado Pago subscriptions (spec 09): billing's view of the subscription answers the actions;
// the member's `MeResponse.subscription` catches up a few seconds later (outbox events).
export type BillingSubscriptionStatus = Schemas['BillingSubscriptionStatus']
export type SubscriptionResponse = Schemas['SubscriptionResponse']
export type CheckoutResponse = Schemas['CheckoutResponse']
export type BillingPaymentStatus = Schemas['BillingPaymentStatus']
export type PaymentResponse = Schemas['PaymentResponse']
export type CheckoutRequest = Omit<Complete<Schemas['CheckoutRequest']>, 'plan'> & {
  plan: PlanCode
}
export type PauseRequest = Complete<Schemas['PauseRequest']>

// BillingLimits and the payments page size in club-api.
export const PAUSE_MONTHS = { min: 1, max: 12 } as const
export const PAYMENTS_PAGE_MAX = 50

// Business profile (spec 13).
export type BusinessStatus = Schemas['BusinessStatus']
export type BusinessResponse = Schemas['BusinessResponse']
export type BusinessRequest = Complete<Schemas['BusinessRequest']>

// The keys of `hours`, Monday first; a day left out is closed (club-api BusinessDocument.Days).
export const BUSINESS_DAYS = [
  'MONDAY',
  'TUESDAY',
  'WEDNESDAY',
  'THURSDAY',
  'FRIDAY',
  'SATURDAY',
  'SUNDAY',
] as const
export type BusinessDay = (typeof BUSINESS_DAYS)[number]

// Business validation in club-api (BusinessRequestValidator): values are trimmed.
export const BUSINESS_LIMITS = {
  nameMin: 2,
  nameMax: 80,
  addressMax: 160,
  phoneMax: 30,
  phonePattern: /^[0-9 +()-]+$/,
  hoursMax: 40,
} as const

// How often a member may redeem one promotion (spec 21); a plain string in the requests' contract.
export type RedemptionLimit = Schemas['RedemptionLimit']
export const REDEMPTION_LIMITS: readonly RedemptionLimit[] = [
  'NONE',
  'ONCE_PER_DAY',
  'ONCE_PER_PROMOTION',
]

// The owner's promotion (spec 14): one active per business (DEC-001).
export type PromotionStatus = Schemas['PromotionStatus']
export type OwnPromotionResponse = Schemas['OwnPromotionResponse']
export type PromotionRequest = Omit<Complete<Schemas['PromotionRequest']>, 'redemptionLimit'> & {
  redemptionLimit: RedemptionLimit
}
export type UploadTicket = Schemas['UploadTicket']
export type PromotionImageResponse = Schemas['PromotionImageResponse']

// Promotion validation in club-api (PromotionRequestValidator, PromotionDocument): values are
// trimmed; the expiry is in the future and at most one year away.
export const PROMOTION_LIMITS = {
  titleMin: 3,
  titleMax: 80,
  descriptionMax: 1000,
} as const

// What the image confirmation accepts (club-api ImageRules): the browser crops to 16:9 and
// re-encodes, so only the source type is checked before cropping.
export const PROMOTION_IMAGE = {
  types: ['image/jpeg', 'image/png', 'image/webp'],
  maxBytes: 5 * 1024 * 1024,
  minWidth: 800,
  aspect: 16 / 9,
} as const

// Promotion discovery (spec 15): the member feed and the promotion detail.
export type PromotionSummary = Schemas['PromotionSummary']
export type PromotionDetail = Schemas['PromotionDetail']

// DiscoveryQuery in club-api: the page size is 20 by default and at most 50.
export const DISCOVERY_LIMITS = { pageMax: 50, queryMax: 100 } as const

// Catalog moderation (spec 16): admins edit, suspend and reactivate businesses and manage any
// promotion; the owner's promotion says when an admin edited it last.
export type AdminBusinessResponse = Schemas['AdminBusinessResponse']
export type AdminPromotionResponse = Schemas['AdminPromotionResponse']
export type AdminPromotionCreateRequest = Omit<
  Complete<Schemas['AdminPromotionCreateRequest']>,
  'redemptionLimit'
> & { redemptionLimit: RedemptionLimit }
export type SuspendBusinessRequest = Complete<Schemas['SuspendBusinessRequest']>
export type CatalogStatsResponse = Schemas['CatalogStatsResponse']

// AdminCatalog limits in club-api: the suspension reason is trimmed, 1–200 characters; list pages
// hold at most 100 items.
export const ADMIN_CATALOG_LIMITS = { reasonMax: 200, queryMax: 100, pageMax: 100 } as const

// The live credential (spec 17): a signed single-use QR link and two words, valid 45 s.
export type CredentialResponse = Schemas['CredentialResponse']

// Counter devices and redemption (spec 18): the owner pairs the shop's phones with a one-time
// code; a paired phone (cookie __Host-cl_device) verifies a scanned QR or two typed words.
export type PairingCodeResponse = Schemas['PairingCodeResponse']
export type DeviceResponse = Schemas['DeviceResponse']
export type PairDeviceRequest = Complete<Schemas['PairDeviceRequest']>
export type PairedDeviceResponse = Schemas['PairedDeviceResponse']
export type CurrentDeviceResponse = Schemas['CurrentDeviceResponse']
export type RedemptionMethod = Schemas['RedemptionMethod']
export type RedemptionResult = Schemas['RedemptionResult']
// Exactly one of the scanned token or the two words (noun, adjective).
export type RedemptionRequest = { token: string } | { words: [string, string] }

// club-api CounterDeviceDocument, DeviceSecrets and RedemptionRequestValidator: the device name is
// trimmed, 2–40 characters; the typed pairing code is at most 20 characters (dashes and spaces
// allowed); each word up to 40.
export const DEVICE_LIMITS = { nameMin: 2, nameMax: 40, codeMax: 20, wordMax: 40 } as const

// Redemption insights (spec 19): the owner's counts and the admins' report.
export type BusinessAnalytics = Schemas['BusinessAnalytics']
export type DailyCount = Schemas['DailyCount']
export type AdminRedemptionResponse = Schemas['AdminRedemptionResponse']
export type RedemptionStatsResponse = Schemas['RedemptionStatsResponse']

// InsightsQueries in club-api: pages of at most 100; from..to (business days, inclusive) at most
// 366 days apart.
export const ADMIN_REDEMPTIONS_LIMITS = { pageMax: 100, rangeMaxDays: 366 } as const

// `DELETE /api/v1/users/me` needs this typed confirmation (400 `confirmation_required` otherwise).
export const ACCOUNT_DELETION_CONFIRMATION = 'ELIMINAR'

export type DeleteAccountRequest = Omit<Complete<JsonRequestBody<'deleteMyAccount'>>, 'confirm'> & {
  confirm: typeof ACCOUNT_DELETION_CONFIRMATION
}

// Preferences and push notifications (spec 20): the member's theme, text size, favorite categories
// (in the member's order) and the new-promotion notifications flag; one push subscription per browser.
export type ThemePreference = Schemas['ThemePreference']
export type TextSizePreference = Schemas['TextSizePreference']
export type PreferencesResponse = Schemas['PreferencesResponse']
export type PreferencesRequest = Complete<Schemas['PreferencesRequest']>
export type PushPublicKeyResponse = Schemas['PushPublicKeyResponse']
export type PushSubscriptionRequest = Complete<
  Omit<Schemas['PushSubscriptionRequest'], 'keys'> & {
    keys: Complete<Schemas['PushSubscriptionKeys']>
  }
>
export type PushSubscriptionResponse = Schemas['PushSubscriptionResponse']
export type PushUnsubscribeRequest = Complete<JsonRequestBody<'unsubscribeFromPush'>>

// MemberPreferences in club-api: at most 10 favorite categories, without repeats.
export const PREFERENCES_LIMITS = { favoritesMax: 10 } as const

// Local identity provider (DEC-010, Development only): the /api/dev-auth/* routes are excluded from
// openapi/v1.json. Contract: club-api Infrastructure/DevAuth (DevAuthEndpoints, DevAccessToken).
export interface DevAuthTokenResponse {
  accessToken: string
  // Seconds until the access token expires.
  expiresIn: number
}

export interface DevSignInRequest {
  email: string
  password: string
}

export interface DevSignUpRequest extends DevSignInRequest {
  name: string
}

// Local Mercado Pago checkout (DEC-010, Development only): /api/dev/mercado-pago/preapprovals/*,
// excluded from openapi/v1.json. Contract: club-api Billing/Features/MercadoPago/FakeMercadoPago.cs.
export interface DevPreapprovalResponse {
  id: string
  checkoutId: string
  plan: PlanCode
  planName: string
  amountArs: number
  // The first charge waits for the free months (startDate in the future).
  trial: boolean
  startDate: string
  // Mercado Pago's preapproval status: pending, authorized, paused or cancelled.
  status: string
  backUrl: string
}

export interface DevCheckoutResult {
  backUrl: string
}

export const DEV_AUTH_LIMITS = {
  passwordMin: 8,
  passwordMax: 128,
  nameMax: 80,
  emailMax: 254,
} as const
