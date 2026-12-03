import { NavLink } from 'react-router'

import { Container } from '@/components/ui/Container'
import { uiLabels } from '@/data/es-AR/uiLabels'
import { ThemeToggle } from '@/features/preferences/ThemeToggle'
import { useNavigation } from '@/features/session/navigation'
import { SessionControl } from '@/features/session/SessionControl'

import { Logo } from './Logo'

export function Header() {
  const navigation = useNavigation()
  return (
    <header className="scroll-state-header sticky top-0 z-30">
      <div className="site-header-bar border-b border-transparent bg-surface transition-[border-color] duration-(--duration-fast) ease-soft">
        <Container size="wide" className="flex h-header items-center justify-between gap-6">
          <Logo />
          <div className="flex items-center gap-4">
            <nav aria-label={uiLabels.primaryNavigation} className="hidden md:block">
              <ul className="flex items-center gap-1">
                {navigation.map((item) => (
                  <li key={item.id}>
                    <NavLink
                      to={item.to}
                      end
                      className="rounded-control px-4 py-2 text-ink-muted decoration-2 underline-offset-8 hover:text-ink aria-[current=page]:text-primary aria-[current=page]:underline"
                    >
                      {item.label}
                    </NavLink>
                  </li>
                ))}
              </ul>
            </nav>
            <div className="flex items-center gap-2">
              <ThemeToggle />
              <SessionControl />
            </div>
          </div>
        </Container>
      </div>
    </header>
  )
}
