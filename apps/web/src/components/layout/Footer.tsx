import { Link } from 'react-router'

import { Container } from '@/components/ui/Container'
import { footer } from '@/data/es-AR/footer'

const currentYear = new Date().getFullYear()

export function Footer() {
  return (
    <footer className="border-t border-border bg-surface-subtle">
      <Container className="flex flex-col gap-4 py-10 text-ink-subtle md:flex-row md:items-center md:justify-between">
        <p>{footer.tagline}</p>
        <nav aria-label={footer.legalNavigation}>
          <ul className="flex flex-wrap gap-x-6 gap-y-2">
            {footer.links.map((link) => (
              <li key={link.id}>
                <Link to={link.to} className="text-ink-muted underline-offset-4 hover:underline">
                  {link.label}
                </Link>
              </li>
            ))}
          </ul>
        </nav>
        <p>{footer.copyright(currentYear)}</p>
      </Container>
    </footer>
  )
}
