import { Link } from 'react-router'

import { uiLabels } from '@/data/es-AR/uiLabels'

// The club's mark: a C whose dot became a tick (a benefit, registered). public/logo.svg and
// public/favicon.svg hold the same drawing; the app icons are generated from it (npm run icons).
function LogoMark() {
  return (
    <svg viewBox="0 0 48 48" aria-hidden="true" data-theme="light" className="size-9 shrink-0">
      <rect width="48" height="48" rx="12" className="fill-primary" />
      <path
        d="M27.2 15.4A10.5 10.5 0 1 0 27.2 32.6"
        fill="none"
        strokeWidth="5"
        strokeLinecap="round"
        className="stroke-lime"
      />
      <path
        d="M21.5 24.5l4.5 4.5 10.5-11"
        fill="none"
        strokeWidth="4.5"
        strokeLinecap="round"
        strokeLinejoin="round"
        className="stroke-lime"
      />
    </svg>
  )
}

export function Logo() {
  return (
    <Link
      to="/"
      aria-label={uiLabels.homeLink}
      className="flex items-center gap-3 rounded-control text-card-title text-ink"
    >
      <LogoMark />
      <span>{uiLabels.siteName}</span>
    </Link>
  )
}
