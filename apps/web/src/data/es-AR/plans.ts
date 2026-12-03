import type { PlanTeaserItem } from '../types'

export const plansCopy = {
  documentTitle: 'Planes · Club Libertador',
  description:
    'Los planes del Club Libertador: Customer, Business y Premium. Pagás mes a mes, en pesos.',
  eyebrow: 'Planes',
  title: 'Elegí tu plan',
  lead: 'Pagás mes a mes, en pesos. Los meses gratis valen para tu primera suscripción.',
  highlighted: 'Recomendado',
  perMonth: 'por mes',
  freeMonths: (months: number) => (months === 1 ? '1 mes gratis' : `${months} meses gratis`),
  choose: 'Elegir plan',
  chooseLabel: (name: string) => `Elegir plan ${name}`,
  checkoutPending: 'Abriendo Mercado Pago…',
  currentPlan: 'Tu plan actual',
  loading: 'Cargando planes…',
  error: 'No pudimos cargar los planes.',
  retry: 'Reintentar',
} as const

// Pre-launch teaser: static copy, because pre-launch mode never calls /api (DEC-001 prices).
export const staticPlanTeaser: readonly PlanTeaserItem[] = [
  { code: 'CUSTOMER', displayName: 'Customer', priceArs: 5900 },
  { code: 'BUSINESS', displayName: 'Business', priceArs: 9900 },
  { code: 'PREMIUM', displayName: 'Premium', priceArs: 13000 },
]
