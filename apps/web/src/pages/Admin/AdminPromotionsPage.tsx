import { Plus } from 'lucide-react'
import { useCallback, useState } from 'react'

import type { PromotionListFilters } from '@/components/sections/admin/adminKeys'
import { DeleteAdminPromotionDialog } from '@/components/sections/admin/promotions/DeleteAdminPromotionDialog'
import {
  CreatePromotionDialog,
  EditPromotionDialog,
} from '@/components/sections/admin/promotions/PromotionDialogs'
import { PromotionsFilters } from '@/components/sections/admin/promotions/PromotionsFilters'
import { PromotionsTable } from '@/components/sections/admin/promotions/PromotionsTable'
import { Button } from '@/components/ui/Button'
import { Heading } from '@/components/ui/Heading'
import { adminCatalogCopy } from '@/data/es-AR/adminCatalog'
import { cn } from '@/lib/cn'
import type { AdminPromotionResponse } from '@/services/api-types'

const copy = adminCatalogCopy.promotions

type OpenDialog =
  | { kind: 'create' }
  | { kind: 'edit'; promotion: AdminPromotionResponse }
  | { kind: 'delete'; promotion: AdminPromotionResponse }

// /admin/promociones (spec 16): every business's promotions; publish one on behalf of a business,
// edit or remove any of them.
export default function AdminPromotionsPage() {
  const [filters, setFilters] = useState<PromotionListFilters>({
    status: undefined,
    businessId: undefined,
  })
  const [dialog, setDialog] = useState<OpenDialog>()
  const [done, setDone] = useState('')
  const closeDialog = useCallback(() => setDialog(undefined), [])
  const onEdit = useCallback((promotion: AdminPromotionResponse) => {
    setDone('')
    setDialog({ kind: 'edit', promotion })
  }, [])
  const onDelete = useCallback((promotion: AdminPromotionResponse) => {
    setDone('')
    setDialog({ kind: 'delete', promotion })
  }, [])

  return (
    <>
      <title>{copy.documentTitle}</title>
      <div className="flex flex-col gap-8">
        <div className="flex flex-wrap items-end justify-between gap-4">
          <div className="flex flex-col gap-3">
            <Heading level={2} as="h1">
              {copy.title}
            </Heading>
            <p className="text-ink-muted">{copy.description}</p>
          </div>
          <Button
            onClick={() => {
              setDone('')
              setDialog({ kind: 'create' })
            }}
          >
            <Plus aria-hidden="true" className="size-5" />
            {copy.create}
          </Button>
        </div>
        {/* Stays mounted (as sr-only while empty) so each message is announced. */}
        <output className={cn('block text-primary', !done && 'sr-only')}>{done}</output>
        <PromotionsFilters filters={filters} onChange={setFilters} />
        <PromotionsTable filters={filters} onEdit={onEdit} onDelete={onDelete} />
      </div>
      {dialog?.kind === 'create' && (
        <CreatePromotionDialog onClose={closeDialog} onSaved={setDone} />
      )}
      {dialog?.kind === 'edit' && (
        <EditPromotionDialog
          key={dialog.promotion.id}
          promotion={dialog.promotion}
          onClose={closeDialog}
          onSaved={setDone}
        />
      )}
      {dialog?.kind === 'delete' && (
        <DeleteAdminPromotionDialog
          key={dialog.promotion.id}
          promotion={dialog.promotion}
          onClose={closeDialog}
          onDeleted={setDone}
        />
      )}
    </>
  )
}
