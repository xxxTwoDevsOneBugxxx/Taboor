import {
  LockKeyholeIcon,
  ShieldCheckIcon,
  ShieldIcon,
  ShieldOffIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { SummaryCards } from '#/components/ui/summary-cards'
import type { SummaryCardItem } from '#/components/ui/summary-cards'
import { useRolesSummary } from '../hooks/use-roles'

export type RolesSummaryCardKey = 'total' | 'active' | 'inactive' | 'system'

interface RolesSummaryCardsProps {
  statusFilter: 'all' | 'active' | 'inactive'
  typeFilter: 'all' | 'system' | 'custom'
  onSelectCard: (card: RolesSummaryCardKey) => void
}

export function RolesSummaryCards({
  statusFilter,
  typeFilter,
  onSelectCard,
}: RolesSummaryCardsProps) {
  const { t } = useTranslation('roles')
  const { data, isLoading, isError } = useRolesSummary()

  const items: readonly SummaryCardItem<RolesSummaryCardKey>[] = [
    {
      key: 'total',
      label: t('summary.totalRoles'),
      value: data?.totalRoles,
      icon: ShieldIcon,
      tone: 'primary',
    },
    {
      key: 'active',
      label: t('summary.activeRoles'),
      value: data?.activeRoles,
      icon: ShieldCheckIcon,
      tone: 'success',
    },
    {
      key: 'inactive',
      label: t('summary.inactiveRoles'),
      value: data?.inactiveRoles,
      icon: ShieldOffIcon,
      tone: 'muted',
    },
    {
      key: 'system',
      label: t('summary.systemRoles'),
      value: data?.systemRoles,
      icon: LockKeyholeIcon,
      tone: 'warning',
    },
  ]

  let selectedKey: RolesSummaryCardKey | null = null
  if (statusFilter === 'all' && typeFilter === 'all') {
    selectedKey = 'total'
  } else if (statusFilter === 'active' && typeFilter === 'all') {
    selectedKey = 'active'
  } else if (statusFilter === 'inactive' && typeFilter === 'all') {
    selectedKey = 'inactive'
  } else if (statusFilter === 'all' && typeFilter === 'system') {
    selectedKey = 'system'
  }

  return (
    <SummaryCards
      items={items}
      selectedKey={selectedKey}
      onSelect={onSelectCard}
      isLoading={isLoading}
      isError={isError}
      errorText={t('summary.error')}
    />
  )
}
