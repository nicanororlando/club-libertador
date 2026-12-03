import { ChevronDown } from 'lucide-react'
import { useRef } from 'react'
import { NavLink } from 'react-router'

import { adminCopy } from '@/data/es-AR/admin'
import { adminNavigation } from '@/data/es-AR/navigation'

const linkClasses =
  'flex min-h-11 items-center rounded-control px-4 text-ink-muted hover:bg-surface-muted hover:text-ink aria-[current=page]:bg-primary-soft aria-[current=page]:font-medium aria-[current=page]:text-primary'

function AdminLinks({ onNavigate }: { onNavigate?: () => void }) {
  return (
    <ul className="flex flex-col gap-1">
      {adminNavigation.map((item) => (
        <li key={item.id}>
          <NavLink to={item.to} end onClick={onNavigate} className={linkClasses}>
            {item.label}
          </NavLink>
        </li>
      ))}
    </ul>
  )
}

// The admin sections: a side navigation on wide screens, a collapsible menu on phones.
export function AdminNav() {
  const menuRef = useRef<HTMLDetailsElement>(null)
  const closeMenu = () => {
    if (menuRef.current) menuRef.current.open = false
  }
  return (
    <>
      <nav aria-label={adminCopy.navigation.label} className="hidden w-56 shrink-0 md:block">
        <p className="mb-3 px-4 font-mono text-eyebrow text-primary uppercase">
          {adminCopy.areaTitle}
        </p>
        <AdminLinks />
      </nav>
      <details
        ref={menuRef}
        className="group mb-6 rounded-card border border-border bg-surface md:hidden"
      >
        <summary className="flex min-h-13 cursor-pointer list-none items-center justify-between gap-2 px-4 font-medium text-ink [&::-webkit-details-marker]:hidden">
          {adminCopy.navigation.menu}
          <ChevronDown
            aria-hidden="true"
            className="size-5 text-ink-subtle transition-transform group-open:rotate-180"
          />
        </summary>
        <nav aria-label={adminCopy.navigation.menu} className="px-2 pb-2">
          <AdminLinks onNavigate={closeMenu} />
        </nav>
      </details>
    </>
  )
}
