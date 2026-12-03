// Crops an image in the browser and re-encodes it, so the upload is small and already 16:9.

export interface PixelArea {
  x: number
  y: number
  width: number
  height: number
}

export interface Size {
  width: number
  height: number
}

// Promotion images: at least 800 px wide (club-api ImageRules), at most 1600 px (the detail
// image is shown up to 1200 px wide), always exactly 16:9.
const OUTPUT_MIN_WIDTH = 800
const OUTPUT_MAX_WIDTH = 1600
const ENCODING = { type: 'image/jpeg', quality: 0.85 } as const

// A multiple of 16 keeps both sides whole numbers at exactly 16:9.
export function cropOutputSize(area: Pick<PixelArea, 'width'>): Size {
  const width = Math.min(OUTPUT_MAX_WIDTH, Math.max(OUTPUT_MIN_WIDTH, area.width))
  const units = Math.round(width / 16)
  return { width: units * 16, height: units * 9 }
}

async function loadImage(src: string): Promise<HTMLImageElement> {
  const image = new Image()
  image.src = src
  await image.decode()
  return image
}

function canvasToBlob(canvas: HTMLCanvasElement): Promise<Blob> {
  return new Promise((resolve, reject) => {
    canvas.toBlob(
      (blob) => (blob ? resolve(blob) : reject(new Error('The image could not be encoded'))),
      ENCODING.type,
      ENCODING.quality,
    )
  })
}

// The `area` of the image at `src` (in the image's own pixels), as a 16:9 JPEG.
export async function cropToBlob(src: string, area: PixelArea): Promise<Blob> {
  const image = await loadImage(src)
  const size = cropOutputSize(area)
  const canvas = document.createElement('canvas')
  canvas.width = size.width
  canvas.height = size.height
  const context = canvas.getContext('2d')
  if (!context) throw new Error('Canvas 2D is not available')
  context.imageSmoothingQuality = 'high'
  context.drawImage(image, area.x, area.y, area.width, area.height, 0, 0, size.width, size.height)
  return canvasToBlob(canvas)
}

// The image's natural size, read before cropping (to reject images that are too small).
export async function imageSize(src: string): Promise<Size> {
  const image = await loadImage(src)
  return { width: image.naturalWidth, height: image.naturalHeight }
}
