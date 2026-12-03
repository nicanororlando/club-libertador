import { afterEach, describe, expect, it, vi } from 'vitest'

import { saveFile } from './saveFile'

describe('saveFile', () => {
  afterEach(() => {
    vi.useRealTimers()
  })

  it('downloads the blob and revokes its URL only after the browser had time to read it', () => {
    vi.useFakeTimers()
    vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:export')
    const revoke = vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => undefined)
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
      this: HTMLAnchorElement,
    ) {
      expect(this).toHaveAttribute('download', 'datos.json')
      expect(this).toHaveAttribute('href', 'blob:export')
    })

    saveFile(new Blob(['{}']), 'datos.json')

    expect(click).toHaveBeenCalledOnce()
    expect(document.querySelector('a[download]')).not.toBeInTheDocument()
    vi.advanceTimersByTime(29_999)
    expect(revoke).not.toHaveBeenCalled()
    vi.advanceTimersByTime(1)
    expect(revoke).toHaveBeenCalledWith('blob:export')
  })
})
