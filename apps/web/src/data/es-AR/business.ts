import type { BusinessDay } from '@/services/api-types'
import { BUSINESS_LIMITS } from '@/services/api-types'

const { nameMin, nameMax, addressMax, phoneMax, hoursMax } = BUSINESS_LIMITS

export const businessDays: Record<BusinessDay, string> = {
  MONDAY: 'Lunes',
  TUESDAY: 'Martes',
  WEDNESDAY: 'Miércoles',
  THURSDAY: 'Jueves',
  FRIDAY: 'Viernes',
  SATURDAY: 'Sábado',
  SUNDAY: 'Domingo',
}

export const businessCopy = {
  documentTitle: 'Mi comercio · Club Libertador',
  title: 'Mi comercio',
  loading: 'Cargando tu comercio…',
  loadError: 'No pudimos cargar tu comercio.',
  retry: 'Reintentar',
  noPlan: {
    title: 'Sumá tu comercio al club',
    description:
      'Con el plan Negocios o Premium registrás tu comercio y publicás una promoción para los socios.',
    action: 'Ver planes',
  },
  registerCta: {
    title: 'Registrá tu comercio',
    description: 'Cargá los datos de tu comercio para que los socios lo encuentren.',
    action: 'Registrar mi comercio',
  },
  summary: {
    visible: 'Visible para los socios',
    hidden: 'Oculto para los socios',
    suspended: 'El club suspendió tu comercio, así que no se muestra ni se puede editar.',
    planLapsed:
      'Tu comercio no se muestra porque tu membresía ya no incluye un plan Negocios o Premium. Vuelve a verse en cuanto renueves.',
    renew: 'Ver planes',
    edit: 'Editar perfil',
    promotion: 'Mi promoción',
    devices: 'Celulares del mostrador',
    category: 'Rubro',
    address: 'Dirección',
    phone: 'Teléfono',
    hours: 'Horarios',
    closed: 'Cerrado',
  },
  form: {
    name: 'Nombre del comercio',
    nameInvalid: `Escribí entre ${nameMin} y ${nameMax} caracteres.`,
    category: 'Rubro',
    categoryPlaceholder: 'Elegí un rubro',
    categoryInvalid: 'Elegí un rubro.',
    categoriesLoading: 'Cargando rubros…',
    categoriesError: 'No pudimos cargar los rubros.',
    address: 'Dirección',
    addressInvalid: `Escribí la dirección (hasta ${addressMax} caracteres).`,
    phone: 'Teléfono',
    phoneHint: 'Números, espacios, +, ( ) y -.',
    phoneInvalid: `Escribí un teléfono de hasta ${phoneMax} caracteres: números, espacios, +, ( ) y -.`,
    hours: 'Horarios',
    hoursHint: 'Por ejemplo "9 a 13 y 17 a 21". Marcá Cerrado los días que no abrís.',
    closed: 'Cerrado',
    closedOn: (day: string) => `${day} cerrado`,
    hoursInvalid: `Escribí el horario (hasta ${hoursMax} caracteres) o marcá Cerrado.`,
    hoursServer: 'Revisá los horarios.',
    validation: 'Revisá los datos marcados.',
  },
  registerPage: {
    documentTitle: 'Registrar comercio · Club Libertador',
    title: 'Registrá tu comercio',
    lead: 'Un comercio por socio. Podés cambiar estos datos cuando quieras.',
    submit: 'Registrar comercio',
    pending: 'Registrando…',
    done: 'Registramos tu comercio.',
    alreadyRegistered: 'Ya registraste tu comercio.',
    toBusiness: 'Ir a Mi comercio',
  },
  profilePage: {
    documentTitle: 'Perfil del comercio · Club Libertador',
    title: 'Perfil del comercio',
    submit: 'Guardar cambios',
    pending: 'Guardando…',
    done: 'Guardamos los cambios.',
    notFound: 'Todavía no registraste tu comercio.',
    register: 'Registrar mi comercio',
    back: 'Volver a Mi comercio',
  },
  errors: {
    business_already_registered: 'Ya registraste un comercio: podés editarlo desde Mi comercio.',
    business_suspended: 'El club suspendió tu comercio: no se puede editar.',
    business_not_found: 'Todavía no registraste tu comercio.',
    concurrent_update:
      'Tu comercio cambió mientras lo editabas. Recargá la página e intentá de nuevo.',
    business_plan_required: 'Necesitás el plan Negocios o Premium para tu comercio.',
    rate_limited: 'Hiciste demasiados intentos. Probá en un minuto.',
    default: 'No pudimos guardar tu comercio. Intentá de nuevo.',
  },
} as const
