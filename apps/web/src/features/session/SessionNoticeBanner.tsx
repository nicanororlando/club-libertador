import { X } from 'lucide-react'

import { Container } from '@/components/ui/Container'
import { sessionCopy } from '@/data/es-AR/session'
import { cn } from '@/lib/cn'

import { useSession } from './sessionContext'

// A non-blocking message about sign-in (for example when it isn't configured in this environment).
// The <output> live region stays mounted so the message is announced when it appears.
export function SessionNoticeBanner() {
  const { notice, dismissNotice } = useSession()
  return (
    <div className={cn(notice && 'border-b border-border bg-primary-soft')}>
      <Container
        size="wide"
        className={cn('flex items-center justify-between gap-4', notice && 'py-3')}
      >
        <output className="text-primary">{notice ? sessionCopy.notices[notice] : ''}</output>
        {notice && (
          <button
            type="button"
            onClick={dismissNotice}
            aria-label={sessionCopy.notices.dismiss}
            className="rounded-control p-2 text-primary hover:bg-surface"
          >
            <X aria-hidden="true" className="size-5" />
          </button>
        )}
      </Container>
    </div>
  )
}
