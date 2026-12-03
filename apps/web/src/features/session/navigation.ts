import { useIsPrelaunch } from '@/app/runtimeConfig'
import { primaryNavigation } from '@/data/es-AR/navigation'
import type { NavAudience, NavItem } from '@/data/types'

import { canShowCredential, hasBusinessPlan, type Viewer } from './access'
import { useViewer } from './useViewer'

function isVisibleTo(audience: NavAudience, viewer: Viewer): boolean {
  switch (audience) {
    case 'everyone':
      return true
    case 'visitor':
      return viewer.kind === 'anonymous'
    case 'member':
      return viewer.kind === 'member'
    case 'entitled':
      return viewer.kind === 'member' && canShowCredential(viewer.me)
    case 'business':
      return viewer.kind === 'member' && hasBusinessPlan(viewer.me)
    case 'admin':
      return viewer.kind === 'member' && viewer.me.isAdmin
  }
}

export function visibleNavigation(
  items: readonly NavItem[],
  viewer: Viewer,
  prelaunch: boolean,
): NavItem[] {
  if (prelaunch) return items.filter((item) => item.audience === 'everyone')
  return items.filter((item) => isVisibleTo(item.audience, viewer))
}

export function useNavigation(): NavItem[] {
  return visibleNavigation(primaryNavigation, useViewer(), useIsPrelaunch())
}
