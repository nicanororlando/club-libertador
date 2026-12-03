import type { AdminMemberStatus, BusinessStatus, PromotionStatus } from '@/services/api-types'
import type { AdminMembersSort } from '@/services/adminMembers'
import type { AdminBusinessesSort } from '@/services/adminCatalog'
import type { AdminRedemptionsFilters } from '@/services/adminRedemptions'

export interface MemberListFilters {
  q: string
  status: AdminMemberStatus | undefined
  sort: AdminMembersSort
}

export interface BusinessListFilters {
  q: string
  status: BusinessStatus | undefined
  sort: AdminBusinessesSort
}

export interface PromotionListFilters {
  status: PromotionStatus | undefined
  businessId: string | undefined
}

// Every admin query starts with 'admin', so a change can refresh the whole area at once.
export const adminKeys = {
  all: ['admin'] as const,
  memberStats: ['admin', 'stats', 'members'] as const,
  memberList: (filters: MemberListFilters) => ['admin', 'members', 'list', filters] as const,
  member: (memberId: string) => ['admin', 'members', 'detail', memberId] as const,
  categories: ['admin', 'categories'] as const,
  catalogStats: ['admin', 'stats', 'catalog'] as const,
  businessList: (filters: BusinessListFilters) => ['admin', 'businesses', 'list', filters] as const,
  business: (businessId: string) => ['admin', 'businesses', 'detail', businessId] as const,
  businessSearch: (q: string, status: BusinessStatus | undefined) =>
    ['admin', 'businesses', 'search', q, status ?? 'ALL'] as const,
  promotionList: (filters: PromotionListFilters) =>
    ['admin', 'promotions', 'list', filters] as const,
  redemptionStats: ['admin', 'stats', 'redemptions'] as const,
  redemptionList: (filters: AdminRedemptionsFilters) =>
    ['admin', 'redemptions', 'list', filters] as const,
}
