// Navigations the service worker answers with the precached app shell, except the API and the
// credential QR's link (/r/{token}), which always reach the network.
export const NAVIGATE_FALLBACK = '/index.html'

export const navigateFallbackDenylist: readonly RegExp[] = [/^\/api\//, /^\/r\//]

export function usesAppShell(pathname: string): boolean {
  return !navigateFallbackDenylist.some((pattern) => pattern.test(pathname))
}
