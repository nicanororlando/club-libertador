import { Smartphone } from 'lucide-react'
import { useId, useRef } from 'react'

import { Button } from '@/components/ui/Button'
import { Card } from '@/components/ui/Card'
import { ConfirmDialog } from '@/components/ui/ConfirmDialog'
import { Heading } from '@/components/ui/Heading'
import { LoadError } from '@/components/ui/LoadError'
import { redemptionCopy } from '@/data/es-AR/redemption'
import { useOpenOnMount } from '@/hooks/useOpenOnMount'
import { formatDate, formatDateTime } from '@/lib/format'
import type { DeviceResponse } from '@/services/api-types'

import { deviceErrorMessage, useRevokeDevice } from './useDevices'

const copy = redemptionCopy.devices

interface RevokeDialogProps {
  device: DeviceResponse
  onClose: () => void
  onRevoked: (message: string) => void
}

// Confirms unpairing a phone: its cookie stops working at once.
export function RevokeDeviceDialog({ device, onClose, onRevoked }: RevokeDialogProps) {
  const dialogRef = useRef<HTMLDialogElement>(null)
  const revoke = useRevokeDevice()
  useOpenOnMount(dialogRef)
  return (
    <ConfirmDialog
      dialogRef={dialogRef}
      title={copy.revokeDialog.title(device.name)}
      description={copy.revokeDialog.description}
      confirmLabel={copy.revokeDialog.confirm}
      pendingLabel={copy.revokeDialog.pending}
      cancelLabel={copy.revokeDialog.cancel}
      pending={revoke.isPending}
      error={revoke.isError ? deviceErrorMessage(revoke.error) : undefined}
      onClose={onClose}
      onConfirm={() =>
        revoke.mutate(device.id, {
          onSuccess: () => {
            dialogRef.current?.close()
            onRevoked(copy.revoked(device.name))
          },
        })
      }
    />
  )
}

function DeviceItem({
  device,
  onRevoke,
}: {
  device: DeviceResponse
  onRevoke: (device: DeviceResponse) => void
}) {
  return (
    <li className="flex flex-wrap items-center justify-between gap-4 py-4">
      <div className="flex min-w-0 items-start gap-3">
        <Smartphone aria-hidden="true" className="size-6 shrink-0 text-primary" />
        <div className="flex min-w-0 flex-col gap-1">
          <p className="font-medium break-words text-ink">{device.name}</p>
          <p className="text-ink-muted">{copy.pairedAt(formatDate(device.pairedAt))}</p>
          <p className="text-ink-subtle">{copy.lastSeenAt(formatDateTime(device.lastSeenAt))}</p>
        </div>
      </div>
      <Button
        variant="outline"
        aria-label={copy.revokeLabel(device.name)}
        onClick={() => onRevoke(device)}
      >
        {copy.revoke}
      </Button>
    </li>
  )
}

interface DeviceListProps {
  // The list's heading, which names it.
  headingId: string
  devices: DeviceResponse[] | undefined
  failed: boolean
  onRetry: () => void
  onRevoke: (device: DeviceResponse) => void
}

function DeviceListBody({ headingId, devices, failed, onRetry, onRevoke }: DeviceListProps) {
  if (failed)
    return <LoadError message={copy.loadError} retryLabel={copy.retry} onRetry={onRetry} />
  if (!devices) return <output className="text-ink-subtle">{copy.loading}</output>
  if (devices.length === 0) return <p className="text-ink-muted">{copy.empty}</p>
  return (
    <ul aria-labelledby={headingId} className="divide-y divide-border">
      {devices.map((device) => (
        <DeviceItem key={device.id} device={device} onRevoke={onRevoke} />
      ))}
    </ul>
  )
}
// The business's paired phones, each with "Desvincular".
export function DeviceList(props: Omit<DeviceListProps, 'headingId'>) {
  const headingId = useId()
  return (
    <Card as="article" className="flex flex-col gap-2">
      <Heading level={4} as="h2" id={headingId}>
        {copy.listTitle}
      </Heading>
      <DeviceListBody headingId={headingId} {...props} />
    </Card>
  )
}
