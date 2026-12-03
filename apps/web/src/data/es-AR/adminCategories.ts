import { CATEGORY_LIMITS } from '@/services/api-types'

const { nameMin, nameMax, sortOrderMin, sortOrderMax } = CATEGORY_LIMITS

// The admin categories section (spec 12).
export const adminCategoriesCopy = {
  documentTitle: 'Categorías · Administración · Club Libertador',
  title: 'Categorías',
  description: 'Agrupan las promociones del club. Los socios las ven en este orden.',
  create: 'Nueva categoría',
  table: {
    caption: 'Categorías de comercios',
    name: 'Nombre',
    sortOrder: 'Orden',
    actions: 'Acciones',
    empty: 'Todavía no hay categorías.',
    error: 'No pudimos cargar las categorías.',
    retry: 'Reintentar',
    loading: 'Cargando categorías…',
  },
  actions: {
    moveUp: (name: string) => `Subir ${name}`,
    moveDown: (name: string) => `Bajar ${name}`,
    edit: (name: string) => `Editar ${name}`,
    delete: (name: string) => `Eliminar ${name}`,
    moved: (name: string) => `${name} cambió de lugar.`,
  },
  form: {
    name: 'Nombre',
    nameHint: `Entre ${nameMin} y ${nameMax} caracteres.`,
    nameInvalid: `Escribí un nombre de ${nameMin} a ${nameMax} caracteres.`,
    sortOrder: 'Orden',
    sortOrderHint: `Un número entre ${sortOrderMin} y ${sortOrderMax}; los más bajos van primero.`,
    sortOrderInvalid: `Elegí un número entero entre ${sortOrderMin} y ${sortOrderMax}.`,
    pending: 'Guardando…',
    cancel: 'Cancelar',
  },
  createDialog: {
    title: 'Nueva categoría',
    submit: 'Crear categoría',
    done: (name: string) => `Creaste la categoría ${name}.`,
  },
  editDialog: {
    title: (name: string) => `Editar ${name}`,
    submit: 'Guardar cambios',
    done: (name: string) => `Guardaste la categoría ${name}.`,
  },
  deleteDialog: {
    title: (name: string) => `¿Eliminar la categoría ${name}?`,
    description: 'Solo se puede eliminar si ningún comercio la usa. No se puede deshacer.',
    confirm: 'Eliminar categoría',
    pending: 'Eliminando…',
    cancel: 'Cancelar',
    done: (name: string) => `Eliminaste la categoría ${name}.`,
  },
  errors: {
    category_in_use: 'La categoría tiene comercios asignados.',
    category_name_taken: 'Ya existe una categoría con ese nombre.',
    category_not_found: 'Esta categoría ya no existe. Revisá la lista.',
    concurrent_update:
      'Otra persona cambió esta categoría recién. Revisá la lista y probá de nuevo.',
    validation: 'Revisá el nombre y el orden.',
    rate_limited: 'Hiciste demasiados cambios seguidos. Esperá un minuto.',
    default: 'No pudimos guardar el cambio. Intentá de nuevo.',
  },
} as const
