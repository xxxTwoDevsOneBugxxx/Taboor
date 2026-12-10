import {
  AlertTriangleIcon,
  BanIcon,
  CheckCircle2Icon,
  ClockIcon,
  CreditCardIcon,
  SparklesIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { SummaryCards } from '#/components/ui/summary-cards'
import type { SummaryCardItem } from '#/components/ui/summary-cards'
import type { PlatformSubscriptionsSummary } from '../types/subscription-types'

export type SubscriptionSummaryFilterKey =
  | 'total'
  | 'active'
  | 'trialing'
  | 'expiringSoon'
  | 'expired'
  | 'canceled'

interface SubscriptionsSummaryCardsProps {
  summary: PlatformSubscriptionsSummary | undefined
  selectedKey: SubscriptionSummaryFilterKey
  onSelect: (key: SubscriptionSummaryFilterKey) => void
  isLoading: boolean
  isError: boolean
}

export function SubscriptionsSummaryCards({
  summary,
  selectedKey,
  onSelect,
  isLoading,
  isError,
}: SubscriptionsSummaryCardsProps) {
  const { t } = useTranslation('subscriptions')

  const items: SummaryCardItem<SubscriptionSummaryFilterKey>[] = [
    {
      key: 'total',
      label: t('summary.total'),
      value: summary?.totalSubscriptions ?? 0,
      icon: CreditCardIcon,
      tone: 'primary',
    },
    {
      key: 'active',
      label: t('summary.active'),
      value: summary?.activeCount ?? 0,
      icon: CheckCircle2Icon,
      tone: 'success',
    },
    {
      key: 'trialing',
      label: t('summary.trialing'),
      value: summary?.trialingCount ?? 0,
      icon: SparklesIcon,
      tone: 'primary',
    },
    {
      key: 'expiringSoon',
      label: t('summary.expiringSoon'),
      value: summary?.expiringSoonCount ?? 0,
      icon: ClockIcon,
      tone: 'warning',
    },
    {
      key: 'expired',
      label: t('summary.expired'),
      value: summary?.expiredCount ?? 0,
      icon: AlertTriangleIcon,
      tone: 'destructive',
    },
    {
      key: 'canceled',
      label: t('summary.canceled'),
      value: summary?.canceledCount ?? 0,
      icon: BanIcon,
      tone: 'muted',
    },
  ]

  return (
    <SummaryCards
      items={items}
      selectedKey={selectedKey}
      onSelect={onSelect}
      isLoading={isLoading}
      isError={isError}
      errorText={t('states.loadError')}
      containerClassName="@container/summary"
      gridClassName="grid-cols-1 @[480px]/summary:grid-cols-2 @[900px]/summary:grid-cols-3 @[1500px]/summary:grid-cols-6"
    />
  )
}
