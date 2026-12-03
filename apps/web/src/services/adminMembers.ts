import type {
  AdminMemberDetail,
  AdminMemberStatus,
  AdminMemberSummary,
  ComplimentaryRequest,
  MemberStatsResponse,
} from './api-types'
import { apiRequest } from './http'

// The members admin API (spec 11): every route needs an admin with MFA (403 otherwise).
const base = '/api/v1/admin/members'

export type AdminMembersSort = 'createdAt' | '-createdAt' | 'email' | '-email'

export interface AdminMembersQuery {
  q?: string
  status?: AdminMemberStatus
  sort?: AdminMembersSort
  offset: number
  limit: number
}

export interface AdminMembersPage {
  members: AdminMemberSummary[]
  offset: number
  limit: number
  total: number
}

function memberPath(memberId: string): string {
  return `${base}/${encodeURIComponent(memberId)}`
}

function searchParams({ q, status, sort, offset, limit }: AdminMembersQuery): URLSearchParams {
  const params = new URLSearchParams({ offset: String(offset), limit: String(limit) })
  if (q) params.set('q', q)
  if (status) params.set('status', status)
  if (sort) params.set('sort', sort)
  return params
}

export async function listAdminMembers(
  query: AdminMembersQuery,
  signal?: AbortSignal,
): Promise<AdminMembersPage> {
  const { content, metadata } = await apiRequest<AdminMemberSummary[] | null>(
    `${base}?${searchParams(query)}`,
    { signal },
  )
  const members = content ?? []
  const pagination = metadata.pagination ?? {
    offset: query.offset,
    limit: query.limit,
    total: query.offset + members.length,
  }
  return { members, ...pagination }
}

export async function getAdminMember(
  memberId: string,
  signal?: AbortSignal,
): Promise<AdminMemberDetail> {
  const { content } = await apiRequest<AdminMemberDetail>(memberPath(memberId), { signal })
  return content
}

export async function grantComplimentaryAccess(
  memberId: string,
  body: ComplimentaryRequest,
): Promise<AdminMemberDetail> {
  const { content } = await apiRequest<AdminMemberDetail>(`${memberPath(memberId)}/complimentary`, {
    method: 'POST',
    body,
  })
  return content
}

export async function endComplimentaryAccess(memberId: string): Promise<void> {
  await apiRequest(`${memberPath(memberId)}/complimentary`, { method: 'DELETE' })
}

export async function setAdminRole(memberId: string, isAdmin: boolean): Promise<void> {
  await apiRequest(`${memberPath(memberId)}/roles/admin`, { method: isAdmin ? 'PUT' : 'DELETE' })
}

export async function getMemberStats(signal?: AbortSignal): Promise<MemberStatsResponse> {
  const { content } = await apiRequest<MemberStatsResponse>('/api/v1/admin/stats/members', {
    signal,
  })
  return content
}
