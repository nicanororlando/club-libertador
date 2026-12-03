import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'

import { redemptionCopy } from '@/data/es-AR/redemption'
import { clock } from '@/lib/clock'
import type { PairingCodeResponse } from '@/services/api-types'
import { createPairingCode, deviceKeys, listMyDevices, revokeMyDevice } from '@/services/devices'
import { ApiError } from '@/services/http'

// While a pairing code is valid, the list refreshes so the newly paired phone shows up.
const PAIRING_POLL_MS = 5000

export function useMyDevices(code: PairingCodeResponse | undefined) {
  return useQuery({
    queryKey: deviceKeys.mine,
    queryFn: ({ signal }) => listMyDevices(signal),
    refetchInterval: () =>
      code && Date.parse(code.expiresAt) > clock.now() ? PAIRING_POLL_MS : false,
  })
}

export function useCreatePairingCode() {
  return useMutation({ mutationFn: createPairingCode })
}

export function useRevokeDevice() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: revokeMyDevice,
    onSuccess: () => queryClient.invalidateQueries({ queryKey: deviceKeys.mine }),
  })
}

const errors: Partial<Record<string, string>> = redemptionCopy.devices.errors

export function deviceErrorMessage(error: unknown): string {
  const fallback = redemptionCopy.devices.errors.default
  if (!(error instanceof ApiError)) return fallback
  const message = errors[error.code]
  if (message) return message
  return error.status === 429 ? redemptionCopy.devices.errors.rate_limited : fallback
}
