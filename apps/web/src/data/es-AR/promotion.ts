import { PROMOTION_IMAGE, PROMOTION_LIMITS, type RedemptionLimit } from '@/services/api-types'

const { titleMin, titleMax, descriptionMax } = PROMOTION_LIMITS
const maxMegabytes = PROMOTION_IMAGE.maxBytes / (1024 * 1024)

// The promotion's redemption limit (spec 21): the form's options and the badge members see.
export const redemptionLimitLabels: Record<RedemptionLimit, string> = {
  NONE: 'Sin límite',
  ONCE_PER_DAY: 'Una vez por día',
  ONCE_PER_PROMOTION: 'Una sola vez',
}

export const redemptionLimitBadges: Record<Exclude<RedemptionLimit, 'NONE'>, string> = {
  ONCE_PER_DAY: '1 canje por día',
  ONCE_PER_PROMOTION: '1 canje por socio',
}

// The owner's promotion page (spec 14), /comercio/promocion.
export const promotionCopy = {
  documentTitle: 'Mi promoción · Club Libertador',
  title: 'Mi promoción',
  back: 'Volver a Mi comercio',
  loading: 'Cargando tu promoción…',
  loadError: 'No pudimos cargar tu promoción.',
  retry: 'Reintentar',
  noBusiness: 'Primero registrá tu comercio para publicar una promoción.',
  register: 'Registrar mi comercio',
  suspended: 'El club suspendió tu comercio: tu promoción no se muestra y no se puede editar.',
  oneActive:
    'Tu comercio puede tener una sola promoción activa. Para publicar otra, eliminá esta o esperá a que venza.',
  empty: {
    title: 'Todavía no tenés una promoción activa',
    description:
      'Publicá una oferta con foto para que todos los socios la vean en el inicio del club.',
    ended: (date: string) => `Tu última promoción terminó el ${date}.`,
    action: 'Crear promoción',
  },
  active: {
    badge: 'Activa',
    editedByAdmin: 'Editada por la administración',
    editedByAdminNote:
      'La administración del club hizo el último cambio en tu promoción. Revisá que esté todo bien; si la editás vos, deja de mostrarse este aviso.',
    expires: (date: string) => `Vence el ${date}`,
    views: (count: string) => `${count} visitas`,
    noImage: 'Tu promoción no tiene foto: agregala para que se destaque en el inicio.',
    edit: 'Editar promoción',
    delete: 'Eliminar promoción',
  },
  form: {
    title: 'Título',
    titleHint: 'Por ejemplo "20% de descuento en panificados".',
    titleInvalid: `Escribí entre ${titleMin} y ${titleMax} caracteres.`,
    description: 'Descripción',
    descriptionHint: 'Condiciones, días y todo lo que el socio tiene que saber.',
    descriptionCount: (count: number) => `${count} de ${descriptionMax} caracteres`,
    descriptionInvalid: `Escribí hasta ${descriptionMax} caracteres.`,
    expiresAt: 'Vence el',
    expiresAtHint: 'Hasta un año desde hoy. La promoción termina sola al final de ese día.',
    expiresAtInvalid: 'Elegí una fecha desde hoy y hasta dentro de un año.',
    redemptionLimit: 'Límite por socio',
    redemptionLimitHint:
      'Cuántas veces puede usar la promoción cada socio. Si lo cambiás, vale para los próximos canjes.',
    redemptionLimitInvalid: 'Elegí un límite.',
    image: 'Foto',
    imageHint: `JPG, PNG o WebP de al menos ${PROMOTION_IMAGE.minWidth} px de ancho. La recortás en formato 16:9.`,
    imageRequired: 'Elegí una foto para tu promoción.',
    imageType: 'Elegí una foto JPG, PNG o WebP.',
    imageTooSmall: `La foto tiene que medir al menos ${PROMOTION_IMAGE.minWidth} px de ancho.`,
    imageUnreadable: 'No pudimos abrir esa foto. Probá con otra.',
    changeImage: 'Cambiar foto',
    chooseImage: 'Elegir foto',
    preview: 'Así la ven los socios',
    previewTitle: 'Título de tu promoción',
    validation: 'Revisá los datos marcados.',
    publish: 'Publicar promoción',
    publishing: 'Publicando…',
    save: 'Guardar cambios',
    saving: 'Guardando…',
    cancel: 'Cancelar',
  },
  crop: {
    title: 'Recortá la foto',
    description:
      'Arrastrá la foto para encuadrarla en 16:9. También podés moverla con las flechas del teclado.',
    zoom: 'Zoom',
    area: 'Área de recorte',
    confirm: 'Usar este recorte',
    cropping: 'Recortando…',
    cancel: 'Cancelar',
    failed: 'No pudimos recortar la foto. Probá con otra.',
    loadFailed: 'No pudimos abrir el editor de fotos. Recargá la página e intentá de nuevo.',
  },
  upload: {
    progress: 'Subiendo la foto',
    percent: (percent: number) => `${percent}%`,
    published: 'Publicamos tu promoción.',
    saved: 'Guardamos los cambios.',
    imageFailed:
      'Guardamos los datos, pero no pudimos subir la foto. Elegila de nuevo desde "Editar promoción".',
  },
  deleteDialog: {
    title: '¿Eliminar tu promoción?',
    description: 'Los socios dejan de verla en el acto. Después podés publicar una nueva.',
    confirm: 'Eliminar',
    pending: 'Eliminando…',
    cancel: 'Cancelar',
    done: 'Eliminamos tu promoción.',
  },
  errors: {
    promotion_already_active:
      'Tu comercio ya tiene una promoción activa. Eliminala o esperá a que venza para publicar otra.',
    promotion_not_found: 'Tu promoción ya no está activa. Recargá la página.',
    business_suspended: 'El club suspendió tu comercio: no se puede publicar ni editar.',
    business_not_found: 'Todavía no registraste tu comercio.',
    concurrent_update:
      'Tu promoción cambió mientras la editabas. Recargá la página e intentá de nuevo.',
    business_plan_required: 'Necesitás el plan Negocios o Premium para publicar una promoción.',
    invalid_image: `La foto no es válida: tiene que ser JPG, PNG o WebP de hasta ${maxMegabytes} MB, 16:9 y al menos ${PROMOTION_IMAGE.minWidth} px de ancho.`,
    payload_too_large: `La foto pesa más de ${maxMegabytes} MB.`,
    upload_ticket_not_found: 'El permiso para subir la foto venció. Intentá de nuevo.',
    image_storage_unavailable: 'El servicio de fotos no responde. Probá en unos minutos.',
    network_error: 'No hay conexión. Revisá tu internet e intentá de nuevo.',
    rate_limited: 'Hiciste demasiados intentos. Probá en un minuto.',
    default: 'No pudimos guardar tu promoción. Intentá de nuevo.',
  },
} as const
