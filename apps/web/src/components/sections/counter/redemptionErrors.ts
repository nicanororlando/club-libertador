import { redemptionCopy, type RedemptionMessage } from '@/data/es-AR/redemption'
import { ApiError } from '@/services/http'

const messages: Partial<Record<string, RedemptionMessage>> = redemptionCopy.errors

function limitOf(error: ApiError): unknown {
  return error.errors.find((item) => item.code === error.code)?.detail?.limit
}

// The red screen for a failed verification (spec 18; limits from spec 21). Errors carry no member
// data, and neither does any message.
export function redemptionMessage(error: unknown): RedemptionMessage {
  if (!(error instanceof ApiError)) return redemptionCopy.errors.default
  if (error.code === 'redemption_limit_reached') {
    return limitOf(error) === 'ONCE_PER_DAY'
      ? redemptionCopy.limitReached.ONCE_PER_DAY
      : redemptionCopy.limitReached.ONCE_PER_PROMOTION
  }
  const message = messages[error.code]
  if (message) return message
  if (error.status === 401) return redemptionCopy.errors.device_not_paired
  if (error.status === 429) return redemptionCopy.errors.rate_limited
  return redemptionCopy.errors.default
}

// Any 401 on a device call means this phone has no valid pairing.
export function isUnpaired(error: unknown): boolean {
  return error instanceof ApiError && error.status === 401
}
