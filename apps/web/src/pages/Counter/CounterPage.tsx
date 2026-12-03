import { ScanLine } from 'lucide-react'
import { useState } from 'react'
import { Navigate, useLocation } from 'react-router'

import { PageLoading } from '@/components/layout/PageLoading'
import { isUnpaired } from '@/components/sections/counter/redemptionErrors'
import {
  RedemptionResultScreen,
  type RedemptionOutcome,
} from '@/components/sections/counter/RedemptionResultScreen'
import { UnpairDeviceButton } from '@/components/sections/counter/UnpairDeviceButton'
import { useCurrentDevice } from '@/components/sections/counter/useCounterDevice'
import { WordsForm } from '@/components/sections/counter/WordsForm'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { LoadError } from '@/components/ui/LoadError'
import { redemptionCopy } from '@/data/es-AR/redemption'
import { paths } from '@/data/paths'
import { cn } from '@/lib/cn'
import { formatDate } from '@/lib/format'
import type { CurrentDeviceResponse } from '@/services/api-types'
import { ApiError } from '@/services/http'

const copy = redemptionCopy.counter

function noticeFrom(state: unknown): string {
  const notice = (state as { notice?: unknown } | null)?.notice
  return typeof notice === 'string' ? notice : ''
}

function PromotionCard({ promotion }: Pick<CurrentDeviceResponse, 'promotion'>) {
  return (
    <Card as="article" className="flex flex-col gap-2">
      <p className="font-mono text-eyebrow text-ink-subtle uppercase">{copy.promotion}</p>
      {promotion ? (
        <>
          <p className="text-card-title break-words text-ink">{promotion.title}</p>
          <p className="text-ink-muted">{copy.promotionExpires(formatDate(promotion.expiresAt))}</p>
        </>
      ) : (
        <p className="text-ink">{copy.noPromotion}</p>
      )}
    </Card>
  )
}

function CounterHome({
  device,
  onOutcome,
}: {
  device: CurrentDeviceResponse
  onOutcome: (outcome: RedemptionOutcome) => void
}) {
  const notice = noticeFrom(useLocation().state)
  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-col gap-1">
        <Heading level={3} as="h1" className="break-words">
          {device.businessName}
        </Heading>
        <p className="text-ink-muted">{copy.device(device.deviceName)}</p>
      </div>
      {/* Stays mounted (as sr-only while empty) so the message is announced. */}
      <output className={cn('block text-primary', !notice && 'sr-only')}>{notice}</output>
      <PromotionCard promotion={device.promotion} />
      <Card as="article" className="flex items-start gap-4 border-primary bg-primary-soft">
        <ScanLine aria-hidden="true" className="size-8 shrink-0 text-primary" />
        <div className="flex flex-col gap-1">
          <Heading level={4} as="h2">
            {copy.scanTitle}
          </Heading>
          <p className="text-ink">{copy.scanDescription}</p>
        </div>
      </Card>
      <WordsForm onOutcome={onOutcome} />
      <div className="flex justify-center">
        <UnpairDeviceButton />
      </div>
    </div>
  )
}

function NotVisibleNotice() {
  return (
    <div role="alert" className="flex flex-col gap-3">
      <Heading level={3} as="h1">
        {copy.notVisible.title}
      </Heading>
      <p className="text-ink-muted">{copy.notVisible.description}</p>
    </div>
  )
}

function CounterContent({ onOutcome }: { onOutcome: (outcome: RedemptionOutcome) => void }) {
  const device = useCurrentDevice()
  if (device.isPending) return <PageLoading label={copy.loading} />
  if (device.isError) {
    if (isUnpaired(device.error)) return <Navigate to={paths.counterPairing} replace />
    if (device.error instanceof ApiError && device.error.code === 'business_not_visible') {
      return <NotVisibleNotice />
    }
    return (
      <LoadError
        message={copy.loadError}
        retryLabel={copy.retry}
        onRetry={() => void device.refetch()}
      />
    )
  }
  return <CounterHome device={device.data} onOutcome={onOutcome} />
}

// /mostrador (spec 18): the paired counter phone's home: its business and promotion, how to scan,
// and the two-word fallback whose result uses the same full-screen answers as a scanned QR.
export default function CounterPage() {
  const [outcome, setOutcome] = useState<RedemptionOutcome>()
  return (
    <>
      <title>{copy.documentTitle}</title>
      {outcome ? (
        <RedemptionResultScreen outcome={outcome} onDone={() => setOutcome(undefined)} />
      ) : (
        <div className="mx-auto flex w-full max-w-md flex-col gap-6 px-6 pt-8 pb-safe-area">
          <CounterContent onOutcome={setOutcome} />
        </div>
      )}
    </>
  )
}
