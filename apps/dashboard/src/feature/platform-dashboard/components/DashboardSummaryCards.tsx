import type * as React from 'react'
import {
  Building2Icon,
  CreditCardIcon,
  FlaskConicalIcon,
  ReceiptTextIcon,
  TrendingUpIcon,
  WalletIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { cn } from '@/lib/utils'
import { Badge } from '#/components/ui/badge'
import { Card, CardContent } from '#/components/ui/card'
import { Skeleton } from '#/components/ui/skeleton'
import type {
  CurrencyMetricValueDto,
  DashboardWidgetEnvelope,
  PlatformDashboardSummaryDto,
} from '../platform-dashboard-types'

type CardTone = 'primary' | 'success' | 'warning' | 'destructive' | 'muted'

const TONE_ICON_STYLES: Record<CardTone, string> = {
  primary: 'bg-primary/10 text-primary',
  success: 'bg-success/15 text-success-foreground',
  warning: 'bg-warning/15 text-warning-foreground',
  destructive: 'bg-destructive/12 text-destructive',
  muted: 'bg-muted text-muted-foreground',
}

interface CardDescriptor {
  key: string
  label: string
  description: string
  scopeLabel: string
  icon: React.ComponentType<{ className?: string }>
  tone: CardTone
  kind: 'count' | 'currency'
  countEnvelope?: DashboardWidgetEnvelope<number> | null
  currencyEnvelope?: DashboardWidgetEnvelope<CurrencyMetricValueDto[]> | null
}

export interface DashboardSummaryCardsProps {
  summary: PlatformDashboardSummaryDto | undefined
  isLoading: boolean
}

function formatMoney(amount: number, currency: string, locale: string): string {
  const formatted = new Intl.NumberFormat(locale, {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  }).format(amount)
  return `${formatted} ${currency}`
}

export function DashboardSummaryCards({
  summary,
  isLoading,
}: DashboardSummaryCardsProps) {
  const { t, i18n } = useTranslation('platformDashboard')
  const locale = i18n.language.startsWith('ar') ? 'ar-EG' : 'en-US'

  const resolveReasonText = (reasonCode?: string | null): string | null => {
    if (!reasonCode) return null
    const key = `reasons.${reasonCode}`
    const translated = t(key, { defaultValue: '' })
    return translated || reasonCode
  }

  if (isLoading) {
    return (
      <div
        className="grid min-w-0 grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-3 2xl:grid-cols-4"
        aria-busy="true"
      >
        {Array.from({ length: 6 }).map((_, idx) => (
          <Card key={idx} className="min-h-[124px] justify-center gap-0">
            <CardContent className="flex items-start justify-between gap-3 px-5 py-4">
              <div className="min-w-0 flex-1 space-y-2">
                <Skeleton className="h-3.5 w-32 max-w-full" />
                <Skeleton className="h-8 w-24 max-w-full" />
                <Skeleton className="h-3 w-40 max-w-full" />
              </div>
              <Skeleton className="size-10 shrink-0 rounded-xl" />
            </CardContent>
          </Card>
        ))}
      </div>
    )
  }

  if (!summary) {
    return null
  }

  const allCards: CardDescriptor[] = [
    {
      key: 'activeTenants',
      label: t('cards.activeTenants.label'),
      description: t('cards.activeTenants.description'),
      scopeLabel: t('scope.now'),
      icon: Building2Icon,
      tone: 'primary',
      kind: 'count',
      countEnvelope: summary.activeTenants,
    },
    {
      key: 'activePaidSubscriptions',
      label: t('cards.activePaidSubscriptions.label'),
      description: t('cards.activePaidSubscriptions.description'),
      scopeLabel: t('scope.now'),
      icon: CreditCardIcon,
      tone: 'success',
      kind: 'count',
      countEnvelope: summary.activePaidSubscriptions,
    },
    {
      key: 'activeTrials',
      label: t('cards.activeTrials.label'),
      description: t('cards.activeTrials.description'),
      scopeLabel: t('scope.now'),
      icon: FlaskConicalIcon,
      tone: 'warning',
      kind: 'count',
      countEnvelope: summary.activeTrials,
    },
    {
      key: 'mrcv',
      label: t('cards.mrcv.label'),
      description: t('cards.mrcv.description'),
      scopeLabel: t('scope.now'),
      icon: TrendingUpIcon,
      tone: 'primary',
      kind: 'currency',
      currencyEnvelope: summary.monthlyRecurringContractedValue,
    },
    {
      key: 'netCollections',
      label: t('cards.netCollections.label'),
      description: t('cards.netCollections.description'),
      scopeLabel: t('scope.period'),
      icon: WalletIcon,
      tone: 'success',
      kind: 'currency',
      currencyEnvelope: summary.netCollections,
    },
    {
      key: 'outstandingBalance',
      label: t('cards.outstandingBalance.label'),
      description: t('cards.outstandingBalance.description'),
      scopeLabel: t('scope.now'),
      icon: ReceiptTextIcon,
      tone: 'destructive',
      kind: 'currency',
      currencyEnvelope: summary.outstandingBalance,
    },
  ]

  // Only render authorized cards (server omits unauthorized cards as null)
  const visibleCards = allCards.filter((card) =>
    card.kind === 'count'
      ? card.countEnvelope != null
      : card.currencyEnvelope != null,
  )

  if (visibleCards.length === 0) {
    return (
      <Card>
        <CardContent className="px-6 py-8 text-center">
          <p className="text-sm font-medium text-foreground">
            {t('noWidgetsTitle')}
          </p>
          <p className="mt-1 text-xs text-muted-foreground">
            {t('noWidgetsDescription')}
          </p>
        </CardContent>
      </Card>
    )
  }

  return (
    <div className="grid min-w-0 grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-3 2xl:grid-cols-4">
      {visibleCards.map((card) => {
        const Icon = card.icon
        const state =
          card.kind === 'count'
            ? card.countEnvelope!.state
            : card.currencyEnvelope!.state
        const reasonCode =
          card.kind === 'count'
            ? card.countEnvelope!.reasonCode
            : card.currencyEnvelope!.reasonCode
        const reasonText = resolveReasonText(reasonCode)

        return (
          <Card
            key={card.key}
            data-testid={`dashboard-card-${card.key}`}
            data-state={state}
            className="h-full min-h-[124px] min-w-0 justify-center gap-0 transition-colors duration-150"
          >
            <CardContent className="flex h-full items-start justify-between gap-3 px-5 py-4">
              <div className="flex min-w-0 flex-1 flex-col gap-1.5 text-start">
                <div className="flex flex-wrap items-center gap-1.5">
                  <p className="text-xs font-medium text-muted-foreground">
                    {card.label}
                  </p>
                  <Badge variant="outline" className="text-[10px] font-normal">
                    {card.scopeLabel}
                  </Badge>
                  {state === 'Stale' && (
                    <Badge
                      variant="outline"
                      className="border-amber-500/40 bg-amber-500/10 text-[10px] text-amber-700 dark:text-amber-400"
                    >
                      {t('states.stale')}
                    </Badge>
                  )}
                </div>

                {state === 'Unavailable' ? (
                  <div className="mt-1 space-y-1.5">
                    <Badge
                      variant="secondary"
                      className="text-xs font-semibold"
                    >
                      {t('states.unavailable')}
                    </Badge>
                    {reasonText && (
                      <p className="text-xs leading-relaxed text-muted-foreground">
                        {reasonText}
                      </p>
                    )}
                  </div>
                ) : state === 'Error' ? (
                  <div className="mt-1 space-y-1.5">
                    <Badge variant="destructive" className="text-xs">
                      {t('states.error')}
                    </Badge>
                    {reasonText && (
                      <p className="text-xs leading-relaxed text-muted-foreground">
                        {reasonText}
                      </p>
                    )}
                  </div>
                ) : card.kind === 'count' ? (
                  <>
                    <p className="text-start text-3xl leading-tight font-bold tracking-tight text-foreground">
                      <span dir="ltr" className="inline-block tabular-nums">
                        {(card.countEnvelope!.data ?? 0).toLocaleString(locale)}
                      </span>
                    </p>
                    <p className="text-start text-xs text-muted-foreground">
                      {card.description}
                    </p>
                  </>
                ) : (
                  <>
                    {card.currencyEnvelope!.data &&
                    card.currencyEnvelope!.data.length > 0 ? (
                      <div className="space-y-0.5 text-start">
                        {card.currencyEnvelope!.data.map((entry) => (
                          <p
                            key={entry.currency}
                            className="break-words text-start text-xl leading-tight font-bold tracking-tight text-foreground sm:text-2xl"
                          >
                            <span dir="ltr" className="inline-block tabular-nums">
                              {formatMoney(entry.amount, entry.currency, locale)}
                            </span>
                          </p>
                        ))}
                      </div>
                    ) : (
                      <p className="text-start text-sm font-medium text-muted-foreground">
                        {t('states.empty')}
                      </p>
                    )}
                    <p className="text-start text-xs text-muted-foreground">
                      {card.description}
                    </p>
                  </>
                )}
              </div>

              <div
                className={cn(
                  'flex size-10 shrink-0 items-center justify-center rounded-xl',
                  TONE_ICON_STYLES[card.tone],
                )}
                aria-hidden="true"
              >
                <Icon className="size-5" />
              </div>
            </CardContent>
          </Card>
        )
      })}
    </div>
  )
}
