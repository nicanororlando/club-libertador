import { uiLabels } from '@/data/es-AR/uiLabels'

export function PageLoading({ label = uiLabels.loading }: { label?: string }) {
  return (
    <output className="flex justify-center py-22">
      <span className="text-ink-subtle">{label}</span>
    </output>
  )
}
