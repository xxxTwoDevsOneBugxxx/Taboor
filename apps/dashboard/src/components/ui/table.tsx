import * as React from 'react'
import { cn } from '@/lib/utils'

export type TableContainerMode = 'compact' | 'intermediate' | 'expanded'

export const TABLE_CONTAINER_BREAKPOINTS = {
  intermediate: 1200,
  expanded: 1800,
} as const

function getTableContainerMode(width: number): TableContainerMode {
  if (width >= TABLE_CONTAINER_BREAKPOINTS.expanded) return 'expanded'
  if (width >= TABLE_CONTAINER_BREAKPOINTS.intermediate) return 'intermediate'
  return 'compact'
}

const TableContainerContext =
  React.createContext<TableContainerMode>('compact')

function useTableContainerMode() {
  return React.useContext(TableContainerContext)
}

function Table({ className, ...props }: React.ComponentProps<'table'>) {
  const containerRef = React.useRef<HTMLDivElement>(null)
  const [mode, setMode] = React.useState<TableContainerMode>('compact')

  React.useLayoutEffect(() => {
    const el = containerRef.current
    if (!el) return

    const updateMode = (width: number) => {
      const nextMode = getTableContainerMode(width)
      setMode((prev) => (prev === nextMode ? prev : nextMode))
    }

    updateMode(el.clientWidth)

    if (typeof ResizeObserver === 'undefined') return
    const observer = new ResizeObserver((entries) => {
      const entry = entries.at(0)
      updateMode(entry ? entry.contentRect.width : el.clientWidth)
    })
    observer.observe(el)
    return () => observer.disconnect()
  }, [])

  return (
    <TableContainerContext.Provider value={mode}>
      <div
        ref={containerRef}
        data-slot="table-container"
        data-container-mode={mode}
        className="@container/table relative isolate w-full overflow-x-auto"
      >
        <table
          data-slot="table"
          className={cn(
            'w-full caption-bottom border-separate border-spacing-0 text-sm',
            className,
          )}
          {...props}
        />
      </div>
    </TableContainerContext.Provider>
  )
}

function TableHeader({ className, ...props }: React.ComponentProps<'thead'>) {
  return (
    <thead
      data-slot="table-header"
      className={cn(
        '[&_th]:border-b [&_th]:border-border bg-surface-subtle/75',
        className,
      )}
      {...props}
    />
  )
}

function TableBody({ className, ...props }: React.ComponentProps<'tbody'>) {
  return (
    <tbody
      data-slot="table-body"
      className={cn('[&_tr:last-child>td]:border-b-0', className)}
      {...props}
    />
  )
}

function TableFooter({ className, ...props }: React.ComponentProps<'tfoot'>) {
  return (
    <tfoot
      data-slot="table-footer"
      className={cn(
        'border-t bg-muted/50 font-medium [&>tr]:last:border-b-0',
        className,
      )}
      {...props}
    />
  )
}

function TableRow({ className, ...props }: React.ComponentProps<'tr'>) {
  return (
    <tr
      data-slot="table-row"
      className={cn(
        'transition-[background-color] duration-100 hover:bg-muted/45 data-[state=selected]:bg-muted [&>td]:border-b [&>td]:border-border/80',
        className,
      )}
      {...props}
    />
  )
}

function TableHead({ className, ...props }: React.ComponentProps<'th'>) {
  return (
    <th
      data-slot="table-head"
      className={cn(
        'h-12 px-4 text-start align-middle text-xs font-semibold uppercase tracking-wider text-muted-foreground whitespace-nowrap [&:has([role=checkbox])]:pe-0',
        className,
      )}
      {...props}
    />
  )
}

function TableCell({ className, ...props }: React.ComponentProps<'td'>) {
  return (
    <td
      data-slot="table-cell"
      className={cn(
        'px-4 py-3.5 align-middle text-sm [&:has([role=checkbox])]:pe-0',
        className,
      )}
      {...props}
    />
  )
}

function TableCaption({
  className,
  ...props
}: React.ComponentProps<'caption'>) {
  return (
    <caption
      data-slot="table-caption"
      className={cn('mt-4 text-sm text-muted-foreground', className)}
      {...props}
    />
  )
}

export {
  Table,
  TableHeader,
  TableBody,
  TableFooter,
  TableHead,
  TableRow,
  TableCell,
  TableCaption,
  useTableContainerMode,
}
