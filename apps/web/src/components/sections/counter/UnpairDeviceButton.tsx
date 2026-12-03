import { useRef, useState } from 'react'
import { useNavigate } from 'react-router'

import { Button } from '@/components/ui/Button'
import { ConfirmDialog } from '@/components/ui/ConfirmDialog'
import { redemptionCopy } from '@/data/es-AR/redemption'
import { paths } from '@/data/paths'
import { useOpenOnMount } from '@/hooks/useOpenOnMount'

import { useUnpairDevice } from './useCounterDevice'

const copy = redemptionCopy.counter.unpairDialog

function UnpairDialog({ onClose }: { onClose: () => void }) {
  const dialogRef = useRef<HTMLDialogElement>(null)
  const navigate = useNavigate()
  const unpair = useUnpairDevice()
  useOpenOnMount(dialogRef)
  return (
    <ConfirmDialog
      dialogRef={dialogRef}
      title={copy.title}
      description={copy.description}
      confirmLabel={copy.confirm}
      pendingLabel={copy.pending}
      cancelLabel={copy.cancel}
      pending={unpair.isPending}
      error={unpair.isError ? copy.error : undefined}
      onClose={onClose}
      onConfirm={() =>
        unpair.mutate(undefined, {
          onSuccess: () => {
            dialogRef.current?.close()
            void navigate(paths.counterPairing, { replace: true })
          },
        })
      }
    />
  )
}

// "Desvincular este celular": asks first, then clears the device cookie and goes to pairing.
export function UnpairDeviceButton() {
  const [open, setOpen] = useState(false)
  return (
    <>
      <Button variant="ghost" onClick={() => setOpen(true)}>
        {redemptionCopy.counter.unpair}
      </Button>
      {open && <UnpairDialog onClose={() => setOpen(false)} />}
    </>
  )
}
