// Browsers read the object URL after click() returns (Safari and Firefox asynchronously), so it is
// revoked only once the download has had time to start.
const revokeDelayMs = 30_000

// Saves a downloaded Blob as a file through a temporary object URL.
export function saveFile(blob: Blob, filename: string): void {
  const url = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = url
  link.download = filename
  link.hidden = true
  document.body.append(link)
  link.click()
  link.remove()
  setTimeout(() => URL.revokeObjectURL(url), revokeDelayMs)
}
