import { ChevronDown } from 'lucide-react'

export interface FaqItem {
  id: string
  question: string
  answer: string
}

// Short answers, closed by default: native disclosure widgets, several can stay open. The marker
// sits right before the question and turns when it opens; the answer slides where supported
// (details-slide).
export function FaqList({ items }: { items: readonly FaqItem[] }) {
  return (
    <div className="flex flex-col divide-y divide-border rounded-card border border-border bg-surface">
      {items.map((item) => (
        <details key={item.id} className="group details-slide px-5">
          <summary className="flex min-h-13 cursor-pointer list-none items-center gap-3 py-2 font-medium text-ink [&::-webkit-details-marker]:hidden">
            <ChevronDown
              aria-hidden="true"
              className="size-5 shrink-0 -rotate-90 text-primary group-open:rotate-0 motion-safe:transition-transform"
            />
            {item.question}
          </summary>
          <p className="pb-4 pl-8 text-ink-muted">{item.answer}</p>
        </details>
      ))}
    </div>
  )
}
