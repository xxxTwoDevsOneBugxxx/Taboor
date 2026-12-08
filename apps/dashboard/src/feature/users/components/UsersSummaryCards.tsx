import { MailIcon, ShieldBanIcon, UserCheckIcon, UsersIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { SummaryCards } from '#/components/ui/summary-cards'
import type { SummaryCardItem } from '#/components/ui/summary-cards'
import { useUsersSummary } from '../hooks/use-users'
import type { UserAccountStatus } from '../users-types'

interface UsersSummaryCardsProps {
  selectedStatus: UserAccountStatus | 'all'
  isDeletedView: boolean
  onSelectStatus: (status: UserAccountStatus | 'all') => void
}

type UsersCardKey = 'all' | 'Active' | 'Invited' | 'Blocked'

export function UsersSummaryCards({
  selectedStatus,
  isDeletedView,
  onSelectStatus,
}: UsersSummaryCardsProps) {
  const { t } = useTranslation('users')
  const { data, isLoading, isError } = useUsersSummary()

  const items: readonly SummaryCardItem<UsersCardKey>[] = [
    {
      key: 'all',
      label: t('summary.totalUsers'),
      value: data?.totalUsers,
      icon: UsersIcon,
      tone: 'primary',
    },
    {
      key: 'Active',
      label: t('summary.activeUsers'),
      value: data?.activeUsers,
      icon: UserCheckIcon,
      tone: 'success',
    },
    {
      key: 'Invited',
      label: t('summary.pendingInvitations'),
      value: data?.pendingInvitations,
      icon: MailIcon,
      tone: 'warning',
    },
    {
      key: 'Blocked',
      label: t('summary.blockedUsers'),
      value: data?.blockedUsers,
      icon: ShieldBanIcon,
      tone: 'destructive',
    },
  ]

  const selectedKey: UsersCardKey | null = isDeletedView
    ? null
    : selectedStatus === 'all' ||
        selectedStatus === 'Active' ||
        selectedStatus === 'Invited' ||
        selectedStatus === 'Blocked'
      ? selectedStatus
      : null

  return (
    <SummaryCards
      items={items}
      selectedKey={selectedKey}
      onSelect={onSelectStatus}
      isLoading={isLoading}
      isError={isError}
      errorText={t('summary.error')}
    />
  )
}
