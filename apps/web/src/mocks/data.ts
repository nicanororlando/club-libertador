import type {
  AdminBusinessResponse,
  AdminMemberDetail,
  AdminMemberSummary,
  AdminPromotionResponse,
  AdminRedemptionResponse,
  BusinessAnalytics,
  BusinessResponse,
  CatalogStatsResponse,
  CategoryResponse,
  CredentialResponse,
  CurrentDeviceResponse,
  DevAuthTokenResponse,
  DeviceResponse,
  DevPreapprovalResponse,
  DevSignInRequest,
  MeResponse,
  MeSubscription,
  MemberStatsResponse,
  OwnPromotionResponse,
  PairingCodeResponse,
  PaymentResponse,
  PlanResponse,
  PreferencesResponse,
  PromotionDetail,
  PromotionSummary,
  RedemptionResult,
  PushSubscriptionResponse,
  RedemptionStatsResponse,
  SubscriptionResponse,
  UploadTicket,
} from '@/services/api-types'

// Plans of DEC-001, as GET /api/v1/plans returns them.
export const mockPlans: PlanResponse[] = [
  {
    code: 'CUSTOMER',
    displayName: 'Customer',
    priceArs: 5900,
    currency: 'ARS',
    freeMonths: 1,
    features: [
      'Accedé a todas las promociones',
      'Canjeá con tu credencial digital en comercios locales',
    ],
    highlighted: false,
  },
  {
    code: 'BUSINESS',
    displayName: 'Business',
    priceArs: 9900,
    currency: 'ARS',
    freeMonths: 2,
    features: [
      'Publicá una promoción activa para tu comercio',
      'Gestioná el perfil de tu comercio',
      'Mirá visitas y canjes de tu promoción',
    ],
    highlighted: true,
  },
  {
    code: 'PREMIUM',
    displayName: 'Premium',
    priceArs: 13000,
    currency: 'ARS',
    freeMonths: 2,
    features: [
      'Todo lo de Customer y Business: tu comercio con una promoción activa y acceso a todas las promociones como socio',
    ],
    highlighted: false,
  },
]

// A new, verified member without a membership (synthetic data).
export const mockMe: MeResponse = {
  id: 'mem_01',
  email: 'socia@example.com',
  emailVerified: true,
  displayName: 'Ana Pérez',
  isAdmin: false,
  plan: null,
  entitled: false,
  trialAvailable: true,
  subscription: null,
  complimentary: null,
}

export const mockExport = {
  generatedAt: '2026-12-01T12:00:00.000Z',
  sections: { members: { id: mockMe.id, email: mockMe.email }, billing: { payments: [] } },
}

// A local identity provider account (DEC-010) for the /api/dev-auth mocks (synthetic data).
export const mockDevAccount: DevSignInRequest = {
  email: 'socio@club.local',
  password: 'clave-de-prueba',
}

export const mockDevToken: DevAuthTokenResponse = {
  accessToken: 'dev-access-token',
  expiresIn: 900,
}
// Members as GET /api/v1/admin/members lists them, newest first (synthetic data).
export const mockAdminMembers: AdminMemberSummary[] = [
  {
    id: 'mem_04',
    email: 'carla@example.com',
    displayName: 'Carla Gómez',
    plan: 'BUSINESS',
    entitled: true,
    subscriptionStatus: null,
    complimentaryUntil: '2027-03-01T03:00:00.000Z',
    isAdmin: false,
    createdAt: '2026-11-28T13:00:00.000Z',
  },
  {
    id: 'mem_03',
    email: 'bruno@example.com',
    displayName: 'Bruno Díaz',
    plan: 'CUSTOMER',
    entitled: true,
    subscriptionStatus: 'ACTIVE',
    complimentaryUntil: null,
    isAdmin: false,
    createdAt: '2026-11-20T18:30:00.000Z',
  },
  {
    id: 'mem_02',
    email: 'admin@example.com',
    displayName: 'Admin Club',
    plan: 'PREMIUM',
    entitled: true,
    subscriptionStatus: 'ACTIVE',
    complimentaryUntil: null,
    isAdmin: true,
    createdAt: '2026-11-02T12:00:00.000Z',
  },
  {
    id: mockMe.id,
    email: mockMe.email,
    displayName: mockMe.displayName,
    plan: null,
    entitled: false,
    subscriptionStatus: null,
    complimentaryUntil: null,
    isAdmin: false,
    createdAt: '2026-11-01T12:00:00.000Z',
  },
]

// The detail GET /api/v1/admin/members/{id} answers for a listed member.
export function mockAdminMemberDetail(summary: AdminMemberSummary): AdminMemberDetail {
  const { plan, subscriptionStatus, complimentaryUntil } = summary
  return {
    ...summary,
    subscription:
      plan && subscriptionStatus
        ? {
            status: subscriptionStatus,
            plan,
            trialEndsAt: null,
            pausedUntil: null,
            paidThrough: '2026-12-20T03:00:00.000Z',
            accessUntil: null,
          }
        : null,
    complimentary:
      plan && complimentaryUntil ? { plan, until: complimentaryUntil, grantedBy: 'mem_02' } : null,
    trialUsed: subscriptionStatus !== null,
    emailVerified: true,
  }
}

export const mockMemberStats: MemberStatsResponse = {
  totalMembers: 128,
  entitledMembers: 97,
  payingMembers: 90,
  complimentaryMembers: 7,
}

// Some of the default categories, as GET /api/v1/categories lists them (by sortOrder).
export const mockCategories: CategoryResponse[] = [
  { id: 'cat_01', name: 'Supermercados', sortOrder: 10 },
  { id: 'cat_02', name: 'Restaurantes', sortOrder: 20 },
  { id: 'cat_03', name: 'Indumentaria', sortOrder: 30 },
  { id: 'cat_04', name: 'Salud', sortOrder: 40 },
]

// An active CUSTOMER subscription, paid through mid-January (synthetic data).
export const mockSubscription: MeSubscription = {
  status: 'ACTIVE',
  plan: 'CUSTOMER',
  trialEndsAt: null,
  pausedUntil: null,
  paidThrough: '2027-01-15T03:00:00.000Z',
  accessUntil: null,
}

// The member with that subscription, as GET /api/v1/users/me answers once members applied it.
export const mockSubscriber: MeResponse = {
  ...mockMe,
  plan: 'CUSTOMER',
  entitled: true,
  trialAvailable: false,
  subscription: mockSubscription,
}

// Billing's view of a subscription (the answer to checkout sync, pause, resume and cancel).
export function mockBillingSubscription(
  overrides: Partial<SubscriptionResponse> = {},
): SubscriptionResponse {
  return {
    id: 'chk_01',
    ...mockSubscription,
    amountArs: 5900,
    nextPaymentDate: '2027-01-15T03:00:00.000Z',
    ...overrides,
  }
}

// Two monthly charges, newest first (synthetic data).
export const mockPayments: PaymentResponse[] = [
  {
    id: 'pay_02',
    amountArs: 5900,
    status: 'APPROVED',
    plan: 'CUSTOMER',
    paidAt: '2026-12-15T13:00:00.000Z',
  },
  {
    id: 'pay_01',
    amountArs: 5900,
    status: 'REJECTED',
    plan: 'CUSTOMER',
    paidAt: '2026-11-15T13:00:00.000Z',
  },
]

// A registered business, visible to members (synthetic data).
export const mockBusiness: BusinessResponse = {
  id: 'biz_01',
  name: 'Panadería San Martín',
  categoryId: 'cat_02',
  categoryName: 'Restaurantes',
  address: 'Av. San Martín 123',
  phone: '+54 343 400-1234',
  hours: {
    MONDAY: '8 a 13 y 17 a 21',
    TUESDAY: '8 a 13 y 17 a 21',
    WEDNESDAY: '8 a 13 y 17 a 21',
    THURSDAY: '8 a 13 y 17 a 21',
    FRIDAY: '8 a 13 y 17 a 21',
    SATURDAY: '8 a 13',
  },
  status: 'ACTIVE',
  visible: true,
  createdAt: '2026-12-01T12:00:00.000Z',
  updatedAt: '2026-12-01T12:00:00.000Z',
}

// The local fake checkout of a first BUSINESS subscription with its free months (DEC-010).
export const mockDevPreapproval: DevPreapprovalResponse = {
  id: 'pre_01',
  checkoutId: 'chk_01',
  plan: 'BUSINESS',
  planName: 'Business',
  amountArs: 9900,
  trial: true,
  startDate: '2027-02-02T15:00:00.000Z',
  status: 'pending',
  backUrl: 'http://localhost:5173/membresia?checkout=chk_01',
}

// Promotion images as Cloudinary delivers them (club-api DeliveryUrl; synthetic cloud name).
export function mockImageUrl(name: string, width = 600): string {
  return `https://res.cloudinary.com/club-demo/image/upload/f_auto,q_auto,w_${width}/clublibertador/local/promotions/${name}`
}

// The business's active promotion, as GET /api/v1/businesses/me/promotion answers it.
export const mockOwnPromotion: OwnPromotionResponse = {
  id: 'pro_01',
  title: '20% en panificados',
  description: 'De lunes a viernes, presentando la credencial del club.',
  imageUrl: mockImageUrl('pro_01', 1200),
  expiresAt: '2027-03-31T02:59:59.000Z',
  status: 'ACTIVE',
  viewCount: 1234,
  createdAt: '2026-12-01T12:00:00.000Z',
  updatedAt: '2026-12-01T12:00:00.000Z',
  lastEditedByAdmin: false,
  redemptionLimit: 'NONE',
}

// A local upload ticket (DEC-010): the browser posts its fields and the file to uploadUrl.
export const mockUploadTicket: UploadTicket = {
  uploadUrl: '/api/dev/media/upload',
  fields: {
    allowed_formats: 'jpg,png,webp',
    public_id: 'clublibertador/local/promotions/pro_01-abc123',
    timestamp: '1796225000',
    signature: 'f00d',
  },
  expiresAt: '2026-12-02T15:10:00.000Z',
}

function mockSummary(
  index: number,
  title: string,
  business: BusinessResponse,
  expiresAt: string,
): PromotionSummary {
  const id = `pro_${String(index).padStart(2, '0')}`
  return {
    id,
    title,
    description: `Promoción de ${business.name} para los socios del club.`,
    imageUrl: mockImageUrl(id),
    businessId: business.id,
    businessName: business.name,
    categoryId: business.categoryId,
    categoryName: business.categoryName,
    expiresAt,
  }
}

const mockShop: BusinessResponse = {
  ...mockBusiness,
  id: 'biz_02',
  name: 'Tienda Óptima',
  categoryId: 'cat_03',
  categoryName: 'Indumentaria',
}

// The visible promotions, newest first, as GET /api/v1/promotions lists them (synthetic data).
export const mockPromotions: PromotionSummary[] = [
  mockSummary(1, '20% en panificados', mockBusiness, '2027-03-31T02:59:59.000Z'),
  mockSummary(2, '2x1 en remeras', mockShop, '2027-01-15T02:59:59.000Z'),
  mockSummary(3, 'Café con medialunas a $3.000', mockBusiness, '2027-02-01T02:59:59.000Z'),
]

// The detail GET /api/v1/promotions/{id} answers for a listed promotion.
export function mockPromotionDetail(summary: PromotionSummary): PromotionDetail {
  const business = summary.businessId === mockShop.id ? mockShop : mockBusiness
  return {
    ...summary,
    description: `${summary.description} Válido de lunes a viernes, un canje por día.`,
    imageUrl: mockImageUrl(summary.id, 1200),
    businessAddress: business.address,
    businessPhone: business.phone,
    businessHours: business.hours,
    viewCount: 42,
    redemptionLimit: 'NONE',
  }
}

// Businesses as GET /api/v1/admin/businesses lists them, newest first (synthetic data): one
// visible, one hidden because its owner's plan lapsed, and one suspended.
export const mockAdminBusinesses: AdminBusinessResponse[] = [
  {
    ...mockShop,
    createdAt: '2026-12-01T15:00:00.000Z',
    ownerMemberId: 'mem_04',
    ownerBusinessPlanUntil: '9999-12-31T23:59:59.999Z',
    suspendedReason: null,
    suspendedAt: null,
  },
  {
    ...mockBusiness,
    ownerMemberId: 'mem_03',
    ownerBusinessPlanUntil: '2027-03-01T03:00:00.000Z',
    suspendedReason: null,
    suspendedAt: null,
  },
  {
    ...mockBusiness,
    id: 'biz_03',
    name: 'Ferretería El Clavo',
    categoryId: 'cat_01',
    categoryName: 'Supermercados',
    status: 'SUSPENDED',
    visible: false,
    createdAt: '2026-11-20T12:00:00.000Z',
    ownerMemberId: 'mem_05',
    ownerBusinessPlanUntil: null,
    suspendedReason: 'Promoción engañosa',
    suspendedAt: '2026-11-30T14:00:00.000Z',
  },
]

// Promotions as GET /api/v1/admin/promotions lists them, newest first (synthetic data).
export const mockAdminPromotions: AdminPromotionResponse[] = [
  {
    ...mockOwnPromotion,
    businessId: mockBusiness.id,
    businessName: mockBusiness.name,
  },
  {
    ...mockOwnPromotion,
    id: 'pro_02',
    title: '2x1 en remeras',
    expiresAt: '2027-01-15T02:59:59.000Z',
    viewCount: 87,
    lastEditedByAdmin: true,
    createdAt: '2026-11-25T12:00:00.000Z',
    businessId: mockShop.id,
    businessName: mockShop.name,
  },
  {
    ...mockOwnPromotion,
    id: 'pro_00',
    title: 'Martes de herramientas',
    imageUrl: null,
    expiresAt: '2026-11-30T02:59:59.000Z',
    status: 'ENDED',
    viewCount: 12,
    createdAt: '2026-11-01T12:00:00.000Z',
    businessId: 'biz_03',
    businessName: 'Ferretería El Clavo',
  },
]

export const mockCatalogStats: CatalogStatsResponse = {
  totalBusinesses: 24,
  visibleBusinesses: 19,
  suspendedBusinesses: 2,
  visiblePromotions: 17,
}

// The live credential (spec 17), as POST /api/v1/users/me/credential answers it at 15:00:00 UTC.
export function mockCredential(overrides: Partial<CredentialResponse> = {}): CredentialResponse {
  return {
    qrUrl: 'https://clublibertador.com/r/v1.7Hq2fK9xLm4pQ8sT.1796223645.Zm9vYmFyYmF6cXV4MTIz',
    words: ['manzana', 'dorada'],
    expiresAt: '2026-12-02T15:00:45.000Z',
    refreshAfterSeconds: 25,
    memberDisplayName: mockSubscriber.displayName,
    plan: 'CUSTOMER',
    ...overrides,
  }
}

// Counter devices (spec 18): a fresh pairing code, the business's paired phones and what a paired
// phone knows about itself (synthetic data).
export function mockPairingCode(overrides: Partial<PairingCodeResponse> = {}): PairingCodeResponse {
  return { code: 'K7QM-2XRD', expiresAt: '2026-12-02T15:10:00.000Z', ...overrides }
}

export const mockDevices: DeviceResponse[] = [
  {
    id: 'dev_01',
    name: 'Caja 1',
    pairedAt: '2026-11-20T13:00:00.000Z',
    lastSeenAt: '2026-12-02T14:00:00.000Z',
  },
  {
    id: 'dev_02',
    name: 'Celular de Juan',
    pairedAt: '2026-11-28T18:30:00.000Z',
    lastSeenAt: '2026-12-01T21:00:00.000Z',
  },
]

export const mockCurrentDevice: CurrentDeviceResponse = {
  deviceName: 'Caja 1',
  businessName: mockBusiness.name,
  promotion: { title: mockOwnPromotion.title, expiresAt: mockOwnPromotion.expiresAt },
}

// The green screen's data (POST /api/v1/redemptions): the member's display name only.
export function mockRedemptionResult(overrides: Partial<RedemptionResult> = {}): RedemptionResult {
  return {
    id: 'red_01',
    memberDisplayName: 'Bruno Díaz',
    promotionTitle: mockOwnPromotion.title,
    redeemedAt: '2026-12-02T15:00:05.000Z',
    method: 'QR',
    ...overrides,
  }
}

// Redemption insights (spec 19): the owner's counts over the last 30 business days up to
// 2026-12-02, zero-filled (synthetic data).
export const mockBusinessAnalytics: BusinessAnalytics = {
  promotion: {
    id: mockOwnPromotion.id,
    title: mockOwnPromotion.title,
    viewCount: mockOwnPromotion.viewCount,
    status: 'ACTIVE',
  },
  redemptions: { today: 3, last7Days: 18, last30Days: 64, currentPromotionTotal: 120 },
  daily: Array.from({ length: 30 }, (_, index) => ({
    date: new Date(Date.UTC(2026, 10, 3 + index)).toISOString().slice(0, 10),
    count: index === 29 ? 3 : (index * 7) % 5,
  })),
}

// Redemptions as GET /api/v1/admin/redemptions lists them, newest first (synthetic data).
export const mockAdminRedemptions: AdminRedemptionResponse[] = [
  {
    id: 'red_03',
    redeemedAt: '2026-12-02T14:30:00.000Z',
    businessId: mockBusiness.id,
    businessName: mockBusiness.name,
    promotionTitle: mockOwnPromotion.title,
    memberId: 'mem_03',
    memberDisplayName: 'Bruno Díaz',
    method: 'QR',
  },
  {
    id: 'red_02',
    redeemedAt: '2026-12-01T20:15:00.000Z',
    businessId: mockShop.id,
    businessName: mockShop.name,
    promotionTitle: '2x1 en remeras',
    memberId: 'mem_04',
    memberDisplayName: 'Carla Gómez',
    method: 'WORDS',
  },
  {
    id: 'red_01',
    redeemedAt: '2026-11-29T12:05:00.000Z',
    businessId: mockBusiness.id,
    businessName: mockBusiness.name,
    promotionTitle: mockOwnPromotion.title,
    memberId: 'mem_04',
    memberDisplayName: 'Carla Gómez',
    method: 'QR',
  },
]

export const mockRedemptionStats: RedemptionStatsResponse = {
  today: 12,
  last7Days: 85,
  last30Days: 342,
}

// The member's preferences (spec 20): the API's defaults.
export const mockPreferences: PreferencesResponse = {
  theme: 'SYSTEM',
  textSize: 'NORMAL',
  favoriteCategoryIds: [],
  notifyNewPromotions: false,
}

// A VAPID public key (an uncompressed P-256 point, base64url; synthetic data) and the API's answer
// to a push subscription.
export const mockPushPublicKey =
  'BEl62iUYgUivxIkv69yViEuiBIa-Ib9-SkvMeAtA3LFgDzkrxZJjSgSnfckjBJuBkr3qBUYIHBQFLXYp5Nksh8U'

export const mockPushSubscription: PushSubscriptionResponse = {
  id: 'psub_01',
  pushService: 'fcm.googleapis.com',
  createdAt: '2026-12-02T12:00:00.000Z',
}
