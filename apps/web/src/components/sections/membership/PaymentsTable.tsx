import { useId } from 'react'

import { Button } from '@/components/ui/Button'
import { DataTable, type DataTableColumn, type DataTableState } from '@/components/ui/DataTable'
import { Heading } from '@/components/ui/Heading'
import { membershipCopy } from '@/data/es-AR/membership'
import { formatDate, formatPrice } from '@/lib/format'
import type { PaymentResponse } from '@/services/api-types'

import { planName } from './membershipState'
import { usePayments } from './useSubscription'

const copy = membershipCopy.payments

type PaymentColumn = 'paidAt' | 'plan' | 'amount' | 'status'

const columns: readonly DataTableColumn<PaymentResponse, PaymentColumn>[] = [
  {
    id: 'paidAt',
    header: copy.columns.paidAt,
    cell: (payment) => formatDate(payment.paidAt),
    isRowHeader: true,
    className: 'whitespace-nowrap',
  },
  { id: 'plan', header: copy.columns.plan, cell: (payment) => planName(payment.plan) },
  {
    id: 'amount',
    header: copy.columns.amount,
    cell: (payment) => formatPrice(payment.amountArs),
    className: 'whitespace-nowrap',
  },
  { id: 'status', header: copy.columns.status, cell: (payment) => copy.statuses[payment.status] },
]

const labels = {
  loading: copy.loading,
  empty: copy.empty,
  error: copy.error,
  retry: copy.retry,
}

const noPayments: PaymentResponse[] = []

// The payment history, newest first, a page at a time.
export function PaymentsTable() {
  const titleId = useId()
  const payments = usePayments()
  const rows = payments.data?.pages.flatMap((page) => page.payments) ?? noPayments
  const state: DataTableState = payments.isError
    ? 'error'
    : payments.isPending
      ? 'loading'
      : 'ready'

  return (
    <section className="flex flex-col gap-4" aria-labelledby={titleId}>
      <Heading level={4} as="h2" id={titleId}>
        {copy.title}
      </Heading>
      <DataTable
        caption={copy.caption}
        columns={columns}
        rows={rows}
        rowKey={(payment) => payment.id}
        state={state}
        labels={labels}
        onRetry={() => void payments.refetch()}
      />
      {payments.hasNextPage && (
        <Button
          variant="outline"
          className="self-start"
          disabled={payments.isFetchingNextPage}
          onClick={() => void payments.fetchNextPage()}
        >
          {payments.isFetchingNextPage ? copy.loadingMore : copy.more}
        </Button>
      )}
    </section>
  )
}
