// Origin checks by parsing, never by string prefix: the URL parser drops tabs and newlines and reads
// "\" as "/", so "/\t/evil.example" and "/\\evil.example" look like paths and leave the site.
// Framework-agnostic and without imports, so the service worker can use it too.

function tupleOrigin(url: string, base?: string): string | undefined {
  try {
    const { origin } = new URL(url, base)
    // Opaque origins (data:, javascript:, sandboxed pages) all serialize to "null" and match nothing.
    return origin === 'null' ? undefined : origin
  } catch {
    return undefined
  }
}

// True when `candidate` (absolute, or relative to `trusted`) resolves to the origin of `trusted`.
export function isSameOrigin(candidate: string, trusted: string): boolean {
  const origin = tupleOrigin(candidate, trusted)
  return origin !== undefined && origin === tupleOrigin(trusted)
}

// The path, query and hash `candidate` resolves to when it stays on the origin of `trusted`.
export function sameOriginPath(candidate: unknown, trusted: string): string | undefined {
  if (typeof candidate !== 'string' || !isSameOrigin(candidate, trusted)) return undefined
  const { pathname, search, hash } = new URL(candidate, trusted)
  return `${pathname}${search}${hash}`
}
