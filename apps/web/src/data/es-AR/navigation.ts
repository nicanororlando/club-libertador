import type { NavItem, LinkItem } from '../types'
import { paths } from '../paths'

// Each item appears once its route exists.
export const primaryNavigation: readonly NavItem[] = [
  { id: 'inicio', label: 'Inicio', to: paths.home, icon: 'home', audience: 'everyone' },
  { id: 'planes', label: 'Planes', to: paths.plans, icon: 'plans', audience: 'visitor' },
  {
    id: 'credencial',
    label: 'Credencial',
    to: paths.credential,
    icon: 'credential',
    audience: 'entitled',
  },
  {
    id: 'comercio',
    label: 'Mi comercio',
    to: paths.business,
    icon: 'business',
    audience: 'business',
  },
  { id: 'admin', label: 'Admin', to: paths.admin, icon: 'admin', audience: 'admin' },
]

export const profileNavigation: readonly LinkItem[] = [
  { id: 'cuenta', label: 'Mi cuenta', to: paths.account },
  { id: 'membresia', label: 'Mi membresía', to: paths.membership },
]

// The admin area's sections (spec 11).
export const adminNavigation: readonly LinkItem[] = [
  { id: 'resumen', label: 'Resumen', to: paths.admin },
  { id: 'socios', label: 'Socios', to: paths.adminMembers },
  { id: 'comercios', label: 'Comercios', to: paths.adminBusinesses },
  { id: 'promociones', label: 'Promociones', to: paths.adminPromotions },
  { id: 'canjes', label: 'Canjes', to: paths.adminRedemptions },
  { id: 'categorias', label: 'Categorías', to: paths.adminCategories },
]
