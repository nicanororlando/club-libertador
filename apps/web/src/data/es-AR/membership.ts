import { PAUSE_MONTHS } from '@/services/api-types'

const months = (count: number) => (count === 1 ? '1 mes' : `${count} meses`)

export const membershipCopy = {
  documentTitle: 'Mi membresía · Club Libertador',
  title: 'Mi membresía',
  lead: 'Tu plan, tus pagos y todo lo que podés cambiar de tu suscripción.',
  summary: {
    title: 'Tu suscripción',
    plan: 'Plan',
    status: 'Estado',
    paidThrough: 'Pagado hasta',
    trialEndsAt: 'Prueba gratis hasta',
    pausedUntil: 'Pausada hasta',
    accessUntil: 'Acceso hasta',
    none: 'Todavía no tenés una suscripción. Elegí un plan para empezar.',
    complimentary: (plan: string, date: string) =>
      `Además tenés acceso de cortesía al plan ${plan} hasta el ${date}.`,
    pastDue:
      'Mercado Pago no pudo cobrar la última cuota. Revisá tu medio de pago en Mercado Pago: el cobro se va a reintentar.',
    syncing: 'Actualizando tu membresía…',
  },
  statuses: {
    none: 'Sin suscripción',
    active: 'Activa',
    trial: (date: string) => `Prueba gratis hasta el ${date}`,
    paused: (date: string) => `Pausada hasta el ${date}`,
    pausedOpen: 'Pausada',
    pastDue: 'Pago pendiente',
    cancelled: (date: string) => `Cancelada — acceso hasta el ${date}`,
    cancelledEnded: 'Cancelada',
  },
  actions: {
    title: 'Cambios',
    choosePlan: 'Elegir plan',
    changePlan: 'Cambiar plan',
    pause: 'Pausar',
    resume: 'Reanudar',
    resuming: 'Reanudando…',
    cancel: 'Cancelar suscripción',
  },
  pauseDialog: {
    title: 'Pausar tu suscripción',
    description:
      'Mientras esté pausada no se cobra y no podés usar las promociones. Se reanuda sola al terminar la pausa, o antes si la reanudás vos.',
    months: 'Meses de pausa',
    monthsHint: `Entre ${months(PAUSE_MONTHS.min)} y ${months(PAUSE_MONTHS.max)}.`,
    monthOption: months,
    submit: 'Confirmar pausa',
    pending: 'Pausando…',
    cancel: 'Volver',
  },
  cancelDialog: {
    title: '¿Cancelar tu suscripción?',
    description:
      'No se hacen más cobros. Mantenés el acceso hasta el final del período que ya pagaste o de tu prueba gratis.',
    confirm: 'Sí, cancelar',
    pending: 'Cancelando…',
    cancel: 'Volver',
  },
  done: {
    pause: (date: string) => `Pausamos tu suscripción hasta el ${date}.`,
    resume: 'Reanudamos tu suscripción.',
    cancel: 'Cancelamos tu suscripción. No se van a hacer más cobros.',
    cancelWithAccess: (date: string) =>
      `Cancelamos tu suscripción. No se van a hacer más cobros y tenés acceso hasta el ${date}.`,
  },
  checkout: {
    confirming: 'Estamos confirmando tu pago…',
    confirmed: '¡Listo! Tu pago quedó confirmado.',
    processing: 'Tu pago se está procesando. Lo vas a ver acá en unos minutos.',
    notCompleted: 'No se completó el pago. Podés intentarlo de nuevo desde Planes.',
  },
  errors: {
    payments_unavailable: 'Mercado Pago no responde, probá en unos minutos.',
    subscription_active: 'Ya tenés este plan.',
    subscription_not_active: 'Solo se puede pausar una suscripción activa.',
    subscription_not_paused: 'Tu suscripción no está pausada.',
    no_active_subscription: 'No tenés una suscripción para cancelar.',
    email_not_verified: 'Verificá tu email antes de suscribirte.',
    rate_limited: 'Hiciste demasiados intentos. Probá en un minuto.',
    default: 'No pudimos completar el cambio. Intentá de nuevo.',
  },
  payments: {
    title: 'Pagos',
    caption: 'Tus pagos, del más reciente al más antiguo',
    columns: { paidAt: 'Fecha', plan: 'Plan', amount: 'Monto', status: 'Estado' },
    statuses: { APPROVED: 'Aprobado', REJECTED: 'Rechazado', REFUNDED: 'Devuelto' },
    loading: 'Cargando pagos…',
    empty: 'Todavía no hay pagos.',
    error: 'No pudimos cargar tus pagos.',
    retry: 'Reintentar',
    more: 'Cargar más',
    loadingMore: 'Cargando…',
  },
  cancelPage: {
    documentTitle: 'Botón de baja · Club Libertador',
    title: 'Botón de baja',
    lead: 'Cancelá tu suscripción al club desde acá, sin trámites ni llamados.',
    current: (plan: string) => `Tenés una suscripción ${plan} vigente.`,
    action: 'Dar de baja mi suscripción',
    nothing: 'No tenés una suscripción para dar de baja.',
    toMembership: 'Ir a Mi membresía',
  },
} as const
