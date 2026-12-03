import { useEffect, useRef } from 'react'

// Stands in for `react-easy-crop` in unit tests: jsdom can't lay out or load images, so the stub
// reports a 16:9 crop of a 1600 × 1200 photo as soon as it mounts, and shows the aspect it got.
const stubCropArea = { x: 0, y: 150, width: 1600, height: 900 }

interface CropperStubProps {
  aspect: number
  onCropComplete: (area: object, pixels: typeof stubCropArea) => void
}

export default function CropperStub({ aspect, onCropComplete }: CropperStubProps) {
  const report = useRef(onCropComplete)
  useEffect(() => {
    report.current({}, stubCropArea)
  }, [])
  return <div data-testid="cropper" data-aspect={aspect} />
}
