import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'

import type { BusinessResponse } from '@/services/api-types'
import {
  businessKeys,
  getMyBusiness,
  registerBusiness,
  updateMyBusiness,
} from '@/services/businesses'

export function useMyBusiness(enabled = true) {
  return useQuery({
    queryKey: businessKeys.mine,
    queryFn: ({ signal }) => getMyBusiness(signal),
    enabled,
  })
}

function useStoreBusiness() {
  const queryClient = useQueryClient()
  return (business: BusinessResponse) => queryClient.setQueryData(businessKeys.mine, business)
}

export function useRegisterBusiness() {
  const store = useStoreBusiness()
  return useMutation({ mutationFn: registerBusiness, onSuccess: store })
}

export function useUpdateBusiness() {
  const store = useStoreBusiness()
  return useMutation({ mutationFn: updateMyBusiness, onSuccess: store })
}
