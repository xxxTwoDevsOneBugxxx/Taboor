import {
  CheckCircle2Icon,
  LayersIcon,
  PauseCircleIcon,
  UsersIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import {
  SummaryCards
  
} from '#/components/ui/summary-cards'
import type {SummaryCardItem} from '#/components/ui/summary-cards';
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import { usePlansSummary } from '../hooks/use-plans'

export type PlansStatusFilter = 'all' | 'active' | 'inactive'

interface PlansSummaryCardsProps {
  selectedStatus: PlansStatusFilter
  onSelectStatus: (status: PlansStatusFilter) => void
}

export function PlansSummaryCards({
  selectedStatus,
  onSelectStatus,
}: PlansSummaryCardsProps) {
  const { t } = useTranslation('plans')
  const canViewSubscribers = useHasPlatformPermission(
    'Platform.Plans.ViewSubscribers',
  )
  const { data, isLoading, isError } = usePlansSummary()

  type PlanSummaryKey = PlansStatusFilter | 'subscribers'

  const items: SummaryCardItem<PlanSummaryKey>[] = [
    {
      key: 'all',
      label: t('summary.totalPlans'),
      value: data?.totalPlans ?? 0,
      icon: LayersIcon,
      tone: 'primary',
    },
    {
      key: 'active',
      label: t('summary.activePlans'),
      value: data?.activePlans ?? 0,
      icon: CheckCircle2Icon,
      tone: 'success',
    },
    {
      key: 'inactive',
      label: t('summary.inactivePlans'),
      value: data?.inactivePlans ?? 0,
      icon: PauseCircleIcon,
      tone: 'muted',
    },
  ]

  if (canViewSubscribers) {
    items.push({
      key: 'subscribers',
      label: t('summary.activeSubscribers'),
      value: data?.activeSubscribers ?? 0,
      icon: UsersIcon,
      tone: 'primary',
    })
  }

  return (
    <SummaryCards<PlanSummaryKey>
      items={items}
      selectedKey={selectedStatus}
      onSelect={(key) => {
        if (key !== 'subscribers') {
          onSelectStatus(key)
        }
      }}
      isLoading={isLoading}
      isError={isError}
      errorText={t('summary.error')}
    />
  )
}
