import { DEV_AUTH_LIMITS } from '@/services/api-types'

// The local sign-in page (DEC-010): only the local development environment shows it; deployed
// environments sign in on Auth0 Universal Login.
export const signInCopy = {
  documentTitle: 'Ingresar · Club Libertador',
  title: 'Ingresá al club',
  lead: 'Usá tu email y tu contraseña, o creá una cuenta nueva.',
  tabsLabel: 'Ingresar o crear una cuenta',
  tabs: {
    signIn: 'Ingresar',
    signUp: 'Crear cuenta',
  },
  fields: {
    name: 'Nombre',
    email: 'Email',
    password: 'Contraseña',
    passwordHint: `Entre ${DEV_AUTH_LIMITS.passwordMin} y ${DEV_AUTH_LIMITS.passwordMax} caracteres.`,
  },
  submit: {
    signIn: 'Ingresar',
    signUp: 'Crear cuenta',
    pending: 'Un momento…',
  },
  google: {
    action: 'Continuar con Google',
    unavailable: 'Disponible próximamente',
  },
  divider: 'o',
  validation: {
    nameRequired: 'Escribí tu nombre.',
    nameTooLong: `Usá hasta ${DEV_AUTH_LIMITS.nameMax} caracteres.`,
    emailRequired: 'Escribí tu email.',
    emailInvalid: 'Escribí un email válido, por ejemplo nombre@dominio.com.',
    passwordRequired: 'Escribí tu contraseña.',
    passwordLength: `La contraseña debe tener entre ${DEV_AUTH_LIMITS.passwordMin} y ${DEV_AUTH_LIMITS.passwordMax} caracteres.`,
  },
  errors: {
    invalid_credentials: 'El email o la contraseña no son correctos.',
    email_taken: 'Ya hay una cuenta con ese email. Ingresá con tu contraseña.',
    rate_limited: 'Hiciste demasiados intentos. Esperá un minuto y probá de nuevo.',
    validation: 'Revisá los datos e intentá de nuevo.',
    default: 'No pudimos completar el ingreso. Intentá de nuevo.',
  },
} as const
