import { Smartphone } from 'lucide-react'
import { useState } from 'react'

import { PageLoading } from '@/components/layout/PageLoading'
import { useMyBusiness } from '@/components/sections/business/useBusiness'
import { DeviceList, RevokeDeviceDialog } from '@/components/sections/devices/DeviceList'
import { PairingCodePanel } from '@/components/sections/devices/PairingCodePanel'
import {
  deviceErrorMessage,
  useCreatePairingCode,
  useMyDevices,
} from '@/components/sections/devices/useDevices'
import { Button } from '@/components/ui/Button'
import { ButtonLink } from '@/components/ui/ButtonLink'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { LoadError } from '@/components/ui/LoadError'
import { Section } from '@/components/ui/Section'
import { redemptionCopy } from '@/data/es-AR/redemption'
import { paths } from '@/data/paths'
import { cn } from '@/lib/cn'
import type { DeviceResponse } from '@/services/api-types'

const copy = redemptionCopy.devices

function DevicesArea() {
  const pairing = useCreatePairingCode()
  const devices = useMyDevices(pairing.data)
  const [revoking, setRevoking] = useState<DeviceResponse>()
  const [done, setDone] = useState('')

  return (
    <div className="flex flex-col gap-6">
      {/* Stays mounted (as sr-only while empty) so each message is announced. */}
      <output className={cn('block text-primary', !done && 'sr-only')}>{done}</output>
      <div className="flex flex-col items-start gap-3">
        <Button disabled={pairing.isPending} onClick={() => pairing.mutate()}>
          <Smartphone aria-hidden="true" className="size-5" />
          {pairing.isPending ? copy.pairing : pairing.data ? copy.newCode : copy.pair}
        </Button>
        {pairing.isError && (
          <p role="alert" className="text-error">
            {deviceErrorMessage(pairing.error)}
          </p>
        )}
      </div>
      {pairing.data && <PairingCodePanel key={pairing.data.code} code={pairing.data} />}
      <DeviceList
        devices={devices.data}
        failed={devices.isError}
        onRetry={() => void devices.refetch()}
        onRevoke={(device) => {
          setDone('')
          setRevoking(device)
        }}
      />
      {revoking && (
        <RevokeDeviceDialog
          key={revoking.id}
          device={revoking}
          onClose={() => setRevoking(undefined)}
          onRevoked={setDone}
        />
      )}
    </div>
  )
}

function DevicesContent() {
  const business = useMyBusiness()
  if (business.isPending) return <PageLoading label={copy.loading} />
  if (business.isError) {
    return (
      <LoadError
        message={copy.loadError}
        retryLabel={copy.retry}
        onRetry={() => void business.refetch()}
      />
    )
  }
  if (!business.data) {
    return (
      <Card className="flex flex-col items-start gap-4">
        <p className="text-ink">{copy.noBusiness}</p>
        <ButtonLink to={paths.businessRegister}>{copy.register}</ButtonLink>
      </Card>
    )
  }
  if (business.data.status === 'SUSPENDED') {
    return <p className="text-ink-muted">{copy.errors.business_suspended}</p>
  }
  return <DevicesArea />
}

// /comercio/dispositivos (spec 18): the owner pairs the shop's phones with a one-time code and
// unpairs them.
export default function BusinessDevicesPage() {
  return (
    <>
      <title>{copy.documentTitle}</title>
      <Section>
        <div className="flex max-w-3xl flex-col gap-6">
          <div className="flex flex-col items-start gap-3">
            <Heading level={2} as="h1">
              {copy.title}
            </Heading>
            <ButtonLink to={paths.business} variant="ghost" className="-ml-6">
              {copy.back}
            </ButtonLink>
          </div>
          <p className="text-lead text-ink-muted">{copy.lead}</p>
          <DevicesContent />
        </div>
      </Section>
    </>
  )
}
