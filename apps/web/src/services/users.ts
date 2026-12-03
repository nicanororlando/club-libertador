import {
  ACCOUNT_DELETION_CONFIRMATION,
  type DeleteAccountRequest,
  type MeResponse,
} from './api-types'
import { apiDownload, apiRequest, type DownloadedFile } from './http'

export const EXPORT_FILENAME = 'club-libertador-datos.json'

export async function getMe(signal?: AbortSignal): Promise<MeResponse> {
  const { content } = await apiRequest<MeResponse>('/api/v1/users/me', { signal })
  return content
}

export async function sendVerificationEmail(): Promise<void> {
  await apiRequest('/api/v1/users/me/verification-email', { method: 'POST' })
}

export async function exportMyData(): Promise<DownloadedFile> {
  return apiDownload('/api/v1/users/me/export')
}

export async function deleteMyAccount(): Promise<void> {
  const body: DeleteAccountRequest = { confirm: ACCOUNT_DELETION_CONFIRMATION }
  await apiRequest('/api/v1/users/me', { method: 'DELETE', body })
}
