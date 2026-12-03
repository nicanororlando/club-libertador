const SIZE = 21
const FINDER = 7

// Within a finder square or its one-module separator, from the start or from the end.
const nearStart = (value: number) => value < FINDER + 1
const nearEnd = (value: number) => value >= SIZE - FINDER - 1

function inFinder(x: number, y: number): boolean {
  return (
    (nearStart(x) && nearStart(y)) || (nearEnd(x) && nearStart(y)) || (nearStart(x) && nearEnd(y))
  )
}

function finderPath(left: number, top: number): string {
  return `M${left} ${top}h7v7h-7zM${left + 1} ${top + 1}v5h5v-5zM${left + 2} ${top + 2}h3v3h-3z`
}

function patternPath(variant: number): string {
  let path = [finderPath(0, 0), finderPath(SIZE - FINDER, 0), finderPath(0, SIZE - FINDER)].join('')
  for (let y = 0; y < SIZE; y += 1) {
    for (let x = 0; x < SIZE; x += 1) {
      if (!inFinder(x, y) && (x * 7 + y * 13 + x * y + variant * 3) % 5 < 2) {
        path += `M${x} ${y}h1v1h-1z`
      }
    }
  }
  return path
}

const patterns = new Map<number, string>()

function patternFor(variant: number): string {
  let path = patterns.get(variant)
  if (!path) {
    path = patternPath(variant)
    patterns.set(variant, path)
  }
  return path
}

interface ExampleQrProps {
  // Another scatter of modules, as when an example credential renews.
  variant?: number
  className?: string
}

// A QR-like drawing (three finder squares and a fixed scatter of modules) that encodes nothing:
// for example credentials only. A real code is drawn by QrCode.
export function ExampleQr({ variant = 0, className }: ExampleQrProps) {
  return (
    <svg
      aria-hidden="true"
      viewBox={`-1 -1 ${SIZE + 2} ${SIZE + 2}`}
      shapeRendering="crispEdges"
      className={className}
    >
      <path d={patternFor(variant)} fillRule="evenodd" className="fill-ink" />
    </svg>
  )
}
