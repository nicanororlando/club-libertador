import { useMutation, useQueryClient } from '@tanstack/react-query'

import { useSession } from '@/features/session/sessionContext'
import { sessionKeys } from '@/features/session/useMe'
import { useCooldown } from '@/hooks/useCooldown'
import { ApiError } from '@/services/http'
import { getMe, sendVerificationEmail } from '@/services/users'

const resendCooldownSeconds = 60

export type ResendErrorCode =
  'email_already_verified' | 'rate_limited' | 'identity_unavailable' | 'default'

function resendErrorCode(error: unknown): ResendErrorCode {
  if (!(error instanceof ApiError)) return 'default'
  switch (error.code) {
    case 'email_already_verified':
    case 'rate_limited':
    case 'identity_unavailable':
      return error.code
    default:
      return 'default'
  }
}

// Resends the verification email (with a 60 s cooldown) and checks whether the email is verified
// now, with a fresh token so the API sees the new `email_verified` claim.
export function useVerifyEmail() {
  const queryClient = useQueryClient()
  const { refreshSession } = useSession()
  const cooldown = useCooldown()

  const resend = useMutation({
    mutationFn: sendVerificationEmail,
    onSuccess: () => cooldown.start(resendCooldownSeconds),
  })

  const check = useMutation({
    mutationFn: async () => {
      await refreshSession()
      const me = await queryClient.fetchQuery({
        queryKey: sessionKeys.me,
        queryFn: ({ signal }) => getMe(signal),
        staleTime: 0,
      })
      return me.emailVerified
    },
  })

  return {
    resend,
    resendError: resend.isError ? resendErrorCode(resend.error) : undefined,
    cooldownSeconds: cooldown.remaining,
    check,
  }
}
