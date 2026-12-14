import type * as React from 'react'
import { cn } from '@/lib/utils'

interface SettingsGroupProps {
  title?: string
  description?: string
  actions?: React.ReactNode
  children: React.ReactNode
  divided?: boolean
  className?: string
  bodyClassName?: string
}

export function SettingsGroup({
  title,
  description,
  actions,
  children,
  divided = true,
  className,
  bodyClassName,
}: SettingsGroupProps) {
  return (
    <section
      className={cn(
        'rounded-xl border border-border/80 bg-card overflow-hidden',
        className,
      )}
    >
      {title || description || actions ? (
        <div className="flex flex-wrap items-start justify-between gap-3 border-b border-border/70 px-5 py-4">
          <div className="min-w-0 space-y-0.5">
            {title ? (
              <h3 className="text-[17px] font-semibold tracking-tight text-foreground">
                {title}
              </h3>
            ) : null}
            {description ? (
              <p className="text-[13px] leading-relaxed text-foreground/70">
                {description}
              </p>
            ) : null}
          </div>
          {actions ? (
            <div className="flex shrink-0 items-center gap-2">{actions}</div>
          ) : null}
        </div>
      ) : null}

      <div
        className={cn(
          divided && 'divide-y divide-border/60',
          bodyClassName,
        )}
      >
        {children}
      </div>
    </section>
  )
}
