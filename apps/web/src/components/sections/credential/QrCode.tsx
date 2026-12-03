import { useMemo } from 'react'
import { encode } from 'uqr'

import { cn } from '@/lib/cn'

// The QR spec's quiet zone: four light modules on every side.
const QUIET_ZONE = 4

// One path for every dark module ("M x y h1 v1 h-1 z"), so the SVG stays a single element.
function modulesPath(text: string): { path: string; size: number } {
  const { data, size } = encode(text, { ecc: 'M', border: QUIET_ZONE })
  let path = ''
  data.forEach((row, y) =>
    row.forEach((dark, x) => {
      if (dark) path += `M${x} ${y}h1v1h-1z`
    }),
  )
  return { path, size }
}

interface QrCodeProps {
  value: string
  label: string
  className?: string
}

// A QR code drawn locally as SVG (error correction M, with its quiet zone): the value never
// leaves the device. Always dark modules on a light background (data-theme="light"): scanners
// can't read an inverted code.
export function QrCode({ value, label, className }: QrCodeProps) {
  const { path, size } = useMemo(() => modulesPath(value), [value])
  return (
    <svg
      role="img"
      aria-label={label}
      viewBox={`0 0 ${size} ${size}`}
      shapeRendering="crispEdges"
      data-theme="light"
      className={cn('block bg-surface', className)}
    >
      <path d={path} className="fill-ink" />
    </svg>
  )
}
