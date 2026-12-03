// Checks the built entry chunk: each identity provider stays in its own lazy chunk (loaded only
// where sign-in runs), so dist/assets/index-*.js must contain neither the Auth0 SDK nor the local
// identity provider (DEC-010, its /api/dev-auth calls), the local fake checkout page stays in its
// own page chunk (its /api/dev/mercado-pago calls), and so does the QR encoder (the credential
// page). Prints the chunk size.
import { readFileSync } from 'node:fs'
import { gzipSync } from 'node:zlib'

const dist = new URL('../dist/', import.meta.url)
const html = readFileSync(new URL('index.html', dist), 'utf8')
const entry = /<script type="module"[^>]*src="\/(assets\/index-[\w-]+\.js)"/.exec(html)?.[1]
if (!entry) {
  console.error(
    'check:bundle: no assets/index-*.js entry script in dist/index.html; run npm run build',
  )
  process.exit(1)
}

const source = readFileSync(new URL(entry, dist))
// The app's own names may appear: the runtime-config keys, the `identityProvider` value "auth0"
// and the lazy provider (its import and chunk).
const sdkCode = source
  .toString('utf8')
  .replaceAll(/\b(?:auth0Domain|auth0ClientId|auth0Audience|Auth0SessionProvider)\b/g, '')
  .replaceAll(/([`'"])auth0\1/g, '')
const kB = (bytes) => `${(bytes / 1000).toFixed(2)} kB`
console.info(
  `check:bundle: ${entry} ${kB(source.byteLength)} (gzip ${kB(gzipSync(source).byteLength)})`,
)

if (/auth0/i.test(sdkCode)) {
  console.error(`check:bundle: ${entry} contains the Auth0 SDK; load it with a dynamic import()`)
  process.exit(1)
}

if (source.toString('utf8').includes('/api/dev-auth')) {
  console.error(
    `check:bundle: ${entry} contains the local identity provider; load LocalSessionProvider with a dynamic import()`,
  )
  process.exit(1)
}

if (source.toString('utf8').includes('/api/dev/mercado-pago')) {
  console.error(
    `check:bundle: ${entry} contains the local Mercado Pago checkout; keep it in its lazy page chunk`,
  )
  process.exit(1)
}

// The QR encoder (uqr) is needed only by the credential page (spec 17).
if (source.toString('utf8').includes('Mask value out of range')) {
  console.error(
    `check:bundle: ${entry} contains the QR encoder; keep it in the credential page's lazy chunk`,
  )
  process.exit(1)
}
