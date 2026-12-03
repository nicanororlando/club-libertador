import type { LinkItem } from '../types'
import { paths } from '../paths'

export const footer = {
  tagline: 'El club de descuentos de Libertador San Martín.',
  copyright: (year: number) => `© ${year} Club Libertador`,
  legalNavigation: 'Legales',
  links: [
    { id: 'terminos', label: 'Términos', to: paths.terms },
    { id: 'privacidad', label: 'Privacidad', to: paths.privacy },
    // Direct cancellation, linked from every page (consumer rule, security.md §3).
    { id: 'baja', label: 'Botón de baja', to: paths.membershipCancel },
  ] satisfies readonly LinkItem[],
} as const
