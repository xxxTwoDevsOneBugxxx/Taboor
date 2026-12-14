import type * as React from 'react'
import { cn } from '@/lib/utils'

interface SettingsPageHeaderProps {
  title: string
  description?: string
  icon?: React.ComponentType<{ className?: string }>
  actions?: React.ReactNode
  className?: string
}

export function SettingsPageHeader({
  title,
  description,
  icon: Icon,
  actions,
  className,
}: SettingsPageHeaderProps) {
  return (
    <div
      className={cn(
        'flex flex-wrap items-start justify-between gap-4 pb-1',
        className,
      )}
    >
      <div className="flex min-w-0 items-start gap-3.5">
        {Icon ? (
          <div className="flex size-11 shrink-0 items-center justify-center rounded-xl border border-primary/20 bg-primary/8 text-primary">
            <Icon className="size-5" />
          </div>
        ) : null}
        <div className="min-w-0 space-y-1">
          <h2 className="text-2xl font-bold tracking-tight text-foreground leading-tight">
            {title}
          </h2>
          {description ? (
            <p className="text-sm leading-relaxed text-foreground/70">
              {description}
            </p>
          ) : null}
        </div>
      </div>

      {actions ? (
        <div className="flex shrink-0 flex-wrap items-center gap-2">
          {actions}
        </div>
      ) : null}
    </div>
  )
}
