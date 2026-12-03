import { paths } from '@/data/paths'
import { sameOriginPath } from '@/lib/sameOrigin'

// Only same-origin paths are accepted as a return address (no open redirects).
export function safeReturnTo(value: unknown): string {
  return sameOriginPath(value, window.location.origin) ?? paths.home
}

export function currentPath(): string {
  return safeReturnTo(`${window.location.pathname}${window.location.search}`)
}
