import { ChevronDown, CircleUser } from 'lucide-react'
import { useEffect, useId, useRef, useState } from 'react'
import { Link } from 'react-router'

import { profileNavigation } from '@/data/es-AR/navigation'
import { sessionCopy } from '@/data/es-AR/session'
import { paths } from '@/data/paths'

import { useSession } from './sessionContext'

const itemClasses =
  'flex w-full rounded-control px-4 py-3 text-left text-ink hover:bg-surface-muted focus-visible:bg-surface-muted'

// The profile button opens a popover (light dismiss, Esc, focus return come from the browser)
// with a short list of account links and "Salir".
export function ProfileMenu({ name }: { name: string }) {
  const { signOut } = useSession()
  const popoverId = `${useId()}-perfil`
  const popoverRef = useRef<HTMLDivElement>(null)
  const [open, setOpen] = useState(false)

  useEffect(() => {
    const popover = popoverRef.current
    if (!popover) return
    const syncOpen = (event: Event) => setOpen((event as ToggleEvent).newState === 'open')
    popover.addEventListener('toggle', syncOpen)
    return () => popover.removeEventListener('toggle', syncOpen)
  }, [])

  const close = () => popoverRef.current?.hidePopover?.()

  return (
    <>
      <button
        type="button"
        popoverTarget={popoverId}
        aria-expanded={open}
        className="flex min-h-11 items-center gap-2 rounded-control px-3 text-ink hover:bg-surface-muted aria-expanded:bg-surface-muted"
      >
        <CircleUser aria-hidden="true" className="size-6 text-primary" />
        <span className="sr-only">{sessionCopy.profileMenu}, </span>
        <span className="max-w-40 truncate max-sm:sr-only">{name}</span>
        <ChevronDown aria-hidden="true" className="size-4 text-ink-subtle" />
      </button>
      <div
        id={popoverId}
        ref={popoverRef}
        popover="auto"
        className="popover-below-end min-w-56 rounded-card border border-border bg-surface p-2 text-ink shadow-card-hover"
      >
        <ul className="flex flex-col">
          {profileNavigation.map((item) => (
            <li key={item.id}>
              <Link to={item.to} onClick={close} className={itemClasses}>
                {item.label}
              </Link>
            </li>
          ))}
          <li>
            <button
              type="button"
              className={itemClasses}
              onClick={() => {
                close()
                void signOut(paths.home)
              }}
            >
              {sessionCopy.signOut}
            </button>
          </li>
        </ul>
      </div>
    </>
  )
}
