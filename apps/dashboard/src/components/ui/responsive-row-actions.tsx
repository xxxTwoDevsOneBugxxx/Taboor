import * as React from 'react'
import { MoreHorizontalIcon } from 'lucide-react'
import { cn } from '@/lib/utils'
import { Button } from '#/components/ui/button'
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '#/components/ui/dropdown-menu'
import { useTableContainerMode } from '#/components/ui/table'
import type { TableContainerMode } from '#/components/ui/table'
import {
  Tooltip,
  TooltipContent,
  TooltipTrigger,
} from '#/components/ui/tooltip'

export interface RowActionItem {
  id: string
  label: string
  icon: React.ComponentType<{ className?: string }>
  onSelect: () => void
  visible?: boolean
  disabled?: boolean
  disabledReason?: string
  variant?: 'default' | 'destructive'
  priority?: number
  separatorBefore?: boolean
}

export interface ResponsiveRowActionsProps {
  actions: RowActionItem[]
  menuLabel: string
  intermediateCount?: number
  mode?: TableContainerMode
  className?: string
}

function ActionIconButton({ action }: { action: RowActionItem }) {
  const Icon = action.icon
  const isDestructive = action.variant === 'destructive'
  const tooltipText =
    action.disabled && action.disabledReason
      ? action.disabledReason
      : action.label

  const buttonNode = (
    <Button
      type="button"
      variant={isDestructive ? 'destructive' : 'outline'}
      size="icon"
      className={cn(
        'size-9 rounded-lg',
        !isDestructive &&
          'border-border/85 bg-card text-foreground/85 hover:border-primary/40 hover:bg-primary/8 hover:text-primary',
      )}
      aria-label={action.label}
      disabled={action.disabled}
      onClick={() => {
        if (!action.disabled) {
          action.onSelect()
        }
      }}
    >
      <Icon className="size-4" />
    </Button>
  )

  return (
    <Tooltip>
      {action.disabled ? (
        <TooltipTrigger
          render={
            <span
              tabIndex={0}
              aria-label={
                action.disabledReason
                  ? `${action.label}: ${action.disabledReason}`
                  : action.label
              }
              className="inline-flex cursor-not-allowed rounded-lg outline-none focus-visible:ring-3 focus-visible:ring-ring/35"
            />
          }
        >
          {buttonNode}
        </TooltipTrigger>
      ) : (
        <TooltipTrigger render={buttonNode} />
      )}
      <TooltipContent
        side="top"
        className="max-w-64 text-balance"
      >
        {tooltipText}
      </TooltipContent>
    </Tooltip>
  )
}

function ActionDropdownItem({
  action,
  showSeparator,
}: {
  action: RowActionItem
  showSeparator: boolean
}) {
  const Icon = action.icon

  const item = (
    <DropdownMenuItem
      variant={action.variant}
      disabled={action.disabled}
      onClick={() => {
        if (!action.disabled) {
          action.onSelect()
        }
      }}
    >
      <Icon />
      <span>{action.label}</span>
    </DropdownMenuItem>
  )

  return (
    <React.Fragment>
      {showSeparator && <DropdownMenuSeparator />}
      {action.disabled && action.disabledReason ? (
        <Tooltip>
          <TooltipTrigger
            render={
              <span
                tabIndex={0}
                className="block w-full cursor-not-allowed outline-none"
              />
            }
          >
            {item}
          </TooltipTrigger>
          <TooltipContent side="inline-start" className="max-w-64 text-balance">
            {action.disabledReason}
          </TooltipContent>
        </Tooltip>
      ) : (
        item
      )}
    </React.Fragment>
  )
}

export function ResponsiveRowActions({
  actions,
  menuLabel,
  intermediateCount = 3,
  mode: modeOverride,
  className,
}: ResponsiveRowActionsProps) {
  const containerMode = useTableContainerMode()
  const activeMode = modeOverride ?? containerMode

  const visibleActions = React.useMemo(() => {
    return actions
      .filter((action) => action.visible !== false)
      .map((action, index) => ({ action, index }))
      .sort((a, b) => {
        const priorityA = a.action.priority ?? a.index
        const priorityB = b.action.priority ?? b.index
        if (priorityA !== priorityB) return priorityA - priorityB
        return a.index - b.index
      })
      .map(({ action }) => action)
  }, [actions])

  if (visibleActions.length === 0) {
    return null
  }

  const inlineActions =
    activeMode === 'expanded'
      ? visibleActions
      : activeMode === 'intermediate'
        ? visibleActions.slice(0, intermediateCount)
        : []

  const dropdownActions =
    activeMode === 'expanded'
      ? []
      : activeMode === 'intermediate'
        ? visibleActions.slice(intermediateCount)
        : visibleActions

  return (
    <div
      data-slot="responsive-row-actions"
      data-mode={activeMode}
      className={cn(
        'inline-flex flex-nowrap items-center justify-end gap-1.5 whitespace-nowrap',
        className,
      )}
    >
      {inlineActions.map((action) => (
        <ActionIconButton key={action.id} action={action} />
      ))}

      {dropdownActions.length > 0 && (
        <DropdownMenu>
          <Tooltip>
            <TooltipTrigger
              render={
                <DropdownMenuTrigger
                  render={
                    <Button
                      type="button"
                      variant="outline"
                      size="icon"
                      className="size-9 rounded-lg border-border/85 bg-card text-foreground/85 hover:border-primary/40 hover:bg-primary/8 hover:text-primary"
                      aria-label={menuLabel}
                    />
                  }
                >
                  <MoreHorizontalIcon className="size-4" />
                </DropdownMenuTrigger>
              }
            />
            <TooltipContent side="top">{menuLabel}</TooltipContent>
          </Tooltip>
          <DropdownMenuContent align="end" className="w-52">
            {dropdownActions.map((action, idx) => (
              <ActionDropdownItem
                key={action.id}
                action={action}
                showSeparator={idx > 0 && Boolean(action.separatorBefore)}
              />
            ))}
          </DropdownMenuContent>
        </DropdownMenu>
      )}
    </div>
  )
}
