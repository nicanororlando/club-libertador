export const sessionCopy = {
  signIn: 'Ingresar',
  signInHint: 'Con email y contraseña, Google o un código que te enviamos por email.',
  comingSoon: 'Muy pronto',
  signOut: 'Salir',
  profileMenu: 'Tu perfil',
  defaultName: 'Mi perfil',
  notices: {
    signInUnavailable: 'El ingreso no está configurado en este entorno',
    signInFailed: 'No pudimos abrir el ingreso. Intentá de nuevo.',
    dismiss: 'Cerrar aviso',
  },
  signInRequired: {
    documentTitle: 'Ingresá · Club Libertador',
    title: 'Ingresá para continuar',
    description: 'Esta página es para socios del club.',
  },
  callback: {
    documentTitle: 'Ingresando · Club Libertador',
    loading: 'Ingresando…',
    errorTitle: 'No pudimos completar el ingreso',
    errorDescription: 'El enlace pudo haber vencido. Probá ingresar de nuevo.',
    retry: 'Ingresar de nuevo',
  },
  verifyEmail: {
    documentTitle: 'Verificá tu email · Club Libertador',
    title: 'Verificá tu email',
    description: (email: string) =>
      `Te enviamos un enlace a ${email}. Abrilo para confirmar tu cuenta y después volvé acá.`,
    resend: 'Reenviar email',
    resendIn: (seconds: number) => `Reenviar en ${seconds} s`,
    resent: 'Te enviamos un nuevo email.',
    alreadyVerified: 'Ya verifiqué',
    checking: 'Comprobando…',
    stillUnverified:
      'Todavía no vemos tu email verificado. Revisá tu bandeja de entrada y la carpeta de spam.',
    errors: {
      email_already_verified: 'Tu email ya está verificado.',
      rate_limited: 'Esperá un minuto antes de pedir otro email.',
      identity_unavailable: 'El servicio de ingreso no responde. Probá en unos minutos.',
      default: 'No pudimos enviar el email. Intentá de nuevo.',
      refresh: 'No pudimos comprobar tu email. Intentá de nuevo.',
    },
  },
  memberHome: {
    documentTitle: 'Inicio · Club Libertador',
    greeting: (name: string) => `Hola, ${name}`,
    inactive: 'Todavía no tenés una membresía activa.',
    seePlans: 'Ver planes',
    unverified: 'Verificá tu email para usar el club.',
    verify: 'Verificar email',
    error: 'No pudimos cargar tu membresía.',
  },
} as const
