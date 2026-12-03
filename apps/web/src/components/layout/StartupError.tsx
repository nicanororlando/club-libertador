import { Button } from '@/components/ui/Button'
import { Heading } from '@/components/ui/Heading'
import { Section } from '@/components/ui/Section'
import { uiLabels } from '@/data/es-AR/uiLabels'

function reloadPage() {
  window.location.reload()
}

// Shown when the runtime settings (/config.json) or the session provider's chunk can't be loaded,
// before the router exists.
export function StartupError() {
  const copy = uiLabels.startupError
  return (
    <main>
      <Section>
        <div className="flex flex-col items-start gap-6">
          <Heading level={2} as="h1">
            {copy.title}
          </Heading>
          <p className="text-lead text-ink-muted">{copy.description}</p>
          <Button onClick={reloadPage}>{copy.retry}</Button>
        </div>
      </Section>
    </main>
  )
}
