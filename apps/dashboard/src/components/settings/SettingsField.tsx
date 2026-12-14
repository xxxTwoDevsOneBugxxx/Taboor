import type * as React from 'react'
import { Label } from '#/components/ui/label'
import { cn } from '@/lib/utils'

interface SettingsFieldProps {
  label: string
  htmlFor?: string
  description?: string
  error?: string | null
  required?: boolean
  layout?: 'vertical' | 'horizontal'
  children: React.ReactNode
  className?: string
}

export function SettingsField({
  label,
  htmlFor,
  description,
  error,
  required = false,
  layout = 'vertical',
  children,
  className,
}: SettingsFieldProps) {
  if (layout === 'horizontal') {
    return (
      <div
        className={cn(
          'flex items-start justify-between gap-4 rounded-xl border border-border/70 bg-background/60 px-4 py-3.5',
          error && 'border-destructive/60',
          className,
        )}
      >
        <div className="min-w-0 space-y-1">
          <Label
            htmlFor={htmlFor}
            className="text-sm font-medium text-foreground cursor-pointer"
          >
            {label}
            {required ? <span className="ms-1 text-destructive">*</span> : null}
          </Label>
          {description ? (
            <p className="text-xs leading-relaxed text-muted-foreground">
              {description}
            </p>
          ) : null}
          {error ? (
            <p className="text-xs font-medium text-destructive">{error}</p>
          ) : null}
        </div>
        <div className="shrink-0 pt-0.5">{children}</div>
      </div>
    )
  }

  return (
    <div className={cn('space-y-1.5', className)}>
      <Label htmlFor={htmlFor} className="text-sm font-medium text-foreground">
        {label}
        {required ? <span className="ms-1 text-destructive">*</span> : null}
      </Label>
      {children}
      {description && !error ? (
        <p className="text-xs leading-relaxed text-muted-foreground">
          {description}
        </p>
      ) : null}
      {error ? (
        <p className="text-xs font-medium text-destructive">{error}</p>
      ) : null}
    </div>
  )
}
