import { credentialCopy } from './credential'
import { discoveryCopy } from './discovery'
import { credentialTitle, exampleCredentialWords, howItWorksTitle } from './landing'
import { redemptionCopy } from './redemption'

// The member welcome on the home page (members without access) and the "¡Ya sos socio!" card at
// the top of the feed. The walkthrough ("tour") is also the landing's "Cómo funciona"; its
// illustrations are examples: no real business or member.
export const welcomeCopy = {
  hello: (name: string) => `¡Hola, ${name}!`,
  title: 'Te damos la bienvenida a Club Libertador',
  lead: 'El club de descuentos de Libertador San Martín: con una membresía mensual aprovechás las promociones de los comercios adheridos.',
  seePlans: 'Ver planes',
  startTrial: 'Empezar con un mes gratis',
  tour: {
    title: howItWorksTitle,
    roleDescription: 'carrusel',
    slideRoleDescription: 'paso',
    slideLabel: (position: number, total: number) => `${position} de ${total}`,
    trackLabel: 'Pasos',
    markersLabel: 'Elegí un paso',
    markerPrefix: 'Paso',
    previous: 'Paso anterior',
    next: 'Paso siguiente',
    pause: 'Pausar',
    play: 'Reproducir',
    status: (position: number, total: number, title: string) =>
      `Paso ${position} de ${total}: ${title}`,
    example: 'Ejemplo',
    plan: {
      title: 'Elegí tu plan',
      description: (trialAvailable: boolean) =>
        trialAvailable
          ? 'Elegí el plan que mejor te quede y empezá con un mes gratis. Después pagás mes a mes, en pesos.'
          : 'Elegí el plan que mejor te quede. Pagás mes a mes, en pesos, con Mercado Pago.',
      planName: (name: string) => `Plan ${name}`,
      freeMonth: '1 mes gratis',
      illustration: (plans: string, trialAvailable: boolean) =>
        `Ejemplo de los planes del club: ${plans}${trialAvailable ? ', con un mes gratis' : ''}.`,
    },
    discover: {
      title: 'Descubrí promociones',
      description:
        'En tu inicio vas a ver las promociones de los comercios adheridos. Buscalas por nombre o filtralas por rubro.',
      search: discoveryCopy.feed.searchLabel,
      allCategories: discoveryCopy.feed.allCategories,
      cardTitle: 'Promoción de ejemplo',
      cardBusiness: 'Comercio adherido',
      illustration: (categories: string) =>
        `Ejemplo de la lista de promociones, con los rubros ${categories}.`,
      illustrationLoading: 'Ejemplo de la lista de promociones.',
    },
    credential: {
      title: credentialTitle,
      description:
        'En el comercio abrí tu credencial: un QR que se renueva solo y dos palabras, por si no se puede escanear.',
      words: exampleCredentialWords,
      wordsLabel: credentialCopy.wordsLabel,
      illustration:
        'Ejemplo de credencial: un código QR con un anillo en movimiento, dos palabras y la hora.',
    },
    confirmation: {
      title: 'El comercio escanea y listo',
      description:
        'Quien atiende escanea el QR con la cámara de su celular. Si ve la pantalla verde, tu beneficio queda registrado.',
      successTitle: redemptionCopy.result.successTitle,
      promotion: 'Promoción de ejemplo',
      time: redemptionCopy.result.time,
      illustration: 'Ejemplo de la pantalla verde que ve el comercio: Canje registrado.',
    },
    // Who the walkthrough is for: the landing switches it between members and businesses.
    audience: {
      label: 'Ver cómo funciona',
      members: 'Para socios',
      businesses: 'Para comercios',
    },
    // The same four steps, from the side of a business (always one active promotion, DEC-001).
    business: {
      join: {
        title: 'Sumá tu comercio',
        description:
          'Elegí el plan Negocios o Premium y registrá tu comercio: nombre, rubro, dirección y horarios.',
        name: 'Tu comercio',
        category: 'Gastronomía',
        address: 'Av. San Martín 123',
        hours: 'Lun a sáb · 9 a 20 h',
        illustration: 'Ejemplo del perfil de un comercio: nombre, rubro, dirección y horarios.',
      },
      publish: {
        title: 'Publicá tu promoción',
        description:
          'Una promoción activa, con foto, a la vista de todos los socios del club. La cambiás cuando quieras.',
        status: 'Publicada',
        promotion: '15% de descuento en tu compra',
        business: 'Tu comercio',
        illustration: 'Ejemplo de una promoción publicada, con foto, título y comercio.',
      },
      scan: {
        title: 'Escaneá la credencial',
        description:
          'En el mostrador escaneás el QR del socio con la cámara de tu celular, o ingresás sus dos palabras.',
        hint: 'Apuntá al QR del socio',
        illustration: 'Ejemplo de la cámara del celular del comercio escaneando el QR de un socio.',
      },
      results: {
        title: 'Mirá los resultados',
        description: 'Ves cuántos socios vieron y usaron tu promoción, semana a semana.',
        views: 'Vistas',
        redemptions: 'Canjes',
        viewsValue: '248',
        redemptionsValue: '37',
        period: 'Últimos 30 días',
        illustration:
          'Ejemplo de los resultados de una promoción: 248 vistas y 37 canjes en los últimos 30 días.',
      },
    },
  },
  faq: {
    title: 'Preguntas frecuentes',
    items: [
      {
        id: 'precio',
        question: '¿Cuánto cuesta?',
        answer: 'Depende del plan: pagás mes a mes, en pesos, con Mercado Pago.',
      },
      {
        id: 'baja',
        question: '¿Me puedo dar de baja?',
        answer: 'Sí, cuando quieras, desde Mi membresía.',
      },
      {
        id: 'comercios',
        question: '¿Qué comercios participan?',
        answer:
          'Los comercios adheridos de Libertador San Martín. Con tu membresía activa los ves en tu inicio.',
      },
    ],
  },
  memberCard: {
    title: '¡Ya sos socio!',
    lead: 'Tres consejos para aprovechar el club:',
    tips: [
      {
        id: 'rubros',
        title: 'Buscá por rubro',
        description: 'Filtrá las promociones por rubro o buscalas por nombre.',
      },
      {
        id: 'favoritos',
        title: 'Guardá tus favoritos',
        description: 'En Mi cuenta › Preferencias elegí tus rubros favoritos: aparecen primero.',
      },
      {
        id: 'credencial',
        title: credentialTitle,
        description: 'En el comercio abrí tu credencial y dejá que escaneen el QR.',
      },
    ],
    showCredential: credentialCopy.shortcut.action,
    dismiss: 'Entendido',
  },
} as const
