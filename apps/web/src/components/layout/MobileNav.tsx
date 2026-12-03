import { NavLink } from 'react-router'

import { uiLabels } from '@/data/es-AR/uiLabels'
import { useNavigation } from '@/features/session/navigation'

import { navIcons } from './navIcons'

export function MobileNav() {
  const navigation = useNavigation()
  return (
    <nav
      aria-label={uiLabels.mobileNavigation}
      className="fixed inset-x-0 bottom-0 z-30 border-t border-border bg-surface pb-safe-area md:hidden"
    >
      <ul className="flex h-mobile-nav items-stretch">
        {navigation.map((item) => {
          const Icon = navIcons[item.icon]
          return (
            <li key={item.id} className="flex-1">
              <NavLink
                to={item.to}
                end
                className="group flex h-full flex-col items-center justify-center gap-1 text-badge text-ink-subtle aria-[current=page]:text-primary"
              >
                <span
                  aria-hidden="true"
                  className="h-1 w-6 rounded-chip bg-transparent group-aria-[current=page]:bg-primary"
                />
                <Icon aria-hidden="true" className="size-5" />
                <span>{item.label}</span>
              </NavLink>
            </li>
          )
        })}
      </ul>
    </nav>
  )
}
