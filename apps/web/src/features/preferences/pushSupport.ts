import type { PushSubscriptionRequest } from '@/services/api-types'

// Whether this browser can receive web push: Android and desktop browsers can; iPhone and iPad
// only from the installed app (iOS 16.4+), so Safari outside it gets the install hint.
export type PushSupport = 'supported' | 'install-required' | 'unsupported'

function isIos(): boolean {
  const { userAgent, maxTouchPoints } = navigator
  // iPadOS reports itself as a Mac with a touch screen.
  return /iPad|iPhone|iPod/.test(userAgent) || (/Macintosh/.test(userAgent) && maxTouchPoints > 1)
}

function isInstalledApp(): boolean {
  const standalone = (navigator as Navigator & { standalone?: boolean }).standalone === true
  return standalone || window.matchMedia?.('(display-mode: standalone)').matches === true
}

export function detectPushSupport(): PushSupport {
  const capable =
    'serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window
  if (capable) return 'supported'
  return isIos() && !isInstalledApp() ? 'install-required' : 'unsupported'
}

// The VAPID public key (base64url) as the bytes pushManager.subscribe expects.
export function applicationServerKey(base64Url: string): Uint8Array<ArrayBuffer> {
  const base64 = base64Url.replaceAll('-', '+').replaceAll('_', '/')
  const binary = atob(base64.padEnd(Math.ceil(base64.length / 4) * 4, '='))
  return Uint8Array.from(binary, (character) => character.charCodeAt(0))
}

// The body of POST /users/me/push-subscriptions, from the browser's subscription.
export function subscriptionRequest(subscription: PushSubscription): PushSubscriptionRequest {
  const { endpoint = subscription.endpoint, keys = {} } = subscription.toJSON()
  return { endpoint, keys: { p256dh: keys.p256dh ?? '', auth: keys.auth ?? '' } }
}
