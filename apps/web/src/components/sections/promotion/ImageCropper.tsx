import 'react-easy-crop/react-easy-crop.css'

import { useId, useState } from 'react'
import Cropper, { type Area, type Point } from 'react-easy-crop'

import { Button } from '@/components/ui/Button'
import { Heading } from '@/components/ui/Heading'
import { promotionCopy } from '@/data/es-AR/promotion'
import { cropToBlob } from '@/lib/cropImage'
import { PROMOTION_IMAGE } from '@/services/api-types'

const copy = promotionCopy.crop
const ZOOM = { min: 1, max: 3, step: 0.05 } as const

interface ImageCropperProps {
  src: string
  onCancel: () => void
  onCropped: (image: Blob) => void
}

// Frames the photo at 16:9 (drag, pinch, wheel, the arrow keys or the zoom slider) and encodes the
// framed part. Its own lazy chunk: it loads only once the owner picks a photo.
export default function ImageCropper({ src, onCancel, onCropped }: ImageCropperProps) {
  const titleId = useId()
  const descriptionId = useId()
  const [crop, setCrop] = useState<Point>({ x: 0, y: 0 })
  const [zoom, setZoom] = useState<number>(ZOOM.min)
  const [area, setArea] = useState<Area | null>(null)
  const [busy, setBusy] = useState(false)
  const [failed, setFailed] = useState(false)

  const confirm = async () => {
    if (!area) return
    setBusy(true)
    setFailed(false)
    try {
      onCropped(await cropToBlob(src, area))
    } catch {
      setFailed(true)
    } finally {
      setBusy(false)
    }
  }

  return (
    <section
      aria-labelledby={titleId}
      className="flex flex-col gap-4 rounded-card border border-border p-4"
    >
      <Heading level={4} as="h3" id={titleId}>
        {copy.title}
      </Heading>
      <p id={descriptionId} className="text-ink-muted">
        {copy.description}
      </p>
      <div className="relative aspect-video w-full overflow-hidden rounded-control bg-deep">
        <Cropper
          image={src}
          crop={crop}
          zoom={zoom}
          minZoom={ZOOM.min}
          maxZoom={ZOOM.max}
          aspect={PROMOTION_IMAGE.aspect}
          onCropChange={setCrop}
          onZoomChange={setZoom}
          onCropComplete={(_, pixels) => setArea(pixels)}
          // The CSP blocks injected <style> tags; the stylesheet is imported above instead.
          disableAutomaticStylesInjection
          cropperProps={{
            role: 'group',
            'aria-label': copy.area,
            'aria-describedby': descriptionId,
          }}
        />
      </div>
      <label className="flex flex-col gap-2 font-medium text-ink">
        {copy.zoom}
        <input
          type="range"
          min={ZOOM.min}
          max={ZOOM.max}
          step={ZOOM.step}
          value={zoom}
          onChange={(event) => setZoom(Number(event.target.value))}
          className="w-full accent-primary"
        />
      </label>
      {failed && (
        <p role="alert" className="text-error">
          {copy.failed}
        </p>
      )}
      <div className="flex flex-wrap gap-3">
        <Button onClick={() => void confirm()} disabled={!area || busy}>
          {busy ? copy.cropping : copy.confirm}
        </Button>
        <Button variant="outline" onClick={onCancel}>
          {copy.cancel}
        </Button>
      </div>
    </section>
  )
}
