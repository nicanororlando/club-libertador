import { useRef } from 'react'

import { Button } from '@/components/ui/Button'
import { Card } from '@/components/ui/Card'
import { Heading } from '@/components/ui/Heading'
import { accountCopy } from '@/data/es-AR/account'
import { openDialog } from '@/lib/dialog'

import { DeleteAccountDialog } from './DeleteAccountDialog'

const copy = accountCopy.delete

export function DeleteAccountCard() {
  const dialogRef = useRef<HTMLDialogElement>(null)
  return (
    <Card className="flex flex-col items-start gap-4">
      <Heading level={4} as="h2">
        {copy.title}
      </Heading>
      <p className="text-ink-muted">{copy.description}</p>
      <Button variant="outline" onClick={() => openDialog(dialogRef.current)}>
        {copy.action}
      </Button>
      <DeleteAccountDialog dialogRef={dialogRef} />
    </Card>
  )
}
