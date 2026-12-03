import type { StepItem } from '../types'

const contactEmail = 'nicanororlando@gmail.com'

// Shared with the member welcome's walkthrough (welcome.ts).
export const howItWorksTitle = 'Cómo funciona'

export const credentialStep: StepItem = {
  id: 'credencial',
  title: 'Mostrá tu credencial',
  description: 'Presentá tu credencial digital en el comercio y obtené el beneficio.',
}

// Example words for every illustrated credential (the landing's demo and the welcome walkthrough).
export const exampleCredentialWords = [
  'mate dulce',
  'sierra verde',
  'río claro',
  'pan casero',
] as const

// One generic example per default category (spec 12): illustrations, never a real business.
const categoryExamples = [
  { category: 'Supermercados', benefit: '10% de descuento en tu compra' },
  { category: 'Restaurantes', benefit: '2x1 en el plato del día' },
  { category: 'Indumentaria', benefit: '15% en la nueva temporada' },
  { category: 'Salud', benefit: '20% en tu primera consulta' },
  { category: 'Servicios', benefit: '10% en mano de obra' },
  { category: 'Ferreterías', benefit: '10% pagando en efectivo' },
  { category: 'Belleza', benefit: '15% en corte y peinado' },
  { category: 'Tecnología', benefit: '10% en accesorios' },
  { category: 'Educación', benefit: 'Matrícula bonificada' },
  { category: 'Entretenimiento', benefit: '2x1 en entradas' },
] as const

export const landing = {
  documentTitle: 'Club Libertador · Los beneficios de tu pueblo',
  description:
    'Suscribite al Club Libertador y aprovechá las promociones de los comercios de Libertador San Martín desde tu celular.',
  hero: {
    eyebrow: 'Libertador San Martín',
    title: 'Los beneficios de tu pueblo, en tu celular',
    lead: 'Suscribite al club y aprovechá las promociones de los comercios de Libertador San Martín con tu credencial digital.',
    action: 'Ver planes',
    demoAction: 'Probá cómo funciona',
    credentialCaption: 'Tu credencial digital',
    facts: [
      'Pagás mes a mes, en pesos',
      'Te das de baja cuando quieras',
      'Tu credencial va en el celular',
    ],
    prelaunchBadge: 'Muy pronto',
    prelaunchLead:
      'Estamos sumando comercios. Muy pronto vas a poder suscribirte y usar tu credencial digital.',
    contact: 'Escribinos',
  },
  contactHref: `mailto:${contactEmail}`,
  howItWorks: {
    title: howItWorksTitle,
    steps: [
      {
        id: 'suscribite',
        title: 'Suscribite',
        description: 'Elegí el plan que mejor se adapte a vos y sumate al club.',
      },
      {
        id: 'promociones',
        title: 'Encontrá promociones',
        description: 'Cada comercio adherido publica su promoción para los socios.',
      },
      credentialStep,
    ] satisfies readonly StepItem[],
  },
  // The interactive example of a redemption: a simulation, nothing is sent or recorded. Its
  // counter copy mirrors the real screens (redemption.ts; landing.test.ts keeps them equal).
  demo: {
    eyebrow: 'Demostración',
    title: 'Probá cómo se usa en el comercio',
    lead: 'Es una simulación: hacé de cuenta que atendés el mostrador y registrá el beneficio de un socio.',
    example: 'Ejemplo',
    memberPhone: 'El celular del socio',
    counterPhone: 'El celular del comercio',
    member: {
      qrLabel: 'Código QR de ejemplo.',
      wordsLabel: 'Palabras de hoy',
      hint: 'Cada credencial sirve una sola vez y se renueva sola.',
      used: 'Esta credencial ya se usó.',
    },
    counter: {
      scanTitle: 'Escaneá el QR del socio con la cámara',
      scan: 'Simular escaneo',
      wordsLabel: '¿No funciona la cámara? Escribí las dos palabras',
      wordsHint: 'Están debajo del QR del socio.',
      wordsEmpty: 'Escribí las dos palabras.',
      wordsWrong: 'No coinciden. Miralas debajo del QR del socio.',
      verify: 'Verificar',
      successTitle: 'Canje registrado',
      member: 'Socio de ejemplo',
      promotion: 'Promoción de ejemplo',
      time: (time: string) => `Registrado a las ${time}`,
      again: 'Probar de nuevo',
    },
    status: {
      redeemed: 'Canje registrado: socio de ejemplo, promoción de ejemplo.',
      renewed: 'Credencial renovada: hay un código y dos palabras nuevos.',
    },
    note: 'En el club, el comercio usa la cámara de un celular vinculado y el canje queda registrado al instante.',
  },
  categories: {
    title: 'Comercios de todos los rubros',
    lead: 'Elegí un rubro y mirá cómo se ve una promoción.',
    legend: 'Rubros',
    // The default categories of spec 12.
    items: categoryExamples.map((example) => example.category),
    examples: categoryExamples,
    example: 'Ejemplo',
    business: 'Comercio adherido',
    howToUse: 'Mostrás tu credencial y listo',
    disclaimer: 'Las promociones reales las publica cada comercio adherido.',
  },
  plansTeaser: {
    title: 'Planes para cada socio',
    lead: 'Pagás mes a mes, en pesos.',
    action: 'Ver planes',
    audiences: {
      CUSTOMER: 'Para usar las promociones',
      BUSINESS: 'Para publicar la promoción de tu comercio',
      PREMIUM: 'Las dos cosas: socio y comercio',
    },
  },
  businesses: {
    title: '¿Tenés un comercio?',
    description:
      'Sumá tu comercio al club, publicá tu promoción y llegá a los socios de Libertador San Martín.',
    action: 'Conocé el plan Business',
    prelaunchAction: 'Escribinos para sumarte',
    benefits: [
      {
        id: 'promocion',
        title: 'Publicá tu promoción',
        description: 'Una promoción activa, con foto, a la vista de todos los socios.',
      },
      {
        id: 'mostrador',
        title: 'Verificá en el mostrador',
        description: 'Escaneás el QR del socio con la cámara de tu celular.',
      },
      {
        id: 'resultados',
        title: 'Mirá los resultados',
        description: 'Visitas y canjes de tu promoción, día por día.',
      },
    ] satisfies readonly StepItem[],
  },
  faq: {
    title: 'Preguntas frecuentes',
    items: [
      {
        id: 'pago',
        question: '¿Cómo pago?',
        answer:
          'Con Mercado Pago, mes a mes y en pesos. Los datos de tu tarjeta los maneja Mercado Pago: nosotros no los guardamos.',
      },
      {
        id: 'baja',
        question: '¿Me puedo dar de baja?',
        answer: 'Sí, cuando quieras, desde Mi membresía.',
      },
      {
        id: 'palabras',
        question: '¿Y si en el comercio no pueden escanear el QR?',
        answer:
          'Tu credencial también muestra dos palabras. Quien te atiende las escribe en su celular y el beneficio queda registrado igual.',
      },
      {
        id: 'instalar',
        question: '¿Tengo que instalar algo?',
        answer:
          'No. El club funciona desde el navegador de tu celular y, si querés, lo podés agregar a la pantalla de inicio.',
      },
      {
        id: 'comercios',
        question: '¿Qué comercios participan?',
        answer:
          'Los comercios adheridos de Libertador San Martín. Con tu membresía activa ves todas sus promociones en tu inicio.',
      },
    ],
  },
  closing: {
    title: 'Sumate al club',
    lead: 'Elegí tu plan y empezá a usar tu credencial en los comercios de Libertador San Martín.',
    action: 'Ver planes',
    prelaunchLead: 'Estamos sumando comercios. Escribinos y te avisamos cuando abramos.',
    contact: 'Avisame cuando abra',
  },
} as const
