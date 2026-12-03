import { uiLabels } from '@/data/es-AR/uiLabels'
import { sectionIds } from '@/data/sectionIds'

export function SkipLink() {
  return (
    <a
      href={`#${sectionIds.mainContent}`}
      className="sr-only focus:not-sr-only focus:fixed focus:top-3 focus:left-3 focus:z-50 focus:rounded-control focus:bg-primary focus:px-4 focus:py-3 focus:text-surface"
    >
      {uiLabels.skipLink}
    </a>
  )
}
