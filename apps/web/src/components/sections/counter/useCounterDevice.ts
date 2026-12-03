import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'

import type { PairDeviceRequest } from '@/services/api-types'
import { deviceKeys, getCurrentDevice, pairDevice, unpairCurrentDevice } from '@/services/devices'
import { redeem } from '@/services/redemptions'

// This phone as a counter device: its business and promotion (401 when it isn't paired).
export function useCurrentDevice() {
  return useQuery({
    queryKey: deviceKeys.current,
    queryFn: ({ signal }) => getCurrentDevice(signal),
  })
}

// Pairing or unpairing changes what GET /devices/me answers, so its last answer is dropped.
function useForgetCurrentDevice() {
  const queryClient = useQueryClient()
  return () => queryClient.removeQueries({ queryKey: deviceKeys.current })
}

export function usePairDevice() {
  const forget = useForgetCurrentDevice()
  return useMutation({
    mutationFn: (body: PairDeviceRequest) => pairDevice(body),
    onSuccess: forget,
  })
}

export function useUnpairDevice() {
  const forget = useForgetCurrentDevice()
  return useMutation({ mutationFn: unpairCurrentDevice, onSuccess: forget })
}

export function useRedeemWords() {
  return useMutation({ mutationFn: (words: [string, string]) => redeem({ words }) })
}
