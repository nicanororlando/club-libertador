// Run `npm run icons` after changing public/logo.svg; the generated PNGs are committed.
// A plain object (no import) so the generator stays out of the dependencies: `npm run icons` runs a pinned
// version through npx, which keeps its native image library (sharp, LGPL binaries) out of the lockfile.
export default {
  headLinkOptions: { preset: '2023' },
  preset: {
    transparent: { sizes: [192, 512], favicons: [[48, 'favicon.ico']] },
    maskable: {
      sizes: [192, 512],
      padding: 0.3,
      resizeOptions: { background: '#165a3c' },
    },
    apple: { sizes: [180], padding: 0.3, resizeOptions: { background: '#165a3c' } },
  },
  images: ['public/logo.svg'],
}
