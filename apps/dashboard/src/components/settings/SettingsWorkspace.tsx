import type * as React from 'react'
import { cn } from '@/lib/utils'

interface SettingsWorkspaceProps {
  navigation: React.ReactNode
  mobileNavigation?: React.ReactNode
  contextPanel?: React.ReactNode
  footer?: React.ReactNode
  children: React.ReactNode
  className?: string
  contentClassName?: string
}

const THIN_SCROLLBAR =
  '[scrollbar-width:thin] [scrollbar-color:rgba(15,23,42,0.18)_transparent] [&::-webkit-scrollbar]:w-1.5 [&::-webkit-scrollbar-track]:bg-transparent [&::-webkit-scrollbar-thumb]:rounded-full [&::-webkit-scrollbar-thumb]:bg-border hover:[&::-webkit-scrollbar-thumb]:bg-foreground/25'

export function SettingsWorkspace({
  navigation,
  mobileNavigation,
  contextPanel,
  footer,
  children,
  className,
  contentClassName,
}: SettingsWorkspaceProps) {
  return (
    <div className={cn('flex w-full min-h-0 flex-col', className)}>
      {mobileNavigation ? (
        <div className="mb-4 shrink-0 lg:hidden">{mobileNavigation}</div>
      ) : null}

      <div className="flex min-h-0 flex-1 flex-col gap-6 lg:flex-row lg:items-stretch">
        <aside
          aria-label="Settings navigation"
          className={cn(
            'hidden w-[272px] shrink-0 lg:block lg:h-full lg:overflow-y-auto',
            THIN_SCROLLBAR,
          )}
        >
          <div className="rounded-xl border border-border/80 bg-card p-2.5">
            {navigation}
          </div>
        </aside>

        <div
          className={cn(
            'min-w-0 flex-1 min-h-0 flex flex-col gap-6 lg:h-full lg:overflow-y-auto lg:pe-2 2xl:flex-row 2xl:items-stretch 2xl:overflow-hidden 2xl:pe-0',
            THIN_SCROLLBAR,
          )}
        >
          <div className="min-w-0 shrink-0 flex flex-col 2xl:min-h-0 2xl:flex-1">
            <div
              className={cn(
                'min-w-0 space-y-5 2xl:flex-1 2xl:h-full 2xl:overflow-y-auto 2xl:pe-2',
                THIN_SCROLLBAR,
                contentClassName,
              )}
            >
              {children}
            </div>
            {footer ? (
              <div className="sticky bottom-3 z-20 shrink-0 pt-3 2xl:static 2xl:pt-3">
                {footer}
              </div>
            ) : null}
          </div>

          {contextPanel ? (
            <aside
              aria-label="Contextual settings summary"
              className={cn(
                'w-full shrink-0 space-y-4 2xl:w-[304px] 2xl:h-full 2xl:overflow-y-auto',
                THIN_SCROLLBAR,
              )}
            >
              {contextPanel}
            </aside>
          ) : null}
        </div>
      </div>
    </div>
  )
}
