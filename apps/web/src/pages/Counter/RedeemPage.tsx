import { useParams } from 'react-router'

import {
  RedemptionResultScreen,
  VerifyingScreen,
} from '@/components/sections/counter/RedemptionResultScreen'
import { useRedeemToken } from '@/components/sections/counter/useRedeemToken'
import { redemptionCopy } from '@/data/es-AR/redemption'

// /r/:token (spec 18): the member's QR scanned with the native camera of a paired counter phone.
// Verifies once with the device cookie and answers full screen in green or red; an unpaired phone
// learns nothing about the member (DEC-001).
export default function RedeemPage() {
  const { token = '' } = useParams()
  const outcome = useRedeemToken(token)
  return (
    <>
      <title>{redemptionCopy.result.documentTitle}</title>
      {outcome.kind === 'pending' ? (
        <VerifyingScreen />
      ) : (
        <RedemptionResultScreen outcome={outcome} />
      )}
    </>
  )
}
