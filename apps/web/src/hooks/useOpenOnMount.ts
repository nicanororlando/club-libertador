import { useEffect, type RefObject } from 'react'

import { openDialog } from '@/lib/dialog'

// Opens a modal <dialog> as soon as it mounts (for dialogs rendered only while open).
export function useOpenOnMount(dialogRef: RefObject<HTMLDialogElement | null>): void {
  useEffect(() => {
    if (dialogRef.current && !dialogRef.current.open) openDialog(dialogRef.current)
  }, [dialogRef])
}
