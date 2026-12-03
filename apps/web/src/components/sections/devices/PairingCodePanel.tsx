import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { redemptionCopy } from '@/data/es-AR/redemption'
import { paths } from '@/data/paths'
import { useNow } from '@/hooks/useNow'
import type { PairingCodeResponse } from '@/services/api-types'

const copy = redemptionCopy.devices

// Minutes and seconds left (m:ss), never negative.
function countdown(expiresAt: string, now: number): string {
  const seconds = Math.max(0, Math.ceil((Date.parse(expiresAt) - now) / 1000))
  return `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`
}

function CodeValue({ code }: { code: PairingCodeResponse }) {
  const now = useNow()
  if (Date.parse(code.expiresAt) <= now) {
    return (
      <p role="alert" className="text-error">
        {copy.expired}
      </p>
    )
  }
  return (
    <div className="flex flex-col gap-1">
      <p className="sr-only">{copy.codeLabel}</p>
      <p className="font-mono text-display break-all text-ink">{code.code}</p>
      <p className="text-ink-muted tabular-nums">
        {copy.expiresIn(countdown(code.expiresAt, now))}
      </p>
    </div>
  )
}

// The one-time code, large, with its 10-minute countdown and how to use it on the shop's phone.
export function PairingCodePanel({ code }: { code: PairingCodeResponse }) {
  const pairingUrl = `${window.location.origin}${paths.counterPairing}`
  const [openPage, typeCode, scan] = copy.steps
  return (
    <Card as="article" className="flex flex-col gap-4">
      <Heading level={4} as="h2">
        {copy.codeTitle}
      </Heading>
      <CodeValue code={code} />
      <ol className="flex list-decimal flex-col gap-2 pl-6 text-ink">
        <li>
          {openPage} <span className="font-mono break-all">{pairingUrl}</span>
        </li>
        <li>{typeCode}</li>
        <li>{scan}</li>
      </ol>
      <p className="text-ink-subtle">{copy.iphoneNote}</p>
    </Card>
  )
}
