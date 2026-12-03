import { lazy, type ComponentType, type ReactNode } from 'react'
import {
  createBrowserRouter,
  type IndexRouteObject,
  type NonIndexRouteObject,
  type RouteObject,
} from 'react-router'

import { AppLayout } from '@/components/layout/AppLayout'
import { FullScreenLayout } from '@/components/layout/FullScreenLayout'
import { PageError } from '@/components/layout/PageError'
import { paths } from '@/data/paths'
import { RequireAccess } from '@/features/session/RequireAccess'
import type { RuntimeConfig } from '@/services/config'

import type { RouteAccess } from './routeAccess'
import { RouteBoundary } from './RouteBoundary'

export type { RouteAccess } from './routeAccess'

export interface RouteHandle {
  access: RouteAccess
  // The page's chunk, so it can be loaded ahead of navigation (tests preload every page).
  load: PageDefinition['load']
  fullScreen: boolean
}

export interface PageDefinition {
  path: string
  access: RouteAccess
  load: () => Promise<{ default: ComponentType }>
  // Shown without the site's header, navigation and footer (FullScreenLayout).
  fullScreen?: boolean
}

// Every page is its own lazy chunk, guarded by its access level and contained by a local
// ErrorBoundary + Suspense.
function pageRoute({ access, load, fullScreen = false }: Omit<PageDefinition, 'path'>) {
  const Page = lazy(load)
  const element: ReactNode = (
    <RouteBoundary>
      <RequireAccess access={access}>
        <Page />
      </RequireAccess>
    </RouteBoundary>
  )
  const handle: RouteHandle = { access, load, fullScreen }
  return { element, handle }
}

export function definePage({ path, ...page }: PageDefinition): NonIndexRouteObject {
  return { path, ...pageRoute(page) }
}

// A section's landing page, rendered at its layout's own path.
export function defineIndexPage(page: Omit<PageDefinition, 'path'>): IndexRouteObject {
  return { index: true, ...pageRoute(page) }
}

const home = definePage({
  path: paths.home,
  access: 'public',
  load: () => import('@/pages/Home/HomePage'),
})
const terms = definePage({
  path: paths.terms,
  access: 'public',
  load: () => import('@/pages/Legal/TermsPage'),
})
const privacy = definePage({
  path: paths.privacy,
  access: 'public',
  load: () => import('@/pages/Legal/PrivacyPage'),
})
const notFound = definePage({
  path: '*',
  access: 'public',
  load: () => import('@/pages/NotFound/NotFoundPage'),
})

// The admin area (spec 11): a layout chunk with the section navigation, and one chunk per section.
const adminArea: RouteObject = {
  ...definePage({
    path: paths.admin,
    access: 'admin',
    load: () => import('@/pages/Admin/AdminLayout'),
  }),
  children: [
    defineIndexPage({ access: 'admin', load: () => import('@/pages/Admin/AdminDashboardPage') }),
    definePage({
      path: paths.adminMembers,
      access: 'admin',
      load: () => import('@/pages/Admin/AdminMembersPage'),
    }),
    definePage({
      path: paths.adminCategories,
      access: 'admin',
      load: () => import('@/pages/Admin/AdminCategoriesPage'),
    }),
    definePage({
      path: paths.adminBusinesses,
      access: 'admin',
      load: () => import('@/pages/Admin/AdminBusinessesPage'),
    }),
    definePage({
      path: paths.adminPromotions,
      access: 'admin',
      load: () => import('@/pages/Admin/AdminPromotionsPage'),
    }),
    definePage({
      path: paths.adminRedemptions,
      access: 'admin',
      load: () => import('@/pages/Admin/AdminRedemptionsPage'),
    }),
  ],
}

export const pageRoutes: RouteObject[] = [
  home,
  definePage({
    path: paths.plans,
    access: 'public',
    load: () => import('@/pages/Plans/PlansPage'),
  }),
  definePage({
    path: paths.callback,
    access: 'public',
    load: () => import('@/pages/Callback/CallbackPage'),
  }),
  definePage({
    path: paths.signIn,
    access: 'public',
    load: () => import('@/pages/SignIn/SignInPage'),
  }),
  definePage({
    path: paths.verifyEmail,
    access: 'session',
    load: () => import('@/pages/VerifyEmail/VerifyEmailPage'),
  }),
  terms,
  privacy,
  definePage({
    path: paths.account,
    access: 'session',
    load: () => import('@/pages/Account/AccountPage'),
  }),
  definePage({
    path: paths.accountDeleted,
    access: 'public',
    load: () => import('@/pages/AccountDeleted/AccountDeletedPage'),
  }),
  definePage({
    path: paths.membership,
    access: 'session',
    load: () => import('@/pages/Membership/MembershipPage'),
  }),
  definePage({
    path: paths.membershipCancel,
    access: 'session',
    load: () => import('@/pages/Membership/CancelMembershipPage'),
  }),
  definePage({
    path: paths.business,
    access: 'session',
    load: () => import('@/pages/Business/BusinessPage'),
  }),
  definePage({
    path: paths.businessRegister,
    access: 'business',
    load: () => import('@/pages/Business/BusinessRegisterPage'),
  }),
  definePage({
    path: paths.businessProfile,
    access: 'business',
    load: () => import('@/pages/Business/BusinessProfilePage'),
  }),
  definePage({
    path: paths.businessPromotion,
    access: 'business',
    load: () => import('@/pages/Business/BusinessPromotionPage'),
  }),
  definePage({
    path: paths.businessDevices,
    access: 'business',
    load: () => import('@/pages/Business/BusinessDevicesPage'),
  }),
  // The shop's phone (spec 18): no member session, only the paired-device cookie; full screen.
  definePage({
    path: paths.counterPairing,
    access: 'public',
    fullScreen: true,
    load: () => import('@/pages/Counter/CounterPairingPage'),
  }),
  definePage({
    path: paths.counter,
    access: 'device',
    fullScreen: true,
    load: () => import('@/pages/Counter/CounterPage'),
  }),
  definePage({
    path: paths.redeem,
    access: 'device',
    fullScreen: true,
    load: () => import('@/pages/Counter/RedeemPage'),
  }),
  definePage({
    path: paths.promotion,
    access: 'subscriber',
    load: () => import('@/pages/Promotion/PromotionPage'),
  }),
  // The content depends on the member's entitlement (spec 17), so any signed-in member gets in.
  definePage({
    path: paths.credential,
    access: 'session',
    fullScreen: true,
    load: () => import('@/pages/Credential/CredentialPage'),
  }),
  adminArea,
  notFound,
]

// Pre-launch mode exposes only the landing, the legal pages and the 404 page (spec 08).
export const prelaunchPageRoutes: RouteObject[] = [home, terms, privacy, notFound]

// Local stand-ins for external services (DEC-010), routed only in the local environment.
export const localPageRoutes: RouteObject[] = [
  definePage({
    path: paths.devCheckout,
    access: 'session',
    load: () => import('@/pages/DevCheckout/DevCheckoutPage'),
  }),
]

export function pageRoutesFor({
  launchMode,
  environment,
}: Pick<RuntimeConfig, 'launchMode' | 'environment'>): RouteObject[] {
  if (launchMode === 'PRELAUNCH') return prelaunchPageRoutes
  return environment === 'local' ? [...localPageRoutes, ...pageRoutes] : pageRoutes
}

function isFullScreen(route: RouteObject): boolean {
  return (route.handle as RouteHandle | undefined)?.fullScreen === true
}

const routeError = (
  <main>
    <PageError />
  </main>
)

export function buildRoutes(pages: RouteObject[]): RouteObject[] {
  return [
    {
      element: <AppLayout />,
      errorElement: routeError,
      children: pages.filter((page) => !isFullScreen(page)),
    },
    {
      element: <FullScreenLayout />,
      errorElement: routeError,
      children: pages.filter(isFullScreen),
    },
  ]
}

export function createAppRouter(config: RuntimeConfig) {
  return createBrowserRouter(buildRoutes(pageRoutesFor(config)))
}
