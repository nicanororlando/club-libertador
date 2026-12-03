// The live credential (spec 17), /credencial: shown at the counter to redeem a promotion.
export const credentialCopy = {
  documentTitle: 'Credencial · Club Libertador',
  title: 'Tu credencial',
  close: 'Cerrar credencial',
  loading: 'Generando tu credencial…',
  qrLabel: (words: string) => `Código QR de tu credencial. Palabras: ${words}`,
  wordsLabel: 'Palabras de hoy',
  wordsHint: 'Si el comercio no puede escanear el QR, decile estas dos palabras.',
  clockLabel: 'Hora actual',
  plan: (plan: string) => `Plan ${plan}`,
  noPlan: 'Socio',
  countdownValue: (seconds: number) => `Se renueva en ${seconds} s`,
  liveness: 'Credencial en vivo',
  brightness: 'Subí el brillo de la pantalla para que el comercio escanee el QR más rápido.',
  reconnecting: 'Reconectando… la credencial sigue valiendo unos segundos.',
  offline: {
    title: 'Sin conexión: la credencial necesita internet',
    description: 'Conectate a internet y la credencial se renueva sola.',
  },
  error: {
    title: 'No pudimos generar tu credencial',
    description: 'Probá de nuevo en unos segundos.',
    rateLimited: 'Pediste muchas credenciales seguidas. Esperá un minuto y reintentá.',
    retry: 'Reintentar',
  },
  notEntitled: {
    title: 'Tu membresía no está activa',
    description: 'Para mostrar tu credencial en los comercios necesitás una membresía activa.',
    action: 'Ver mi membresía',
  },
  unverified: {
    title: 'Verificá tu email',
    description: 'Para usar tu credencial primero confirmá tu email.',
    action: 'Verificar email',
  },
  shortcut: {
    title: 'Tu credencial',
    description: 'Mostrala en el comercio para usar tus promociones.',
    action: 'Mostrar credencial',
  },
} as const
