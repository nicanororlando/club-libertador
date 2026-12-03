import { describe, expect, it } from 'vitest'

import { isSameOrigin, sameOriginPath } from './sameOrigin'

const origin = 'https://clublibertador.com'

// What a string check lets through or has to list one by one; the URL parser decides all of them.
const offOrigin: [name: string, value: string][] = [
  ['a tab after the slash', '/\t/evil.example'],
  ['a newline after the slash', '/\n/evil.example/x'],
  ['a backslash', '/\\evil.example'],
  ['two backslashes', '\\\\evil.example'],
  ['a protocol-relative URL', '//evil.example/x'],
  ['an absolute URL', 'https://evil.example/x'],
  ['a host that starts like ours', 'https://clublibertador.com.evil.example/'],
  ['our host as the user name', 'https://clublibertador.com@evil.example/'],
  ['another port', 'https://clublibertador.com:8443/'],
  ['plain http', 'http://clublibertador.com/'],
  ['a javascript: URL', 'javascript:alert(1)'],
  ['a data: URL', 'data:text/html,<script>alert(1)</script>'],
  ['a blob: URL of another origin', 'blob:https://evil.example/1b2c'],
]

describe('sameOriginPath', () => {
  it.each([
    ['/planes?plan=CUSTOMER', '/planes?plan=CUSTOMER'],
    ['/promociones/pro_01#detalle', '/promociones/pro_01#detalle'],
    ['/', '/'],
    ['https://clublibertador.com/cuenta?tab=1', '/cuenta?tab=1'],
    ['https://clublibertador.com:443/cuenta', '/cuenta'],
    ['/a/../b', '/b'],
  ])('answers the path of %s', (value, path) => {
    expect(sameOriginPath(value, origin)).toBe(path)
  })

  it.each(offOrigin)('rejects %s', (_name, value) => {
    expect(sameOriginPath(value, origin)).toBeUndefined()
    expect(isSameOrigin(value, origin)).toBe(false)
  })

  it.each([undefined, null, 7, { href: '/planes' }])('rejects a value that is no string', (v) => {
    expect(sameOriginPath(v, origin)).toBeUndefined()
  })

  it('rejects everything when the trusted origin is opaque or no URL', () => {
    expect(sameOriginPath('/planes', 'null')).toBeUndefined()
    expect(sameOriginPath('data:text/plain,a', 'data:text/plain,a')).toBeUndefined()
    expect(isSameOrigin('about:blank', 'about:blank')).toBe(false)
  })
})

describe('isSameOrigin', () => {
  it('compares parsed origins, so default ports and paths do not matter', () => {
    expect(isSameOrigin('https://clublibertador.com:443/x?y#z', origin)).toBe(true)
    expect(isSameOrigin('/dev/checkout/pre_01', 'http://localhost:5173')).toBe(true)
    expect(isSameOrigin('http://localhost:5174/', 'http://localhost:5173')).toBe(false)
  })
})
