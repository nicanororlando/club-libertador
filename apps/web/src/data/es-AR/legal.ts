import type { LegalDocumentContent } from '../types'

const contactEmail = 'nicanororlando@gmail.com'

export const legalCopy = {
  draft: 'Borrador',
  draftNotice: 'Este texto es un borrador y puede cambiar antes del lanzamiento.',
  lastUpdated: (date: string) => `Última actualización: ${date}`,
  contents: 'Contenido',
} as const

export const terms: LegalDocumentContent = {
  documentTitle: 'Términos y condiciones · Club Libertador',
  description: 'Las condiciones de uso del Club Libertador para socios y comercios.',
  title: 'Términos y condiciones',
  lastUpdated: '2026-12-01',
  sections: [
    {
      id: 'servicio',
      heading: 'El servicio',
      paragraphs: [
        'Club Libertador es un club de descuentos de Libertador San Martín. Los socios acceden a las promociones que publican los comercios adheridos mientras su membresía está activa.',
        'Usar el club implica aceptar estos términos. Si no estás de acuerdo, no uses el servicio.',
      ],
    },
    {
      id: 'cuenta',
      heading: 'Tu cuenta',
      paragraphs: [
        'Para usar el club necesitás una cuenta con un email válido. Sos responsable de mantener tu acceso seguro y de la actividad de tu cuenta.',
        'Podés descargar tus datos o eliminar tu cuenta en cualquier momento desde "Mi cuenta".',
      ],
    },
    {
      id: 'planes',
      heading: 'Planes y pagos',
      paragraphs: [
        'Los planes se pagan por mes, en pesos argentinos, a través de Mercado Pago. Los precios vigentes se muestran en la página de planes.',
        'Los meses gratis se aplican solo a la primera suscripción de cada socio. Podés darte de baja cuando quieras con el botón de baja; mantenés el acceso hasta el final del período pagado.',
      ],
    },
    {
      id: 'promociones',
      heading: 'Promociones y canjes',
      paragraphs: [
        'Cada comercio publica una sola promoción activa y es responsable de sus condiciones. El club registra cada canje que se hace con la credencial digital.',
        'La credencial es personal. Compartirla o intentar usarla de forma indebida puede llevar a la suspensión de la cuenta.',
      ],
    },
    {
      id: 'comercios',
      heading: 'Comercios',
      paragraphs: [
        'Los comercios con plan Negocios o Premium gestionan su perfil y su promoción, y se comprometen a respetar las promociones publicadas.',
      ],
    },
    {
      id: 'cambios',
      heading: 'Cambios en estos términos',
      paragraphs: [
        'Podemos actualizar estos términos. Si el cambio es importante, te avisaremos antes de que entre en vigencia.',
        `Por consultas, escribinos a ${contactEmail}.`,
      ],
    },
  ],
}

export const privacy: LegalDocumentContent = {
  documentTitle: 'Política de privacidad · Club Libertador',
  description:
    'Qué datos personales guarda el Club Libertador, para qué los usa y cuáles son tus derechos.',
  title: 'Política de privacidad',
  lastUpdated: '2026-12-02',
  sections: [
    {
      id: 'datos',
      heading: 'Qué datos guardamos',
      paragraphs: [
        'Tu email, tu nombre y el identificador de tu cuenta de ingreso; tu plan y el estado de tu suscripción; los identificadores de suscripción y de pagos de Mercado Pago (nunca los datos de tu tarjeta).',
        'Si tenés un comercio: sus datos de contacto, su promoción y los nombres de sus dispositivos de mostrador. Para todos los socios: el historial de canjes (socio, comercio y momento).',
        'Tus preferencias (tema, tamaño de letra y rubros favoritos) y, si activás los avisos, la suscripción de notificaciones que te da el navegador en cada dispositivo.',
      ],
    },
    {
      id: 'finalidad',
      heading: 'Para qué los usamos',
      paragraphs: [
        'Para darte acceso al club, cobrar tu suscripción, validar los canjes en los comercios y mostrar a cada comercio las visitas y los canjes de su promoción.',
        'No vendemos tus datos ni los usamos para publicidad de terceros.',
      ],
    },
    {
      id: 'conservacion',
      heading: 'Cuánto tiempo los conservamos',
      paragraphs: [
        'Tus datos de socio se conservan mientras tu cuenta exista y se borran cuando la eliminás.',
        'Los registros de pagos se conservan el plazo que exige la ley. Los canjes se anonimizan a los 24 meses y los registros técnicos se borran a los 30 días.',
        'Las promociones finalizadas o borradas se eliminan a los 12 meses, y los dispositivos de mostrador desvinculados, a los 90 días.',
        'Las suscripciones a avisos se borran cuando los desactivás, cuando el navegador deja de aceptarlos o después de 180 días sin uso; el registro de avisos enviados, a los 30 días.',
      ],
    },
    {
      id: 'derechos',
      heading: 'Tus derechos',
      paragraphs: [
        'Podés acceder a tus datos, pedir que los corrijamos o eliminarlos. Desde "Mi cuenta" podés descargar tus datos y eliminar tu cuenta en cualquier momento.',
        'La Agencia de Acceso a la Información Pública (AAIP), en su carácter de órgano de control de la Ley 25.326, atiende las denuncias y reclamos de quienes vean afectados sus derechos sobre sus datos personales.',
      ],
    },
    {
      id: 'contacto',
      heading: 'Contacto',
      paragraphs: [`Para cualquier consulta sobre tus datos, escribinos a ${contactEmail}.`],
    },
  ],
}
