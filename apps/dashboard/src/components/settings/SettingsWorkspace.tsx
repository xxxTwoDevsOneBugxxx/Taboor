import type * as React from 'react'
import { cn } from '@/lib/utils'

interface SettingsWorkspaceProps {
  navigation: React.ReactNode
  mobileNavigation?: React.ReactNode
  contextPanel?: React.ReactNode
  children: React.ReactNode
  className?: string
  contentClassName?: string
}

export function SettingsWorkspace({
  navigation,
  mobileNavigation,
  contextPanel,
  children,
  className,
  contentClassName,
}: SettingsWorkspaceProps) {
  return (
    <div className={cn('w-full', className)}>
      {mobileNavigation ? (
        <div className="mb-4 lg:hidden">{mobileNavigation}</div>
      ) : null}

      <div className="flex flex-col gap-6 lg:flex-row lg:items-start">
        <aside
          aria-label="Settings navigation"
          className="hidden w-[264px] shrink-0 lg:block lg:sticky lg:top-4 lg:max-h-[calc(100dvh-2rem)] lg:overflow-y-auto"
        >
          <div className="rounded-xl border border-border/80 bg-card p-3">
            {navigation}
          </div>
        </aside>

        <div className="min-w-0 flex-1 flex flex-col gap-6 2xl:flex-row 2xl:items-start">
          <main className={cn('min-w-0 flex-1 space-y-5', contentClassName)}>
            {children}
          </main>

          {contextPanel ? (
            <aside
              aria-label="Contextual settings summary"
              className="w-full shrink-0 space-y-4 2xl:w-[304px] 2xl:sticky 2xl:top-4"
            >
              {contextPanel}
            </aside>
          ) : null}
        </div>
      </div>
    </div>
  )
}
