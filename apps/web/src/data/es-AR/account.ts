import { ACCOUNT_DELETION_CONFIRMATION } from '@/services/api-types'

export const accountCopy = {
  documentTitle: 'Mi cuenta · Club Libertador',
  title: 'Mi cuenta',
  profile: {
    title: 'Tus datos',
    name: 'Nombre',
    email: 'Email',
    note: 'Tu nombre y tu email se cambian desde el servicio de ingreso.',
  },
  export: {
    title: 'Descargar mis datos',
    description: 'Bajá un archivo con toda la información que el club guarda sobre vos.',
    action: 'Descargar mis datos',
    pending: 'Preparando el archivo…',
    done: 'Listo. Revisá tus descargas.',
    errors: {
      rate_limited: 'Ya descargaste tus datos varias veces en la última hora. Probá más tarde.',
      default: 'No pudimos descargar tus datos. Intentá de nuevo.',
    },
  },
  preferences: {
    title: 'Preferencias',
    description: 'Se guardan en tu cuenta y se aplican en todos tus dispositivos.',
    loading: 'Cargando tus preferencias…',
    loadError: 'No pudimos cargar tus preferencias.',
    retry: 'Reintentar',
    saved: 'Preferencias guardadas.',
    saveError: 'No pudimos guardar tus preferencias. Probá de nuevo.',
    theme: {
      legend: 'Tema',
      options: { SYSTEM: 'Como el dispositivo', LIGHT: 'Claro', DARK: 'Oscuro' },
      systemNow: { light: '(ahora claro)', dark: '(ahora oscuro)' },
    },
    textSize: {
      legend: 'Tamaño de letra',
      options: { NORMAL: 'Normal', LARGE: 'Grande' },
    },
    favorites: {
      legend: 'Rubros favoritos',
      hint: (max: number) =>
        `Elegí hasta ${max}. Aparecen primero en las promociones, en el orden en que los elegís.`,
      limitReached: (max: number) => `Ya elegiste ${max} rubros. Quitá uno para elegir otro.`,
      none: 'Todavía no hay rubros para elegir.',
    },
    notifications: {
      legend: 'Avisos',
      label: 'Avisarme de nuevas promociones',
      hint: 'Te avisamos en este dispositivo cuando un comercio de tus rubros favoritos publica una promoción, como máximo una vez por día.',
      noFavorites: 'Elegí al menos un rubro favorito para recibir avisos.',
      checking: 'Revisando si este dispositivo puede recibir avisos…',
      states: {
        'install-required':
          'Instalá la app para recibir avisos: en Safari tocá Compartir y después "Agregar a inicio".',
        unsupported: 'Este navegador no puede recibir avisos.',
        unavailable: 'Los avisos no están disponibles por ahora.',
        denied:
          'Bloqueaste los avisos de Club Libertador en este navegador. Para recibirlos, permitilos en la configuración del navegador.',
      },
      problems: {
        not_allowed:
          'Para recibir avisos, permití las notificaciones cuando el navegador te pregunte.',
        unavailable: 'Los avisos no están disponibles por ahora.',
        enable_failed: 'No pudimos activar los avisos. Probá de nuevo.',
        disable_failed: 'No pudimos desactivar los avisos. Probá de nuevo.',
      },
    },
  },
  delete: {
    title: 'Eliminar mi cuenta',
    description: 'Borra tu cuenta y tus datos personales. Si tenés una suscripción, se cancela.',
    action: 'Eliminar mi cuenta',
    dialog: {
      title: '¿Eliminar tu cuenta?',
      consequences: [
        'Se cancela tu suscripción y no vas a poder volver a ingresar con esta cuenta.',
        'Si tenés un comercio, se borran su perfil y su promoción.',
        'Tus canjes quedan solo como números anónimos para los comercios.',
        'No se puede deshacer.',
      ],
      confirmLabel: `Escribí ${ACCOUNT_DELETION_CONFIRMATION} para confirmar`,
      mismatch: `Escribí ${ACCOUNT_DELETION_CONFIRMATION} en mayúsculas.`,
      cancel: 'Cancelar',
      submit: 'Eliminar definitivamente',
      pending: 'Eliminando…',
      errors: {
        deletion_in_progress: 'Ya estamos eliminando tu cuenta.',
        rate_limited: 'Hiciste demasiados intentos. Probá más tarde.',
        default: 'No pudimos eliminar tu cuenta. Intentá de nuevo.',
      },
    },
  },
} as const

export const accountDeletedCopy = {
  documentTitle: 'Cuenta eliminada · Club Libertador',
  title: 'Tu cuenta fue eliminada',
  description:
    'Estamos borrando tus datos personales. Gracias por haber sido parte del Club Libertador.',
  action: 'Volver al inicio',
} as const
