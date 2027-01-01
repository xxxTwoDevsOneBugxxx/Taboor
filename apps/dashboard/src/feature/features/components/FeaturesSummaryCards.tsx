import {
  Building2Icon,
  CheckCircle2Icon,
  Clock3Icon,
  GitBranchIcon,
  LayersIcon,
  ShieldAlertIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { SummaryCards } from '#/components/ui/summary-cards'
import type { SummaryCardItem } from '#/components/ui/summary-cards'
import type { FeatureSummary } from '../types/feature-types'

export type FeatureSummaryCardKey =
  | 'total'
  | 'available'
  | 'planned'
  | 'globallyRestricted'
  | 'tenantOverrides'
  | 'branchOverrides'

interface FeaturesSummaryCardsProps {
  summary?: FeatureSummary
  isLoading: boolean
  isError: boolean
  selectedKey?: FeatureSummaryCardKey | null
  onSelect?: (key: FeatureSummaryCardKey) => void
}

export function FeaturesSummaryCards({
  summary,
  isLoading,
  isError,
  selectedKey,
  onSelect,
}: FeaturesSummaryCardsProps) {
  const { t } = useTranslation('features')

  const items: SummaryCardItem<FeatureSummaryCardKey>[] = [
    {
      key: 'total',
      label: t('summary.total'),
      value: summary?.totalFeatures ?? 0,
      icon: LayersIcon,
      tone: 'primary',
    },
    {
      key: 'available',
      label: t('summary.available'),
      value: summary?.availableFeatures ?? 0,
      icon: CheckCircle2Icon,
      tone: 'success',
    },
    {
      key: 'planned',
      label: t('summary.planned'),
      value: summary?.plannedFeatures ?? 0,
      icon: Clock3Icon,
      tone: 'muted',
    },
    {
      key: 'globallyRestricted',
      label: t('summary.globallyRestricted'),
      value: summary?.globallyRestrictedCount ?? 0,
      icon: ShieldAlertIcon,
      tone: 'warning',
    },
    {
      key: 'tenantOverrides',
      label: t('summary.tenantOverrides'),
      value: summary?.activeTenantOverridesCount ?? 0,
      icon: Building2Icon,
      tone: 'primary',
    },
    {
      key: 'branchOverrides',
      label: t('summary.branchOverrides'),
      value: summary?.activeBranchOverridesCount ?? 0,
      icon: GitBranchIcon,
      tone: 'primary',
    },
  ]

  return (
    <SummaryCards
      items={items}
      selectedKey={selectedKey ?? null}
      onSelect={onSelect ?? (() => {})}
      isLoading={isLoading}
      isError={isError}
      errorText={t('toasts.error')}
      containerClassName="@container/summary"
      gridClassName="grid-cols-1 @[480px]/summary:grid-cols-2 @[900px]/summary:grid-cols-3 @[1500px]/summary:grid-cols-6"
    />
  )
}
