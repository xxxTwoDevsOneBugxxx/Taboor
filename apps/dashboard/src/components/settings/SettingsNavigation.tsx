import type * as React from 'react'
import { ChevronDown, Menu } from 'lucide-react'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import {
  Sheet,
  SheetContent,
  SheetHeader,
  SheetTitle,
  SheetTrigger,
} from '#/components/ui/sheet'
import { cn } from '@/lib/utils'

export interface SettingsNavItem<TId extends string = string> {
  id: TId
  label: string
  description?: string
  icon?: React.ComponentType<{ className?: string }>
  badge?: string | number
  disabled?: boolean
}

export interface SettingsNavGroup<TId extends string = string> {
  id: string
  label: string
  items: SettingsNavItem<TId>[]
}

interface SettingsNavigationProps<TId extends string = string> {
  groups: SettingsNavGroup<TId>[]
  activeId: TId
  onSelect: (id: TId) => void
  dirtySectionIds?: ReadonlySet<TId>
  className?: string
}

export function SettingsNavigation<TId extends string = string>({
  groups,
  activeId,
  onSelect,
  dirtySectionIds,
  className,
}: SettingsNavigationProps<TId>) {
  return (
    <nav className={cn('space-y-4', className)} aria-label="Settings sections">
      {groups.map((group) => {
        if (group.items.length === 0) return null
        return (
          <div key={group.id} className="space-y-1">
            <div className="px-2.5 pb-1 text-[11px] font-semibold uppercase tracking-wider text-muted-foreground">
              {group.label}
            </div>
            <div className="space-y-0.5">
              {group.items.map((item) => {
                const Icon = item.icon
                const isActive = item.id === activeId
                const isDirty = dirtySectionIds?.has(item.id)
                return (
                  <button
                    key={item.id}
                    type="button"
                    disabled={item.disabled}
                    onClick={() => onSelect(item.id)}
                    aria-current={isActive ? 'page' : undefined}
                    className={cn(
                      'group flex w-full items-center gap-2.5 rounded-xl px-2.5 py-2 text-start text-sm transition-colors',
                      'focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring/40',
                      isActive
                        ? 'bg-primary/10 font-semibold text-primary'
                        : 'font-medium text-foreground/80 hover:bg-muted/70 hover:text-foreground',
                      item.disabled && 'pointer-events-none opacity-50',
                    )}
                  >
                    {Icon ? (
                      <Icon
                        className={cn(
                          'size-4 shrink-0 transition-colors',
                          isActive
                            ? 'text-primary'
                            : 'text-muted-foreground group-hover:text-foreground',
                        )}
                      />
                    ) : null}
                    <span className="min-w-0 flex-1 truncate">{item.label}</span>
                    {isDirty ? (
                      <span
                        className="size-2 shrink-0 rounded-full bg-amber-500"
                        aria-label="Unsaved changes"
                      />
                    ) : null}
                    {item.badge !== undefined ? (
                      <Badge
                        variant={isActive ? 'default' : 'secondary'}
                        className="h-5 px-1.5 text-[11px] font-medium"
                      >
                        {item.badge}
                      </Badge>
                    ) : null}
                  </button>
                )
              })}
            </div>
          </div>
        )
      })}
    </nav>
  )
}

interface SettingsMobileNavigationProps<TId extends string = string> {
  groups: SettingsNavGroup<TId>[]
  activeId: TId
  onSelect: (id: TId) => void
  dirtySectionIds?: ReadonlySet<TId>
  title: string
  open: boolean
  onOpenChange: (open: boolean) => void
  side?: 'left' | 'right'
}

export function SettingsMobileNavigation<TId extends string = string>({
  groups,
  activeId,
  onSelect,
  dirtySectionIds,
  title,
  open,
  onOpenChange,
  side = 'left',
}: SettingsMobileNavigationProps<TId>) {
  const activeItem = groups
    .flatMap((g) => g.items)
    .find((item) => item.id === activeId)
  const ActiveIcon = activeItem?.icon

  return (
    <Sheet open={open} onOpenChange={onOpenChange}>
      <SheetTrigger
        render={
          <Button
            type="button"
            variant="outline"
            className="w-full justify-between rounded-xl bg-card px-3.5 py-2.5 h-auto"
          />
        }
      >
        <span className="flex min-w-0 items-center gap-2.5">
          <Menu className="size-4 shrink-0 text-muted-foreground" />
          {ActiveIcon ? (
            <ActiveIcon className="size-4 shrink-0 text-primary" />
          ) : null}
          <span className="truncate font-medium text-foreground">
            {activeItem?.label ?? title}
          </span>
        </span>
        <ChevronDown className="size-4 shrink-0 text-muted-foreground" />
      </SheetTrigger>
      <SheetContent side={side} className="w-[300px] p-4">
        <SheetHeader className="pb-3 border-b border-border/70">
          <SheetTitle className="text-base">{title}</SheetTitle>
        </SheetHeader>
        <div className="mt-4 overflow-y-auto">
          <SettingsNavigation
            groups={groups}
            activeId={activeId}
            dirtySectionIds={dirtySectionIds}
            onSelect={(id) => {
              onSelect(id)
              onOpenChange(false)
            }}
          />
        </div>
      </SheetContent>
    </Sheet>
  )
}
