import type * as React from 'react'
import { cn } from '@/lib/utils'

interface SettingsSectionProps {
  title: string
  description?: string
  icon?: React.ComponentType<{ className?: string }>
  actions?: React.ReactNode
  children: React.ReactNode
  width?: 'form' | 'wide'
  className?: string
  bodyClassName?: string
}

export function SettingsSection({
  title,
  description,
  icon: Icon,
  actions,
  children,
  width = 'wide',
  className,
  bodyClassName,
}: SettingsSectionProps) {
  return (
    <section className={cn('w-full space-y-5', width === 'form' && 'w-full', className)}>
      <div className="flex flex-wrap items-start justify-between gap-4">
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

      <div
        className={cn(
          'rounded-xl border border-border/80 bg-card px-5 py-5',
          bodyClassName,
        )}
      >
        {children}
      </div>
    </section>
  )
}
