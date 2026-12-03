// Route paths; components and e2e specs import them instead of hard-coding them.
export const paths = {
  home: '/',
  plans: '/planes',
  callback: '/callback',
  verifyEmail: '/verificar-email',
  terms: '/terminos',
  privacy: '/privacidad',
  account: '/cuenta',
  accountDeleted: '/cuenta/eliminada',
  signIn: '/ingresar',
  admin: '/admin',
  adminMembers: '/admin/socios',
  adminCategories: '/admin/categorias',
  adminBusinesses: '/admin/comercios',
  adminPromotions: '/admin/promociones',
  adminRedemptions: '/admin/canjes',
  membership: '/membresia',
  membershipCancel: '/membresia/baja',
  credential: '/credencial',
  business: '/comercio',
  businessRegister: '/comercio/registro',
  businessProfile: '/comercio/perfil',
  businessPromotion: '/comercio/promocion',
  businessDevices: '/comercio/dispositivos',
  // The shop's paired phone (spec 18): pairing, the counter and the scanned QR's result.
  counterPairing: '/mostrador/vincular',
  counter: '/mostrador',
  redeem: '/r/:token',
  promotion: '/promociones/:promotionId',
  // The local fake Mercado Pago checkout (DEC-010), routed only in the local environment.
  devCheckout: '/dev/checkout/:id',
} as const

// Mercado Pago sends the member back to /membresia?checkout={checkoutId} (club-api back_url).
export const CHECKOUT_RETURN_PARAM = 'checkout'

export function devCheckoutPath(preapprovalId: string): string {
  return `/dev/checkout/${encodeURIComponent(preapprovalId)}`
}

export function planChoicePath(code: string): string {
  return `${paths.plans}?plan=${encodeURIComponent(code)}`
}

export function promotionPath(promotionId: string): string {
  return `/promociones/${encodeURIComponent(promotionId)}`
}

// The member home's feed filters live in the URL (shareable, kept on back navigation).
export const FEED_PARAMS = { query: 'q', category: 'categoria' } as const

// The local sign-in page (DEC-010), with where to go back after signing in.
export function signInPath(returnTo: string): string {
  if (returnTo === paths.home) return paths.signIn
  return `${paths.signIn}?returnTo=${encodeURIComponent(returnTo)}`
}

// The member's credential QR opens {origin}/r/{token} on the phone that scans it (spec 18).
export function redeemPath(token: string): string {
  return `/r/${encodeURIComponent(token)}`
}
