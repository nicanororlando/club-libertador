import { X } from 'lucide-react'
import { useId, type ReactNode, type RefObject } from 'react'

import { Heading } from './Heading'

interface DrawerProps {
  dialogRef: RefObject<HTMLDialogElement | null>
  title: string
  closeLabel: string
  onClose: () => void
  children: ReactNode
}

// A side panel over the page: a native modal <dialog> (open it with openDialog) docked to the
// inline end, full width on phones. Esc, the close button and focus return come from the browser.
export function Drawer({ dialogRef, title, closeLabel, onClose, children }: DrawerProps) {
  const titleId = useId()
  return (
    <dialog
      ref={dialogRef}
      aria-labelledby={titleId}
      // React propagates `close` from the dialogs nested inside (confirmations); only the drawer's own counts.
      onClose={(event) => {
        if (event.target === event.currentTarget) onClose()
      }}
      className="m-0 ml-auto h-dvh max-h-none w-full max-w-lg modal-dialog bg-surface text-ink shadow-panel"
    >
      <div className="flex h-full flex-col">
        <div className="flex items-center justify-between gap-4 border-b border-border px-6 py-4">
          <Heading level={3} as="h1" id={titleId} className="min-w-0 break-words">
            {title}
          </Heading>
          <button
            type="button"
            aria-label={closeLabel}
            data-autofocus
            onClick={() => dialogRef.current?.close()}
            className="rounded-control p-2 text-ink-muted hover:bg-surface-muted hover:text-ink"
          >
            <X aria-hidden="true" className="size-5" />
          </button>
        </div>
        <div className="flex-1 overflow-y-auto p-6">{children}</div>
      </div>
    </dialog>
  )
}
