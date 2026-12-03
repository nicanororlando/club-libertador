// The member home's promotion feed and the promotion detail page (spec 15).
export const discoveryCopy = {
  feed: {
    title: 'Promociones',
    searchLabel: 'Buscar promociones',
    searchHint: 'Por promoción o comercio.',
    categories: 'Rubros',
    allCategories: 'Todas',
    loading: 'Cargando promociones…',
    loadError: 'No pudimos cargar las promociones.',
    retry: 'Reintentar',
    loadMore: 'Cargar más',
    loadingMore: 'Cargando…',
    count: (shown: number, total: number) =>
      total === 1 ? 'Mostrando 1 promoción' : `Mostrando ${shown} de ${total} promociones`,
    empty: 'Todavía no hay promociones publicadas.',
    emptyCategory: 'No hay promociones en esta categoría.',
    noResults: (query: string) => `No encontramos resultados para "${query}".`,
    clearFilters: 'Ver todas las promociones',
  },
  card: {
    expires: (date: string) => `Vence el ${date}`,
    noImage: 'Sin foto',
  },
  detail: {
    documentTitle: (title: string) => `${title} · Club Libertador`,
    defaultDocumentTitle: 'Promoción · Club Libertador',
    loading: 'Cargando la promoción…',
    loadError: 'No pudimos cargar la promoción.',
    retry: 'Reintentar',
    notFound: 'Esta promoción ya no está disponible',
    notFoundDescription: 'Puede que haya vencido o que el comercio la haya quitado.',
    back: 'Volver a las promociones',
    expires: (date: string) => `Vence el ${date}`,
    business: 'Comercio',
    category: 'Rubro',
    address: 'Dirección',
    openMap: (address: string) => `${address} (abrir en Google Maps)`,
    phone: 'Teléfono',
    call: (phone: string) => `Llamar al ${phone}`,
    hours: 'Horarios',
    closed: 'Cerrado',
    redeemTitle: 'Presentá tu credencial',
    redeemNote: 'Mostrá tu credencial del club en el comercio para usar esta promoción.',
    showCredential: 'Mostrar credencial',
  },
  subscriptionRequired: {
    title: 'Las promociones son para socios',
    description: 'Necesitás una membresía activa para ver las promociones del club.',
    action: 'Ver planes',
  },
} as const

// Google Maps search for a business address in town (the API stores the street address only).
export const MAPS_SEARCH_URL = 'https://www.google.com/maps/search/?api=1&query='
export const TOWN = 'Libertador San Martín, Entre Ríos'
