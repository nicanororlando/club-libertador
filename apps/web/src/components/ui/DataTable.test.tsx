import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { axe } from 'vitest-axe'

import { DataTable, type DataTableColumn, type DataTableSort } from './DataTable'

interface Row {
  id: string
  name: string
  joined: string
}

type ColumnId = 'name' | 'joined'

const columns: DataTableColumn<Row, ColumnId>[] = [
  { id: 'name', header: 'Nombre', isRowHeader: true, sortable: true, cell: (row) => row.name },
  {
    id: 'joined',
    header: 'Alta',
    sortable: true,
    firstDirection: 'desc',
    cell: (row) => row.joined,
  },
]

const rows: Row[] = [
  { id: '1', name: 'Ana', joined: '1 dic 2026' },
  { id: '2', name: 'Bruno', joined: '2 dic 2026' },
]

const labels = {
  loading: 'Cargando…',
  empty: 'Sin resultados.',
  error: 'Falló.',
  retry: 'Reintentar',
}

function renderTable(props: Partial<Parameters<typeof DataTable<Row, ColumnId>>[0]> = {}) {
  return render(
    <DataTable
      caption="Socios"
      columns={columns}
      rows={rows}
      rowKey={(row) => row.id}
      state="ready"
      labels={labels}
      {...props}
    />,
  )
}

describe('DataTable', () => {
  it('renders the rows with a caption, row headers and the current sort', async () => {
    const { container } = renderTable({
      sort: { columnId: 'joined', direction: 'desc' },
      onSortChange: vi.fn<(sort: DataTableSort<ColumnId>) => void>(),
    })

    const table = screen.getByRole('table', { name: 'Socios' })
    expect(within(table).getByRole('rowheader', { name: 'Bruno' })).toBeInTheDocument()
    expect(within(table).getByRole('columnheader', { name: /Alta/ })).toHaveAttribute(
      'aria-sort',
      'descending',
    )
    expect(within(table).getByRole('columnheader', { name: /Nombre/ })).not.toHaveAttribute(
      'aria-sort',
    )
    expect(screen.getByRole('region', { name: 'Socios' })).toHaveAttribute('tabindex', '0')
    expect(await axe(container)).toHaveNoViolations()
  })

  it('asks for a new sort: the first direction of a column, then the other one', async () => {
    const onSortChange = vi.fn<(sort: DataTableSort<ColumnId>) => void>()
    const { rerender } = renderTable({ onSortChange })

    await userEvent.click(screen.getByRole('button', { name: 'Alta' }))
    expect(onSortChange).toHaveBeenLastCalledWith({ columnId: 'joined', direction: 'desc' })

    rerender(
      <DataTable
        caption="Socios"
        columns={columns}
        rows={rows}
        rowKey={(row) => row.id}
        state="ready"
        labels={labels}
        sort={{ columnId: 'joined', direction: 'desc' }}
        onSortChange={onSortChange}
      />,
    )
    await userEvent.click(screen.getByRole('button', { name: 'Alta' }))
    expect(onSortChange).toHaveBeenLastCalledWith({ columnId: 'joined', direction: 'asc' })
  })

  it('sorts from the keyboard', async () => {
    const onSortChange = vi.fn<(sort: DataTableSort<ColumnId>) => void>()
    renderTable({ onSortChange })

    await userEvent.tab()
    expect(screen.getByRole('region', { name: 'Socios' })).toHaveFocus()
    await userEvent.tab()
    expect(screen.getByRole('button', { name: 'Nombre' })).toHaveFocus()
    await userEvent.keyboard('{Enter}')

    expect(onSortChange).toHaveBeenCalledWith({ columnId: 'name', direction: 'asc' })
  })

  it('shows plain headers when the table is not sortable', () => {
    renderTable()

    expect(screen.queryByRole('button')).not.toBeInTheDocument()
  })

  it('shows the loading state', async () => {
    const { container } = renderTable({ rows: [], state: 'loading' })

    expect(screen.getByRole('status')).toHaveTextContent(labels.loading)
    expect(await axe(container)).toHaveNoViolations()
  })

  it('shows the empty state', async () => {
    const { container } = renderTable({ rows: [] })

    expect(screen.getByRole('cell', { name: labels.empty })).toBeVisible()
    expect(await axe(container)).toHaveNoViolations()
  })

  it('shows the error state with a retry, below the rows already loaded', async () => {
    const onRetry = vi.fn<() => void>()
    const { container } = renderTable({ state: 'error', onRetry })

    expect(screen.getByRole('alert')).toHaveTextContent(labels.error)
    expect(screen.getByRole('rowheader', { name: 'Ana' })).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: labels.retry }))
    expect(onRetry).toHaveBeenCalledOnce()
    expect(await axe(container)).toHaveNoViolations()
  })
})
