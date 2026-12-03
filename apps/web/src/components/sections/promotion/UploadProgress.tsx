import { useId } from 'react'

import { promotionCopy } from '@/data/es-AR/promotion'

// Upload progress as a native <progress> (announced as a progress bar), with the percentage.
export function UploadProgress({ fraction }: { fraction: number }) {
  const id = useId()
  const percent = Math.round(Math.min(1, Math.max(0, fraction)) * 100)
  return (
    <div className="flex flex-col gap-2">
      <div className="flex justify-between gap-4">
        <label htmlFor={id} className="font-medium text-ink">
          {promotionCopy.upload.progress}
        </label>
        <span aria-hidden="true" className="text-ink-muted">
          {promotionCopy.upload.percent(percent)}
        </span>
      </div>
      <progress id={id} max={100} value={percent} className="w-full accent-primary" />
    </div>
  )
}
