import { http, HttpResponse } from 'msw'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { mockUploadTicket } from '@/mocks/data'
import { server } from '@/mocks/server'

import { ApiError, setAccessTokenProvider } from './http'
import { publishPromotionImage, uploadImage } from './promotions'

const image = new Blob(['jpeg-bytes'], { type: 'image/jpeg' })
const cloudinaryUrl = 'https://api.cloudinary.com/v1_1/club/image/upload'
const cors = { 'Access-Control-Allow-Origin': '*' }

// Listening to upload progress makes the browser send a CORS preflight first.
function serveCloudinary(answer: (request: Request) => Response) {
  server.use(
    http.options(
      cloudinaryUrl,
      () =>
        new HttpResponse(null, {
          status: 204,
          headers: { ...cors, 'Access-Control-Allow-Methods': 'POST' },
        }),
    ),
    http.post(cloudinaryUrl, ({ request }) => answer(request)),
  )
}

describe('promotion image upload', () => {
  let removeProvider: (() => void) | undefined
  afterEach(() => removeProvider?.())

  it('posts the ticket fields and the file to the local storage with the token, then confirms', async () => {
    removeProvider = setAccessTokenProvider(() => Promise.resolve('owner-token'))
    let form = ''
    let authorization: string | null = null
    let confirmed: unknown
    server.use(
      http.post('/api/dev/media/upload', async ({ request }) => {
        authorization = request.headers.get('Authorization')
        form = await request.text()
        return HttpResponse.json({ public_id: mockUploadTicket.fields.public_id })
      }),
      http.put('/api/v1/businesses/me/promotion/image', async ({ request }) => {
        confirmed = await request.json()
        return HttpResponse.json({ content: { imageUrl: '/api/dev/media/x' }, metadata: {} })
      }),
    )

    const imageUrl = await publishPromotionImage(image)

    expect(imageUrl).toBe('/api/dev/media/x')
    expect(authorization).toBe('Bearer owner-token')
    for (const [name, value] of Object.entries(mockUploadTicket.fields)) {
      expect(form).toMatch(new RegExp(`name="${name}"\\r\\n\\r\\n${value}\\r\\n`))
    }
    expect(form).toMatch(
      /name="file"; filename="promocion.jpg"\r\nContent-Type: image\/jpeg\r\n\r\njpeg-bytes/,
    )
    expect(confirmed).toEqual({ storageId: mockUploadTicket.fields.public_id })
  })

  it('sends the file to Cloudinary without the member token', async () => {
    removeProvider = setAccessTokenProvider(() => Promise.resolve('owner-token'))
    let authorization: string | null = 'unset'
    const progress: number[] = []
    serveCloudinary((request) => {
      authorization = request.headers.get('Authorization')
      return HttpResponse.json({ public_id: 'p-1' }, { headers: cors })
    })

    const storageId = await uploadImage({ ...mockUploadTicket, uploadUrl: cloudinaryUrl }, image, {
      onProgress: (fraction) => progress.push(fraction),
    })

    expect(storageId).toBe(mockUploadTicket.fields.public_id)
    expect(authorization).toBeNull()
    expect(progress.at(-1)).toBe(1)
  })

  it('reports a file Cloudinary rejects as an invalid image', async () => {
    serveCloudinary(() =>
      HttpResponse.json(
        { error: { message: 'Invalid image file' } },
        { status: 400, headers: cors },
      ),
    )

    const ticket = { ...mockUploadTicket, uploadUrl: cloudinaryUrl }
    await expect(uploadImage(ticket, image)).rejects.toMatchObject({
      status: 400,
      code: 'invalid_image',
    })
  })

  it('refuses a ticket for any other host', async () => {
    const send = vi.spyOn(XMLHttpRequest.prototype, 'send')
    const ticket = { ...mockUploadTicket, uploadUrl: 'https://example.com/upload' }

    await expect(uploadImage(ticket, image)).rejects.toBeInstanceOf(ApiError)
    expect(send).not.toHaveBeenCalled()
  })
})
