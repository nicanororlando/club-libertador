export const LOCALE = 'es-AR'
export const TIME_ZONE = 'America/Argentina/Buenos_Aires'
export const CURRENCY = 'ARS'

const dateParts = { day: 'numeric', month: 'short', year: 'numeric' } as const
const dateFormat = new Intl.DateTimeFormat(LOCALE, { ...dateParts, timeZone: TIME_ZONE })
const dateTimeFormat = new Intl.DateTimeFormat(LOCALE, {
  ...dateParts,
  hour: '2-digit',
  minute: '2-digit',
  hourCycle: 'h23',
  timeZone: TIME_ZONE,
})
// Calendar dates (YYYY-MM-DD) are already club days: read and shown as UTC so they never shift.
const dayFormat = new Intl.DateTimeFormat(LOCALE, {
  day: 'numeric',
  month: 'short',
  timeZone: 'UTC',
})
const currencyFormat = new Intl.NumberFormat(LOCALE, { style: 'currency', currency: CURRENCY })
const priceFormat = new Intl.NumberFormat(LOCALE, {
  style: 'currency',
  currency: CURRENCY,
  maximumFractionDigits: 0,
})
const numberFormat = new Intl.NumberFormat(LOCALE)

function parseIso(iso: string): Date {
  const date = new Date(iso)
  if (Number.isNaN(date.getTime())) throw new RangeError(`Invalid ISO date: ${iso}`)
  return date
}

// Dates arrive as ISO 8601 strings (UTC) and are shown in Buenos Aires time.
export function formatDate(iso: string): string {
  return dateFormat.format(parseIso(iso))
}

export function formatDateTime(iso: string): string {
  return dateTimeFormat.format(parseIso(iso))
}

// A club day (YYYY-MM-DD, for example a daily count) as "2 dic".
export function formatDay(date: string): string {
  return dayFormat.format(parseIso(`${date}T00:00:00Z`))
}

const timeFormat = new Intl.DateTimeFormat(LOCALE, {
  hour: '2-digit',
  minute: '2-digit',
  second: '2-digit',
  hourCycle: 'h23',
  timeZone: TIME_ZONE,
})

// A live clock's time (HH:mm:ss in Buenos Aires) at the instant `ms`.
export function formatTime(ms: number): string {
  return timeFormat.format(new Date(ms))
}

export function formatCurrency(amount: number): string {
  return currencyFormat.format(amount)
}

// Whole pesos, as plan prices are shown (for example "$ 5.900").
export function formatPrice(amount: number): string {
  return priceFormat.format(amount)
}

// Counts, with es-AR digit grouping (for example "1.234").
export function formatNumber(value: number): string {
  return numberFormat.format(value)
}

const listFormat = new Intl.ListFormat(LOCALE, { style: 'long', type: 'conjunction' })

// A list as a sentence (for example "Salud, Belleza y Servicios").
export function formatList(items: readonly string[]): string {
  return listFormat.format(items)
}
