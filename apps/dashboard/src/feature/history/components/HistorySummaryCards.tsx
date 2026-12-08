import {
  ActivityIcon,
  CalendarClockIcon,
  EyeIcon,
  FilePenLineIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { SummaryCards } from '#/components/ui/summary-cards'
import type { SummaryCardItem } from '#/components/ui/summary-cards'
import { useHistorySummary } from '../hooks/use-history'

export type HistorySummaryCardKey = 'total' | 'today' | 'changes' | 'views'

interface HistorySummaryCardsProps {
  selectedCard: HistorySummaryCardKey | null
  onSelectCard: (card: HistorySummaryCardKey) => void
}

export function HistorySummaryCards({
  selectedCard,
  onSelectCard,
}: HistorySummaryCardsProps) {
  const { t } = useTranslation('history')
  const { data, isLoading, isError } = useHistorySummary()

  const items: readonly SummaryCardItem<HistorySummaryCardKey>[] = [
    {
      key: 'total',
      label: t('summary.totalRecords'),
      value: data?.totalRecords,
      icon: ActivityIcon,
      tone: 'primary',
    },
    {
      key: 'today',
      label: t('summary.todayActivity'),
      value: data?.todayActivity,
      icon: CalendarClockIcon,
      tone: 'warning',
    },
    {
      key: 'changes',
      label: t('summary.dataChanges'),
      value: data?.dataChanges,
      icon: FilePenLineIcon,
      tone: 'success',
    },
    {
      key: 'views',
      label: t('summary.viewActivity'),
      value: data?.viewActivity,
      icon: EyeIcon,
      tone: 'muted',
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
