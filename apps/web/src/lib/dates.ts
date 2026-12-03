import { TIME_ZONE } from './format'

// Calendar dates (YYYY-MM-DD, as <input type="date"> uses them) in the club's time zone.
const dateInputFormat = new Intl.DateTimeFormat('en-CA', {
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
  timeZone: TIME_ZONE,
})

// Argentina keeps UTC-3 all year (no daylight saving time).
const CLUB_UTC_OFFSET = '-03:00'

// The club's calendar date at the instant `iso` or `ms` (ISO 8601 strings are UTC).
export function dateInputValue(instant: string | number): string {
  return dateInputFormat.format(new Date(instant))
}

// The calendar date `years` later and `days` later (negative to go back).
export function shiftDate(date: string, { years = 0, days = 0 }): string {
  const [year = 0, month = 1, day = 1] = date.split('-').map(Number)
  const shifted = new Date(Date.UTC(year + years, month - 1, day + days))
  return shifted.toISOString().slice(0, 10)
}

// The last second of that day in the club's time zone, as an ISO 8601 UTC string.
export function endOfDayIso(date: string): string {
  return new Date(`${date}T23:59:59${CLUB_UTC_OFFSET}`).toISOString()
}
