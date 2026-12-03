import { describe, expect, it } from 'vitest'

import { primaryNavigation } from '@/data/es-AR/navigation'
import type { NavItem } from '@/data/types'
import { mockMe } from '@/mocks/data'
import type { MeResponse } from '@/services/api-types'

import { resolveAccess, type Viewer } from './access'
import { visibleNavigation } from './navigation'

const member = (overrides: Partial<MeResponse> = {}): Viewer => ({
  kind: 'member',
  me: { ...mockMe, ...overrides },
})

describe('resolveAccess', () => {
  it.each(['public', 'device'] as const)('lets anyone open %s pages', (access) => {
    expect(resolveAccess(access, { kind: 'anonymous' })).toEqual({ type: 'allow' })
    expect(resolveAccess(access, { kind: 'loading' })).toEqual({ type: 'allow' })
  })

  it('waits while the session or the member is loading', () => {
    expect(resolveAccess('session', { kind: 'loading' })).toEqual({ type: 'loading' })
  })

  it('asks visitors to sign in', () => {
    expect(resolveAccess('subscriber', { kind: 'anonymous' })).toEqual({ type: 'signIn' })
  })

  it('shows an error when the member could not be loaded', () => {
    expect(resolveAccess('session', { kind: 'error', error: new Error('x') })).toEqual({
      type: 'error',
    })
  })

  it('lets any signed-in member open session pages, verified or not', () => {
    expect(resolveAccess('session', member({ emailVerified: false }))).toEqual({ type: 'allow' })
  })

  it.each(['subscriber', 'business', 'admin'] as const)(
    'sends unverified members of %s pages to /verificar-email',
    (access) => {
      expect(resolveAccess(access, member({ emailVerified: false, isAdmin: true }))).toEqual({
        type: 'redirect',
        to: '/verificar-email',
      })
    },
  )

  it('sends members without a membership to /planes, and lets entitled members and admins in', () => {
    expect(resolveAccess('subscriber', member())).toEqual({ type: 'redirect', to: '/planes' })
    expect(resolveAccess('subscriber', member({ entitled: true, plan: 'CUSTOMER' }))).toEqual({
      type: 'allow',
    })
    expect(resolveAccess('subscriber', member({ isAdmin: true }))).toEqual({ type: 'allow' })
  })

  it('lets only entitled Business and Premium members open business pages', () => {
    expect(resolveAccess('business', member({ entitled: true, plan: 'CUSTOMER' }))).toEqual({
      type: 'redirect',
      to: '/planes',
    })
    expect(resolveAccess('business', member({ entitled: true, plan: 'PREMIUM' }))).toEqual({
      type: 'allow',
    })
    expect(resolveAccess('business', member({ entitled: false, plan: 'BUSINESS' }))).toEqual({
      type: 'redirect',
      to: '/planes',
    })
  })

  it('lets only admins open admin pages', () => {
    expect(resolveAccess('admin', member())).toEqual({ type: 'redirect', to: '/' })
    expect(resolveAccess('admin', member({ isAdmin: true }))).toEqual({ type: 'allow' })
  })
})

describe('visibleNavigation', () => {
  const items: NavItem[] = [
    ...primaryNavigation,
    { id: 'miembros', label: 'Socios', to: '/socios', icon: 'home', audience: 'member' },
  ]
  const labels = (viewer: Viewer, prelaunch = false) =>
    visibleNavigation(items, viewer, prelaunch).map((item) => item.label)

  it('shows visitors Inicio and Planes', () => {
    expect(labels({ kind: 'anonymous' })).toEqual(['Inicio', 'Planes'])
  })

  it('shows members their items, plus Mi comercio with a business plan and Admin for admins', () => {
    expect(labels(member())).toEqual(['Inicio', 'Socios'])
    expect(labels(member({ entitled: true, plan: 'BUSINESS' }))).toEqual([
      'Inicio',
      'Credencial',
      'Mi comercio',
      'Socios',
    ])
    expect(labels(member({ isAdmin: true }))).toEqual(['Inicio', 'Admin', 'Socios'])
  })

  it('shows Credencial only to members whose membership gives access, with a verified email', () => {
    expect(labels(member({ entitled: true, plan: 'CUSTOMER' }))).toContain('Credencial')
    expect(labels(member({ entitled: true, emailVerified: false }))).not.toContain('Credencial')
  })

  it('shows only the items for everyone while loading and before launch', () => {
    expect(labels({ kind: 'loading' })).toEqual(['Inicio'])
    expect(labels({ kind: 'anonymous' }, true)).toEqual(['Inicio'])
  })
})
