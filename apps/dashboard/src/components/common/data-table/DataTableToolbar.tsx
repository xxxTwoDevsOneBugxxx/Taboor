import type * as React from 'react'
import type { Table } from '@tanstack/react-table'
import { SearchIcon, XIcon } from 'lucide-react'
import { Input } from '@/components/ui/input'
import { Button } from '@/components/ui/button'
import { cn } from '@/lib/utils'
import { useDirection } from '#/hooks/use-direction'

interface DataTableToolbarProps<TData> {
  table?: Table<TData>
  searchConfig?: {
    value: string
    onChange: (value: string) => void
    placeholder?: string
  }
  filterSlot?: React.ReactNode
  actionSlot?: React.ReactNode
  onResetFilters?: () => void
  hasActiveFilters?: boolean
  className?: string
}

export function DataTableToolbar<TData>({
  table: _table,
  searchConfig,
  filterSlot,
  actionSlot,
  onResetFilters,
  hasActiveFilters,
  className,
}: DataTableToolbarProps<TData>) {
  const direction = useDirection()
  const isRtl = direction === 'rtl'

  return (
    <div
      className={cn(
        '@container/toolbar flex flex-wrap items-center justify-between gap-2.5 @4xl/toolbar:gap-3 border-b border-border bg-card p-3 @3xl/toolbar:p-4',
        className,
      )}
    >
      {/* Search & Filters */}
      <div className="flex min-w-0 flex-1 flex-wrap @xl/toolbar:flex-nowrap items-center gap-2 @4xl/toolbar:gap-2.5">
        {searchConfig && (
          <div className="relative min-w-0 w-full @xl/toolbar:w-auto @xl/toolbar:min-w-[160px] @xl/toolbar:flex-1 max-w-md">
            <SearchIcon className="absolute start-3 top-1/2 -translate-y-1/2 size-4 text-muted-foreground pointer-events-none" />
            <Input
              type="text"
              value={searchConfig.value}
              onChange={(e) => searchConfig.onChange(e.target.value)}
              placeholder={searchConfig.placeholder ?? (isRtl ? 'بحث...' : 'Search...')}
              className="ps-9.5 pe-9"
            />
            {searchConfig.value && (
              <button
                type="button"
                onClick={() => searchConfig.onChange('')}
                className="absolute end-2.5 top-1/2 -translate-y-1/2 rounded p-1 text-muted-foreground hover:bg-muted hover:text-foreground"
                aria-label={isRtl ? 'مسح البحث' : 'Clear search'}
                title={isRtl ? 'مسح البحث' : 'Clear search'}
              >
                <XIcon className="size-3.5" />
              </button>
            )}
          </div>
        )}

        {/* Custom Filter Slot (Status dropdowns, chips, etc.) */}
        {filterSlot}

        {/* Reset Button */}
        {hasActiveFilters && onResetFilters && (
          <Button
            variant="outline"
            size="sm"
            onClick={onResetFilters}
            className="gap-1.5"
          >
            <XIcon className="size-3.5" />
            {isRtl ? 'إعادة ضبط' : 'Reset'}
          </Button>
        )}
      </div>

      {/* Actions Slot (e.g., Export, Create button, View options) */}
      {actionSlot && <div className="flex items-center gap-2">{actionSlot}</div>}
    </div>
  )
}
