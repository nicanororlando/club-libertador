import type { RouteAccess } from '@/app/routeAccess'
import { paths } from '@/data/paths'
import type { MeResponse, PlanCode } from '@/services/api-types'

// What the app knows about the person using it.
export type Viewer =
  | { kind: 'loading' }
  | { kind: 'anonymous' }
  | { kind: 'member'; me: MeResponse }
  | { kind: 'error'; error: unknown }

export type AccessDecision =
  | { type: 'allow' }
  | { type: 'loading' }
  | { type: 'signIn' }
  | { type: 'redirect'; to: string }
  | { type: 'error' }

const businessPlans: readonly PlanCode[] = ['BUSINESS', 'PREMIUM']

export function hasBusinessPlan(me: MeResponse): boolean {
  return me.entitled && me.plan !== null && businessPlans.includes(me.plan)
}

// The live credential needs a membership with access and a verified email (the API's Entitled
// policy); admins without a membership don't have one.
export function canShowCredential(me: MeResponse): boolean {
  return me.entitled && me.emailVerified
}

function memberDecision(access: RouteAccess, me: MeResponse): AccessDecision {
  if (access === 'session') return { type: 'allow' }
  if (!me.emailVerified) return { type: 'redirect', to: paths.verifyEmail }
  switch (access) {
    case 'subscriber':
      return me.entitled || me.isAdmin ? { type: 'allow' } : { type: 'redirect', to: paths.plans }
    case 'business':
      return hasBusinessPlan(me) ? { type: 'allow' } : { type: 'redirect', to: paths.plans }
    case 'admin':
      return me.isAdmin ? { type: 'allow' } : { type: 'redirect', to: paths.home }
    default:
      return { type: 'allow' }
  }
}

// The guard rule behind every route's `access` (the API enforces the same rules on its side).
export function resolveAccess(access: RouteAccess, viewer: Viewer): AccessDecision {
  if (access === 'public' || access === 'device') return { type: 'allow' }
  switch (viewer.kind) {
    case 'loading':
      return { type: 'loading' }
    case 'anonymous':
      return { type: 'signIn' }
    case 'error':
      return { type: 'error' }
    case 'member':
      return memberDecision(access, viewer.me)
  }
}
