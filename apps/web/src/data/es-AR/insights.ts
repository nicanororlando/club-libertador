import { ADMIN_REDEMPTIONS_LIMITS, type RedemptionMethod } from '@/services/api-types'

const methodLabels: Record<RedemptionMethod, string> = {
  QR: 'QR',
  WORDS: 'Palabras',
}

// Redemption insights (spec 19): the owner's numbers on /comercio, the admins' report on
// /admin/canjes and the dashboard card.
export const insightsCopy = {
  analytics: {
    title: 'Visitas y canjes',
    loading: 'Cargando tus números…',
    loadError: 'No pudimos cargar las visitas y los canjes.',
    retry: 'Reintentar',
    today: 'Canjes hoy',
    last7Days: 'Canjes en 7 días',
    last30Days: 'Canjes en 30 días',
    views: 'Visitas a tu promoción',
    noPromotion: 'Sin promoción',
    promotionTotal: (title: string, count: string) =>
      `Tu promoción "${title}" lleva ${count} canjes.`,
    chartTitle: 'Canjes por día, últimos 30 días',
    chartLabel: (total: string) => `Gráfico de barras: ${total} canjes en los últimos 30 días.`,
    showData: 'Ver datos',
    tableCaption: 'Canjes por día de los últimos 30 días',
    day: 'Día',
    count: 'Canjes',
  },
  admin: {
    documentTitle: 'Canjes · Administración · Club Libertador',
    title: 'Canjes',
    description: 'Los canjes registrados en los comercios del club, del más reciente al más viejo.',
    from: 'Desde',
    to: 'Hasta',
    rangeInvalid: `Elegí "Desde" antes que "Hasta", con hasta ${ADMIN_REDEMPTIONS_LIMITS.rangeMaxDays} días entre las dos fechas.`,
    businessFilter: 'Comercio',
    allBusinesses: 'Todos los comercios',
    download: 'Descargar CSV',
    downloading: 'Descargando…',
    downloaded: 'Descargamos el CSV.',
    table: {
      caption: 'Canjes registrados',
      redeemedAt: 'Fecha',
      business: 'Comercio',
      promotion: 'Promoción',
      member: 'Socio',
      method: 'Método',
      loading: 'Cargando canjes…',
      empty: 'No hay canjes con esos filtros.',
      error: 'No pudimos cargar los canjes.',
      retry: 'Reintentar',
    },
    methods: methodLabels,
    count: (shown: number, total: number) => `Mostrando ${shown} de ${total}`,
    loadMore: 'Cargar más',
    loadingMore: 'Cargando…',
    errors: {
      export_too_large:
        'Hay más de 10.000 canjes con esos filtros: achicá el rango para descargar.',
      rate_limited: 'Descargaste muchos archivos seguidos. Esperá un minuto.',
      network_error: 'No hay conexión. Revisá tu internet e intentá de nuevo.',
      default: 'No pudimos descargar el CSV. Intentá de nuevo.',
    },
  },
  stats: {
    title: 'Canjes de hoy',
    today: 'Hoy',
    last7Days: 'Últimos 7 días',
    last30Days: 'Últimos 30 días',
  },
} as const
