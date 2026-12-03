import { useEffect, useRef, useState } from 'react'

import { PageLoading } from '@/components/layout/PageLoading'
import { BusinessForm } from '@/components/sections/business/BusinessForm'
import { businessFormFrom } from '@/components/sections/business/businessFormValues'
import { Drawer } from '@/components/ui/Drawer'
import { LoadError } from '@/components/ui/LoadError'
import { adminCatalogCopy } from '@/data/es-AR/adminCatalog'
import { cn } from '@/lib/cn'
import { openDialog } from '@/lib/dialog'
import { ApiError } from '@/services/http'

import { adminCatalogErrorMessage } from '../catalogErrors'
import { DetailGroup } from '../members/MemberDetails'
import { BusinessModeration } from './BusinessModeration'
import { useAdminBusiness, useUpdateAdminBusiness } from './useAdminBusinesses'

const copy = adminCatalogCopy.businessDrawer

function isNotFound(error: unknown): boolean {
  return error instanceof ApiError && error.status === 404
}

function BusinessDrawerContent({ businessId }: { businessId: string }) {
  const business = useAdminBusiness(businessId)
  const update = useUpdateAdminBusiness(businessId)
  const [done, setDone] = useState('')

  if (business.isPending) return <PageLoading label={copy.loading} />
  if (business.isError) {
    return (
      <LoadError
        message={
          isNotFound(business.error) ? adminCatalogCopy.errors.business_not_found : copy.error
        }
        retryLabel={copy.retry}
        onRetry={() => void business.refetch()}
      />
    )
  }
  return (
    <>
      <output className={cn('block text-primary', done && 'mb-6')}>{done}</output>
      <div className="flex flex-col gap-8">
        <BusinessModeration business={business.data} onDone={setDone} />
        <DetailGroup title={copy.profile}>
          {/* Admins can edit a suspended business too (to fix it before reactivating). */}
          <BusinessForm
            initial={businessFormFrom(business.data)}
            submitLabel={copy.save}
            pendingLabel={copy.saving}
            pending={update.isPending}
            error={update.error}
            errorMessage={adminCatalogErrorMessage}
            onSubmit={(body) => update.mutate(body, { onSuccess: () => setDone(copy.saved) })}
          />
        </DetailGroup>
      </div>
    </>
  )
}

interface BusinessDrawerProps {
  // The business to show; the drawer opens when it's set.
  businessId: string | undefined
  onClose: () => void
}

// A business's moderation and profile, in a drawer over the list.
export function BusinessDrawer({ businessId, onClose }: BusinessDrawerProps) {
  const dialogRef = useRef<HTMLDialogElement>(null)
  const business = useAdminBusiness(businessId)

  useEffect(() => {
    if (businessId !== undefined && !dialogRef.current?.open) openDialog(dialogRef.current)
  }, [businessId])

  return (
    <Drawer
      dialogRef={dialogRef}
      title={business.data?.name ?? copy.loading}
      closeLabel={copy.close}
      onClose={onClose}
    >
      {businessId !== undefined && (
        <BusinessDrawerContent key={businessId} businessId={businessId} />
      )}
    </Drawer>
  )
}
