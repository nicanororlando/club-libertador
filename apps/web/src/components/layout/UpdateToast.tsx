import { useRegisterSW } from 'virtual:pwa-register/react'

import { Button } from '@/components/ui/Button'
import { uiLabels } from '@/data/es-AR/uiLabels'
import { reportError } from '@/services/telemetry'

function handleRegisterError(error: unknown) {
  reportError(error, { source: 'service-worker' })
}

// Offers the new version when the service worker finds one (registerType: 'prompt').
export function UpdateToast() {
  const {
    needRefresh: [needRefresh, setNeedRefresh],
    updateServiceWorker,
  } = useRegisterSW({ onRegisterError: handleRegisterError })
  const copy = uiLabels.serviceWorkerUpdate

  const update = () => {
    updateServiceWorker(true).catch(handleRegisterError)
  }

  // The <output> live region stays mounted so the prompt is announced when it appears;
  // its content model is phrasing content, hence the spans.
  return (
    <output className="pointer-events-none fixed inset-x-3 bottom-safe-nav z-40 md:inset-x-auto md:right-6 md:bottom-6">
      {needRefresh && (
        <span
          data-theme="light"
          className="pointer-events-auto flex flex-col gap-4 rounded-card bg-deep p-5 text-surface shadow-panel sm:flex-row sm:items-center"
        >
          <span>{copy.message}</span>
          <span className="flex gap-2">
            <Button variant="lime" onClick={update}>
              {copy.update}
            </Button>
            <Button variant="outline" onClick={() => setNeedRefresh(false)}>
              {copy.dismiss}
            </Button>
          </span>
        </span>
      )}
    </output>
  )
}
