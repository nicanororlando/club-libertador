import { PageLoading } from '@/components/layout/PageLoading'
import { Button } from '@/components/ui/Button'
import { Heading } from '@/components/ui/Heading'
import { LoadError } from '@/components/ui/LoadError'
import { discoveryCopy } from '@/data/es-AR/discovery'
import { promotionPath } from '@/data/paths'
import type { PromotionSummary } from '@/services/api-types'

import { FeedFilters } from './FeedFilters'
import { PromotionCard, type CardImageLoading } from './PromotionCard'
import { isSubscriptionRequired } from './discoveryErrors'
import { SubscriptionRequired } from './SubscriptionRequired'
import { usePromotionFeed } from './useDiscovery'
import { useFeedFilters } from './useFeedFilters'

const copy = discoveryCopy.feed

// The first card is the likely LCP element and the second shares its row on tablets; both load
// at once, the rest lazily.
function imageLoadingAt(index: number): CardImageLoading {
  if (index === 0) return 'priority'
  return index === 1 ? 'eager' : 'lazy'
}

function PromotionGrid({ promotions }: { promotions: PromotionSummary[] }) {
  return (
    <ul className="grid gap-6 sm:grid-cols-2 lg:grid-cols-3">
      {promotions.map((promotion, index) => (
        <li key={promotion.id}>
          <PromotionCard
            promotion={promotion}
            to={promotionPath(promotion.id)}
            imageLoading={imageLoadingAt(index)}
          />
        </li>
      ))}
    </ul>
  )
}

function emptyMessage(q: string, categoryId: string): string {
  if (q) return copy.noResults(q)
  return categoryId ? copy.emptyCategory : copy.empty
}

type Feed = ReturnType<typeof usePromotionFeed>

function FeedResults({ feed }: { feed: Feed }) {
  const promotions = feed.data?.pages.flatMap((page) => page.promotions) ?? []
  const total = feed.data?.pages.at(-1)?.total ?? 0
  if (promotions.length === 0) return null
  return (
    <div className="flex flex-col items-center gap-6">
      <PromotionGrid promotions={promotions} />
      <output className="text-ink-subtle">{copy.count(promotions.length, total)}</output>
      {feed.isFetchNextPageError && (
        <p role="alert" className="text-error">
          {copy.loadError}
        </p>
      )}
      {feed.hasNextPage && (
        <Button
          variant="outline"
          disabled={feed.isFetchingNextPage}
          onClick={() => void feed.fetchNextPage()}
        >
          {feed.isFetchingNextPage ? copy.loadingMore : copy.loadMore}
        </Button>
      )}
    </div>
  )
}

function FeedBody({
  q,
  categoryId,
  onClear,
}: {
  q: string
  categoryId: string
  onClear: () => void
}) {
  const feed = usePromotionFeed({ q: q || undefined, categoryId: categoryId || undefined })
  if (feed.isPending) return <PageLoading label={copy.loading} />
  if (feed.isError && !feed.isFetchNextPageError) {
    if (isSubscriptionRequired(feed.error)) return <SubscriptionRequired />
    return (
      <LoadError
        message={copy.loadError}
        retryLabel={copy.retry}
        onRetry={() => void feed.refetch()}
      />
    )
  }
  if (feed.data?.pages[0]?.total === 0) {
    return (
      <div className="flex flex-col items-start gap-4">
        <p className="text-lead text-ink-muted">{emptyMessage(q, categoryId)}</p>
        {(q || categoryId) && (
          <Button variant="outline" onClick={onClear}>
            {copy.clearFilters}
          </Button>
        )}
      </div>
    )
  }
  return <FeedResults feed={feed} />
}

// The member home's promotions: search, category chips, the cards and "Cargar más" (a button,
// not infinite scroll, so keyboard and screen reader users reach the footer).
export function PromotionFeed() {
  const filters = useFeedFilters()
  return (
    <div className="flex flex-col gap-8">
      <Heading level={3} as="h2">
        {copy.title}
      </Heading>
      <FeedFilters
        search={filters.search}
        onSearchChange={filters.setSearch}
        categoryId={filters.categoryId}
        onCategoryChange={filters.setCategory}
      />
      <FeedBody q={filters.q} categoryId={filters.categoryId} onClear={filters.clear} />
    </div>
  )
}
