import { useCallback, useEffect, useRef, useState } from 'react'

// A temporary URL for a local file or blob (for example a photo before uploading it). Setting
// another blob, or none, revokes the previous URL; unmounting revokes the last one.
export function useObjectUrl(): [string | null, (blob: Blob | null) => void] {
  const [url, setUrl] = useState<string | null>(null)
  const current = useRef<string | null>(null)

  useEffect(
    () => () => {
      if (current.current) URL.revokeObjectURL(current.current)
      current.current = null
    },
    [],
  )

  const setBlob = useCallback((blob: Blob | null) => {
    if (current.current) URL.revokeObjectURL(current.current)
    current.current = blob ? URL.createObjectURL(blob) : null
    setUrl(current.current)
  }, [])

  return [url, setBlob]
}
