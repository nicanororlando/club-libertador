// Push notifications (spec 20). The API sends the title, body and link of each notification; this
// is only what the service worker shows when a message arrives without them.
export const pushCopy = {
  fallbackTitle: 'Club Libertador',
  fallbackBody: 'Hay promociones nuevas en el club.',
} as const
