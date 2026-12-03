import { useId, useRef, useState, type FormEvent } from 'react'

import { Button } from '@/components/ui/Button'
import { Heading } from '@/components/ui/Heading'
import { TextField } from '@/components/ui/TextField'
import { adminCategoriesCopy } from '@/data/es-AR/adminCategories'
import { useOpenOnMount } from '@/hooks/useOpenOnMount'
import { CATEGORY_LIMITS, type CategoryResponse } from '@/services/api-types'

import { categoryErrorMessage } from './categoryErrors'
import { useSaveCategory } from './useAdminCategories'

const copy = adminCategoriesCopy
const { nameMin, nameMax, sortOrderMin, sortOrderMax } = CATEGORY_LIMITS

function parseName(value: string): string | undefined {
  const name = value.trim()
  return name.length >= nameMin && name.length <= nameMax ? name : undefined
}

function parseSortOrder(value: string): number | undefined {
  const sortOrder = Number(value)
  const valid =
    value.trim() !== '' &&
    Number.isInteger(sortOrder) &&
    sortOrder >= sortOrderMin &&
    sortOrder <= sortOrderMax
  return valid ? sortOrder : undefined
}

interface CategoryFormDialogProps {
  // The category to edit; a new one when missing.
  category?: CategoryResponse
  defaultSortOrder: number
  onClose: () => void
  onSaved: (message: string) => void
}

// Creates or edits a category (name and order). It is rendered only while open.
export function CategoryFormDialog({
  category,
  defaultSortOrder,
  onClose,
  onSaved,
}: CategoryFormDialogProps) {
  const dialogRef = useRef<HTMLDialogElement>(null)
  const titleId = useId()
  const [name, setName] = useState(category?.name ?? '')
  const [sortOrder, setSortOrder] = useState(String(category?.sortOrder ?? defaultSortOrder))
  const [invalid, setInvalid] = useState({ name: false, sortOrder: false })
  const save = useSaveCategory(category?.id)
  const dialogCopy = category ? copy.editDialog : copy.createDialog
  useOpenOnMount(dialogRef)

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    const body = { name: parseName(name), sortOrder: parseSortOrder(sortOrder) }
    setInvalid({ name: body.name === undefined, sortOrder: body.sortOrder === undefined })
    if (body.name === undefined || body.sortOrder === undefined) return
    const saved = { name: body.name, sortOrder: body.sortOrder }
    save.mutate(saved, {
      onSuccess: () => {
        dialogRef.current?.close()
        onSaved(dialogCopy.done(saved.name))
      },
    })
  }

  return (
    <dialog
      ref={dialogRef}
      aria-labelledby={titleId}
      onClose={onClose}
      className="m-auto w-full max-w-lg modal-dialog rounded-card bg-surface p-6 text-ink shadow-panel"
    >
      <form onSubmit={submit} noValidate className="flex flex-col gap-6">
        <Heading level={3} as="h1" id={titleId}>
          {category ? copy.editDialog.title(category.name) : copy.createDialog.title}
        </Heading>
        <TextField
          label={copy.form.name}
          value={name}
          onChange={(event) => setName(event.target.value)}
          hint={copy.form.nameHint}
          error={invalid.name ? copy.form.nameInvalid : undefined}
          maxLength={nameMax}
          autoComplete="off"
          required
        />
        <TextField
          label={copy.form.sortOrder}
          type="number"
          inputMode="numeric"
          min={sortOrderMin}
          max={sortOrderMax}
          step={1}
          value={sortOrder}
          onChange={(event) => setSortOrder(event.target.value)}
          hint={copy.form.sortOrderHint}
          error={invalid.sortOrder ? copy.form.sortOrderInvalid : undefined}
          required
        />
        {save.isError && (
          <p role="alert" className="text-error">
            {categoryErrorMessage(save.error)}
          </p>
        )}
        <div className="flex flex-wrap justify-end gap-3">
          <Button type="submit" disabled={save.isPending}>
            {save.isPending ? copy.form.pending : dialogCopy.submit}
          </Button>
          <Button variant="outline" data-autofocus onClick={() => dialogRef.current?.close()}>
            {copy.form.cancel}
          </Button>
        </div>
      </form>
    </dialog>
  )
}
