import { DEVICE_LIMITS, type RedemptionLimit } from '@/services/api-types'

const { nameMin, nameMax } = DEVICE_LIMITS

// A red result screen: what happened, and what the employee does next.
export interface RedemptionMessage {
  title: string
  description: string
}

// Counter devices and redemption (spec 18): the owner's paired phones (/comercio/dispositivos),
// pairing a shop phone (/mostrador/vincular), the counter (/mostrador) and the scanned QR's result
// (/r/:token). The result screens never show member data on a failure (DEC-001).
export const redemptionCopy = {
  devices: {
    documentTitle: 'Celulares del mostrador · Club Libertador',
    title: 'Celulares del mostrador',
    lead: 'Vinculá los celulares de tu comercio una sola vez. Después, quien atiende escanea el QR del socio con la cámara del celular y ve en verde o en rojo si puede usar la promoción.',
    back: 'Volver a Mi comercio',
    pair: 'Vincular un celular',
    pairing: 'Generando código…',
    newCode: 'Generar otro código',
    codeTitle: 'Código para vincular',
    codeLabel: 'Código',
    expiresIn: (time: string) => `Vence en ${time}`,
    expired: 'El código venció. Generá otro para vincular un celular.',
    steps: [
      'En el celular del mostrador, abrí el navegador y entrá a',
      'Escribí este código y un nombre para el celular, por ejemplo "Caja 1".',
      'Listo: escaneá el QR del socio con la cámara del celular.',
    ],
    iphoneNote:
      'En iPhone vinculá desde Safari (no desde la app instalada), porque la cámara abre los links en Safari.',
    listTitle: 'Celulares vinculados',
    loading: 'Cargando celulares…',
    loadError: 'No pudimos cargar los celulares vinculados.',
    retry: 'Reintentar',
    empty: 'Todavía no vinculaste ningún celular.',
    pairedAt: (date: string) => `Vinculado el ${date}`,
    lastSeenAt: (date: string) => `Último uso: ${date}`,
    revoke: 'Desvincular',
    revokeLabel: (name: string) => `Desvincular ${name}`,
    revokeDialog: {
      title: (name: string) => `¿Desvincular "${name}"?`,
      description:
        'Ese celular deja de poder registrar canjes en el acto. Para volver a usarlo, vinculalo con un código nuevo.',
      confirm: 'Desvincular',
      pending: 'Desvinculando…',
      cancel: 'Cancelar',
    },
    revoked: (name: string) => `Desvinculamos "${name}".`,
    noBusiness: 'Primero registrá tu comercio para vincular celulares.',
    register: 'Registrar mi comercio',
    errors: {
      business_not_found: 'Todavía no registraste tu comercio.',
      business_suspended: 'El club suspendió tu comercio: no se pueden vincular celulares.',
      device_not_found: 'Ese celular ya estaba desvinculado.',
      rate_limited: 'Generaste muchos códigos seguidos. Probá en un rato.',
      network_error: 'No hay conexión. Revisá tu internet e intentá de nuevo.',
      default: 'No pudimos completar la acción. Intentá de nuevo.',
    },
  },
  pairing: {
    documentTitle: 'Vincular este celular · Club Libertador',
    title: 'Vincular este celular',
    lead: 'Pedile al dueño del comercio un código desde "Mi comercio" › "Celulares del mostrador".',
    code: 'Código',
    codeHint: 'Ocho letras y números, por ejemplo K7QM-2XRD.',
    codeInvalid: 'Escribí el código de ocho caracteres.',
    name: 'Nombre de este celular',
    nameHint: 'Para reconocerlo en la lista, por ejemplo "Caja 1".',
    nameInvalid: `Escribí entre ${nameMin} y ${nameMax} caracteres.`,
    submit: 'Vincular',
    pending: 'Vinculando…',
    done: (business: string) => `Este celular quedó vinculado a ${business}.`,
    iphoneNote:
      'En iPhone, vinculá desde Safari: la cámara abre los QR en Safari y el vínculo queda guardado ahí.',
    errors: {
      invalid_pairing_code: 'El código no existe, ya se usó o venció. Pedile uno nuevo al dueño.',
      business_suspended: 'El club suspendió este comercio: no se pueden vincular celulares.',
      device_limit_reached:
        'El comercio ya tiene 20 celulares vinculados. El dueño puede desvincular alguno desde Mi comercio.',
      rate_limited: 'Hiciste muchos intentos seguidos. Esperá un minuto.',
      network_error: 'No hay conexión. Revisá tu internet e intentá de nuevo.',
      default: 'No pudimos vincular este celular. Intentá de nuevo.',
    },
  },
  counter: {
    documentTitle: 'Mostrador · Club Libertador',
    title: 'Mostrador',
    loading: 'Cargando…',
    loadError: 'No pudimos cargar los datos de este celular.',
    retry: 'Reintentar',
    device: (name: string) => `Este celular: ${name}`,
    promotion: 'Promoción vigente',
    promotionExpires: (date: string) => `Vence el ${date}`,
    noPromotion: 'No tenés una promoción activa: los canjes van a salir en rojo.',
    scanTitle: 'Escaneá el QR del socio con la cámara',
    scanDescription:
      'Abrí la cámara de este celular, apuntá al QR de la credencial y tocá el link que aparece.',
    wordsTitle: '¿No funciona la cámara?',
    wordsDescription: 'Escribí las dos palabras que muestra la credencial del socio.',
    firstWord: 'Primera palabra',
    secondWord: 'Segunda palabra',
    wordsInvalid: 'Escribí las dos palabras.',
    verify: 'Verificar',
    verifying: 'Verificando…',
    unpair: 'Desvincular este celular',
    unpairDialog: {
      title: '¿Desvincular este celular?',
      description:
        'Este celular deja de poder registrar canjes. Para volver a usarlo, necesitás un código nuevo del dueño.',
      confirm: 'Desvincular',
      pending: 'Desvinculando…',
      cancel: 'Cancelar',
      error: 'No pudimos desvincular este celular. Intentá de nuevo.',
    },
    notVisible: {
      title: 'Tu comercio no está visible en el club',
      description:
        'El club suspendió el comercio o venció su plan, así que no se pueden registrar canjes. Consultá con el dueño.',
    },
  },
  result: {
    documentTitle: 'Canje · Club Libertador',
    verifying: 'Verificando la credencial…',
    successTitle: 'Canje registrado',
    member: 'Socio',
    promotion: 'Promoción',
    time: (time: string) => `Registrado a las ${time}`,
    done: 'Listo',
    back: 'Volver',
    pairDevice: 'Vincular este celular',
  },
  errors: {
    device_not_paired: {
      title: 'Este celular no está vinculado a un comercio',
      description: 'Para registrar canjes, el dueño del comercio tiene que vincular este celular.',
    },
    business_not_visible: {
      title: 'Tu comercio no está visible en el club',
      description: 'El club suspendió el comercio o venció su plan. Consultá con el dueño.',
    },
    credential_invalid: {
      title: 'Credencial no válida',
      description:
        'No es una credencial del club o las palabras no coinciden. Pedile al socio que abra su credencial.',
    },
    credential_expired: {
      title: 'Credencial vencida, pedile que la actualice',
      description: 'La credencial se renueva sola en pocos segundos: escaneá el QR nuevo.',
    },
    credential_used: {
      title: 'Esta credencial ya se usó',
      description: 'Cada QR sirve una sola vez. Pedile al socio que muestre el QR nuevo.',
    },
    membership_inactive: {
      title: 'La membresía no está activa',
      description: 'El socio no puede usar promociones hasta que renueve su membresía.',
    },
    no_active_promotion: {
      title: 'Tu comercio no tiene una promoción activa',
      description: 'El dueño puede publicar una desde Mi comercio › Mi promoción.',
    },
    ambiguous_code: {
      title: 'Esas palabras no alcanzan',
      description: 'Hay más de una credencial con esas palabras. Escaneá el QR del socio.',
    },
    device_locked: {
      title: 'Demasiados intentos con palabras',
      description: 'Las palabras quedan bloqueadas 10 minutos. Mientras tanto, escaneá el QR.',
    },
    rate_limited: {
      title: 'Demasiados canjes seguidos',
      description: 'Esperá un minuto y volvé a intentar.',
    },
    network_error: {
      title: 'Sin conexión',
      description: 'Revisá la conexión de este celular y volvé a escanear el QR.',
    },
    default: {
      title: 'No pudimos verificar la credencial',
      description: 'Volvé a escanear el QR o probá con las palabras.',
    },
  },
  // 422 redemption_limit_reached, by the promotion's limit (spec 21).
  limitReached: {
    ONCE_PER_DAY: {
      title: 'Ya usó esta promoción hoy',
      description: 'La promoción permite un canje por día. Puede volver a usarla mañana.',
    },
    ONCE_PER_PROMOTION: {
      title: 'Ya usó esta promoción',
      description: 'La promoción permite un solo canje por socio.',
    },
  } satisfies Record<Exclude<RedemptionLimit, 'NONE'>, RedemptionMessage>,
} as const
