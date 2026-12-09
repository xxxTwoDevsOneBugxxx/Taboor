import {
  Building2Icon,
  CheckCircle2Icon,
  ClockIcon,
  PauseCircleIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { SummaryCards } from '#/components/ui/summary-cards'
import type { SummaryCardItem } from '#/components/ui/summary-cards'
import type { TenantSummary } from '../types/tenant-types'

export type TenantSummaryCardKey = 'total' | 'active' | 'pending' | 'suspended'

interface TenantsSummaryCardsProps {
  data?: TenantSummary
  isLoading: boolean
  isError: boolean
  selectedCard: TenantSummaryCardKey | null
  onSelectCard: (card: TenantSummaryCardKey) => void
}

export function TenantsSummaryCards({
  data,
  isLoading,
  isError,
  selectedCard,
  onSelectCard,
}: TenantsSummaryCardsProps) {
  const { t } = useTranslation('tenants')

  const items: readonly SummaryCardItem<TenantSummaryCardKey>[] = [
    {
      key: 'total',
      label: t('summary.total'),
      value: data?.totalCompanies,
      icon: Building2Icon,
      tone: 'primary',
    },
    {
      key: 'active',
      label: t('summary.active'),
      value: data?.activeCompanies,
      icon: CheckCircle2Icon,
      tone: 'success',
    },
    {
      key: 'pending',
      label: t('summary.pending'),
      value: data?.pendingCompanies,
      icon: ClockIcon,
      tone: 'warning',
    },
    {
      key: 'suspended',
      label: t('summary.suspended'),
      value: data?.suspendedCompanies,
      icon: PauseCircleIcon,
      tone: 'destructive',
    },
  ]

  return (
    <SummaryCards
      items={items}
      selectedKey={selectedCard}
      onSelect={onSelectCard}
      isLoading={isLoading}
      isError={isError}
      errorText={t('states.errorTitle')}
    />
  )
}
