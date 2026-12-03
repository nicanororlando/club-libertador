import { businessDays } from '@/data/es-AR/business'
import { BUSINESS_DAYS } from '@/services/api-types'

interface HoursListProps {
  // Opening hours by day (BUSINESS_DAYS keys); a missing day is closed.
  hours: Partial<Record<string, string>>
  closedLabel: string
}

// A business's opening hours, Monday first.
export function HoursList({ hours, closedLabel }: HoursListProps) {
  return (
    <dl className="flex flex-col gap-2">
      {BUSINESS_DAYS.map((day) => (
        <div key={day} className="flex flex-wrap gap-x-4">
          <dt className="w-28 text-ink-subtle">{businessDays[day]}</dt>
          <dd className="text-ink">{hours[day] ?? closedLabel}</dd>
        </div>
      ))}
    </dl>
  )
}
