import { Button } from '@/components/ui/Button'
import { ButtonLink } from '@/components/ui/ButtonLink'
import { Heading } from '@/components/ui/Heading'
import { Section } from '@/components/ui/Section'
import { uiLabels } from '@/data/es-AR/uiLabels'

function reloadPage() {
  window.location.reload()
}

// Shown in place of a page that failed to load or render. Reloading also fetches
// the chunks of a newer deployment.
export function PageError() {
  const copy = uiLabels.routeError
  return (
    <Section>
      <div className="flex flex-col items-start gap-6">
        <Heading level={2} as="h1">
          {copy.title}
        </Heading>
        <p className="text-lead text-ink-muted">{copy.description}</p>
        <div className="flex flex-wrap gap-3">
          <Button onClick={reloadPage}>{copy.retry}</Button>
          <ButtonLink to="/" variant="outline">
            {copy.home}
          </ButtonLink>
        </div>
      </div>
    </Section>
  )
}
