import { formatDay } from '@/lib/format'
import type { DailyCount } from '@/services/api-types'

// Each day is a 10-unit slot of the 100-unit-tall drawing; a non-zero day is at least 2 tall.
const SLOT = 10
const HEIGHT = 100

function barHeight(count: number, max: number): number {
  if (count === 0 || max === 0) return 0
  return Math.max(2, (count / max) * HEIGHT)
}

// A bar per day drawn as SVG (attributes, not inline styles, so it works under the CSP); the
// accessible data is the table next to it.
export function DailyBars({ daily, label }: { daily: readonly DailyCount[]; label: string }) {
  const max = Math.max(0, ...daily.map((day) => day.count))
  return (
    <svg
      role="img"
      aria-label={label}
      viewBox={`0 0 ${daily.length * SLOT} ${HEIGHT}`}
      preserveAspectRatio="none"
      className="h-40 w-full"
    >
      <rect
        x={0}
        y={HEIGHT - 0.5}
        width={daily.length * SLOT}
        height={0.5}
        className="fill-border"
      />
      {daily.map((day, index) => {
        const height = barHeight(day.count, max)
        return (
          <rect
            key={day.date}
            x={index * SLOT + 1.5}
            y={HEIGHT - height}
            width={SLOT - 3}
            height={height}
            rx={1}
            className="fill-primary"
          />
        )
      })}
    </svg>
  )
}

export function DailyTable({
  daily,
  caption,
  dayLabel,
  countLabel,
}: {
  daily: readonly DailyCount[]
  caption: string
  dayLabel: string
  countLabel: string
}) {
  return (
    <table className="w-full border-collapse text-left">
      <caption className="sr-only">{caption}</caption>
      <thead className="text-ink-muted">
        <tr>
          <th scope="col" className="py-2 font-medium">
            {dayLabel}
          </th>
          <th scope="col" className="py-2 text-right font-medium">
            {countLabel}
          </th>
        </tr>
      </thead>
      <tbody className="divide-y divide-border">
        {daily.map((day) => (
          <tr key={day.date}>
            <th scope="row" className="py-2 font-normal text-ink">
              {formatDay(day.date)}
            </th>
            <td className="py-2 text-right text-ink tabular-nums">{day.count}</td>
          </tr>
        ))}
      </tbody>
    </table>
  )
}
