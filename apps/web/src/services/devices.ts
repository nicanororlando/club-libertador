import type {
  CurrentDeviceResponse,
  DeviceResponse,
  PairDeviceRequest,
  PairedDeviceResponse,
  PairingCodeResponse,
} from './api-types'
import { apiRequest } from './http'

// Counter devices (spec 18). The owner's routes use the member's token; the counter's own routes
// use only the paired-device cookie (auth `device`), so a 401 there never starts a sign-in.
const ownerDevices = '/api/v1/businesses/me/devices'
const counterDevice = '/api/v1/devices'

export const deviceKeys = {
  mine: ['redemption', 'devices', 'mine'] as const,
  current: ['redemption', 'devices', 'current'] as const,
}

export async function createPairingCode(): Promise<PairingCodeResponse> {
  const { content } = await apiRequest<PairingCodeResponse>(`${ownerDevices}/pairing-codes`, {
    method: 'POST',
  })
  return content
}

export async function listMyDevices(signal?: AbortSignal): Promise<DeviceResponse[]> {
  const { content } = await apiRequest<DeviceResponse[] | null>(ownerDevices, { signal })
  return content ?? []
}

export async function revokeMyDevice(deviceId: string): Promise<void> {
  await apiRequest(`${ownerDevices}/${encodeURIComponent(deviceId)}`, { method: 'DELETE' })
}

// Pairs this phone with the owner's code; the API sets the device cookie (anonymous route).
export async function pairDevice(body: PairDeviceRequest): Promise<PairedDeviceResponse> {
  const { content } = await apiRequest<PairedDeviceResponse>(counterDevice, {
    method: 'POST',
    body,
    auth: 'device',
  })
  return content
}

// This counter device, its business and the promotion it redeems; 401 device_not_paired otherwise.
export async function getCurrentDevice(signal?: AbortSignal): Promise<CurrentDeviceResponse> {
  const { content } = await apiRequest<CurrentDeviceResponse>(`${counterDevice}/me`, {
    signal,
    auth: 'device',
  })
  return content
}

export async function unpairCurrentDevice(): Promise<void> {
  await apiRequest(`${counterDevice}/me`, { method: 'DELETE', auth: 'device' })
}
