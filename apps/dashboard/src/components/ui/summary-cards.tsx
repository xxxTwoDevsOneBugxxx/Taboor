import type * as React from 'react'
import { useTranslation } from 'react-i18next'
import { cn } from '@/lib/utils'
import { Card, CardContent } from '#/components/ui/card'
import { Skeleton } from '#/components/ui/skeleton'

export type SummaryCardTone = 'primary' | 'success' | 'warning' | 'destructive' | 'muted'

export interface SummaryCardItem<TKey extends string = string> {
  key: TKey
  label: string
  value: number | string | undefined
  description?: string
  dir?: 'ltr' | 'rtl'
  icon: React.ComponentType<{ className?: string }>
  tone: SummaryCardTone
}

interface SummaryCardsProps<TKey extends string = string> {
  items: readonly SummaryCardItem<TKey>[]
  selectedKey?: TKey | null
  onSelect?: (key: TKey) => void
  isLoading: boolean
  isError?: boolean
  errorText?: string
  containerClassName?: string
  gridClassName?: string
}

const TONE_STYLES: Record<
  SummaryCardTone,
  { iconClass: string; selectedClass: string }
> = {
  primary: {
    iconClass: 'bg-primary/10 text-primary',
    selectedClass: 'border-primary/45 bg-primary/[0.035]',
  },
  success: {
    iconClass: 'bg-success/15 text-success-foreground',
    selectedClass: 'border-success/45 bg-success/[0.04]',
  },
  warning: {
    iconClass: 'bg-warning/15 text-warning-foreground',
    selectedClass: 'border-warning/45 bg-warning/[0.04]',
  },
  destructive: {
    iconClass: 'bg-destructive/12 text-destructive',
    selectedClass: 'border-destructive/45 bg-destructive/[0.035]',
  },
  muted: {
    iconClass: 'bg-muted text-muted-foreground',
    selectedClass: 'border-foreground/25 bg-muted/40',
  },
}

export function SummaryCards<TKey extends string = string>({
  items,
  selectedKey,
  onSelect,
  isLoading,
  isError,
  errorText,
  containerClassName,
  gridClassName,
}: SummaryCardsProps<TKey>) {
  const { i18n } = useTranslation()
  const locale = i18n.language.startsWith('ar') ? 'ar-EG' : 'en-US'

  return (
    <div className={cn('space-y-2', containerClassName)}>
      <div
        className={cn(
          'grid gap-3',
          gridClassName ?? 'grid-cols-1 sm:grid-cols-2 xl:grid-cols-4',
        )}
      >
        {items.map((item) => {
          const Icon = item.icon
          const isSelected = selectedKey != null && selectedKey === item.key
          const toneStyle = TONE_STYLES[item.tone]
          const isInteractive = typeof onSelect === 'function'

          const card = (
            <Card
              className={cn(
                'h-full min-h-[104px] justify-center gap-0 transition-colors duration-150',
                isInteractive && 'group-hover:border-primary/35 group-hover:bg-muted/25',
                isSelected && toneStyle.selectedClass,
              )}
            >
              <CardContent className="flex items-center justify-between gap-3 px-5 py-4">
                <div className="min-w-0 space-y-1">
                  <p className="truncate text-xs font-medium text-muted-foreground">
                    {item.label}
                  </p>
                  {isLoading ? (
                    <Skeleton className="h-8 w-16" />
                  ) : isError || item.value === undefined ? (
                    <span className="block text-3xl leading-none font-bold tracking-tight text-muted-foreground">
                      —
                    </span>
                  ) : (
                    <>
                      <p
                        dir={item.dir}
                        className={cn(
                          'leading-tight font-bold tracking-tight text-foreground tabular-nums',
                          typeof item.value === 'string' ? 'text-2xl' : 'text-3xl',
                        )}
                      >
                        {typeof item.value === 'number'
                          ? item.value.toLocaleString(locale)
                          : item.value}
                      </p>
                      {item.description && (
                        <p className="truncate text-xs text-muted-foreground">
                          {item.description}
                        </p>
                      )}
                    </>
                  )}
                </div>

                <div
                  className={cn(
                    'flex size-10 shrink-0 items-center justify-center rounded-lg',
                    toneStyle.iconClass,
                  )}
                >
                  <Icon className="size-5" aria-hidden="true" />
                </div>
              </CardContent>
            </Card>
          )

          if (isInteractive) {
            return (
              <button
                key={item.key}
                type="button"
                aria-pressed={isSelected}
                onClick={() => onSelect(item.key)}
                className="group h-full w-full rounded-xl text-start focus-visible:ring-3 focus-visible:ring-ring/45 focus-visible:outline-none"
              >
                {card}
              </button>
            )
          }

          return (
            <div key={item.key} className="h-full w-full rounded-xl text-start">
              {card}
            </div>
          )
        })}
      </div>

      {isError && errorText && <p className="text-xs text-destructive">{errorText}</p>}
    </div>
  )
}
