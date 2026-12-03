import { Button } from '@/components/ui/Button'

interface ListFooterProps {
  countLabel: string
  hasMore: boolean
  loadingMore: boolean
  loadMoreLabel: string
  loadingMoreLabel: string
  onLoadMore: () => void
}

// Under an admin list: how many rows are shown, and "Cargar más" while there are more.
export function ListFooter({
  countLabel,
  hasMore,
  loadingMore,
  loadMoreLabel,
  loadingMoreLabel,
  onLoadMore,
}: ListFooterProps) {
  return (
    <div className="flex flex-wrap items-center justify-between gap-4">
      <output className="text-ink-muted">{countLabel}</output>
      {hasMore && (
        <Button variant="outline" disabled={loadingMore} onClick={onLoadMore}>
          {loadingMore ? loadingMoreLabel : loadMoreLabel}
        </Button>
      )}
    </div>
  )
}
