import { useId, type KeyboardEvent, type ReactNode } from 'react'

import { cn } from '@/lib/cn'

export interface TabItem<Id extends string> {
  id: Id
  label: string
}

interface TabsProps<Id extends string> {
  label: string
  tabs: readonly TabItem<Id>[]
  selected: Id
  onSelect: (id: Id) => void
  // The selected tab's panel.
  children: ReactNode
  className?: string
}

const keySteps: Record<string, (index: number, count: number) => number> = {
  ArrowRight: (index, count) => (index + 1) % count,
  ArrowLeft: (index, count) => (index - 1 + count) % count,
  Home: () => 0,
  End: (_index, count) => count - 1,
}

// ARIA tabs with automatic activation: arrow keys, Home and End move between tabs; only the
// selected tab is in the Tab order.
export function Tabs<Id extends string>({
  label,
  tabs,
  selected,
  onSelect,
  children,
  className,
}: TabsProps<Id>) {
  const baseId = useId()
  const panelId = `${baseId}-panel`
  const tabId = (id: Id) => `${baseId}-${id}`

  const handleKeyDown = (event: KeyboardEvent<HTMLButtonElement>) => {
    const step = keySteps[event.key]
    if (!step) return
    event.preventDefault()
    const current = tabs.findIndex((tab) => tab.id === selected)
    const next = tabs[step(current, tabs.length)]
    if (!next) return
    onSelect(next.id)
    document.getElementById(tabId(next.id))?.focus()
  }

  return (
    <div className={cn('flex flex-col gap-6', className)}>
      <div
        role="tablist"
        aria-label={label}
        className="grid auto-cols-fr grid-flow-col gap-1 rounded-control bg-surface-muted p-1"
      >
        {tabs.map((tab) => {
          const isSelected = tab.id === selected
          return (
            <button
              key={tab.id}
              id={tabId(tab.id)}
              type="button"
              role="tab"
              aria-selected={isSelected}
              aria-controls={panelId}
              tabIndex={isSelected ? 0 : -1}
              onClick={() => onSelect(tab.id)}
              onKeyDown={handleKeyDown}
              className="min-h-11 rounded-control px-4 font-medium text-ink-muted aria-selected:bg-surface aria-selected:text-ink aria-selected:shadow-card"
            >
              {tab.label}
            </button>
          )
        })}
      </div>
      <div role="tabpanel" id={panelId} aria-labelledby={tabId(selected)}>
        {children}
      </div>
    </div>
  )
}
