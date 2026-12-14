import type * as React from 'react'
import { Label } from '#/components/ui/label'
import { cn } from '@/lib/utils'

interface SettingsRowProps {
  title: string
  htmlFor?: string
  description?: string
  icon?: React.ComponentType<{ className?: string }>
  error?: string | null
  required?: boolean
  children: React.ReactNode
  className?: string
}

export function SettingsRow({
  title,
  htmlFor,
  description,
  icon: Icon,
  error,
  required = false,
  children,
  className,
}: SettingsRowProps) {
  return (
    <div
      className={cn(
        'flex flex-col gap-3 px-5 py-4 md:flex-row md:items-center md:justify-between md:gap-6',
        error && 'bg-destructive/[0.03]',
        className,
      )}
    >
      <div className="flex min-w-0 flex-1 items-start gap-3">
        {Icon ? (
          <Icon className="mt-0.5 size-4 shrink-0 text-muted-foreground" />
        ) : null}
        <div className="min-w-0 space-y-1">
          <Label
            htmlFor={htmlFor}
            className="text-[15px] font-medium text-foreground cursor-pointer leading-snug"
          >
            {title}
            {required ? <span className="ms-1 text-destructive">*</span> : null}
          </Label>
          {description ? (
            <p className="text-[13px] leading-relaxed text-foreground/70">
              {description}
            </p>
          ) : null}
          {error ? (
            <p className="text-xs font-medium text-destructive">{error}</p>
          ) : null}
        </div>
      </div>

      <div className="shrink-0 md:flex md:items-center md:justify-end">
        {children}
      </div>
    </div>
  )
}
