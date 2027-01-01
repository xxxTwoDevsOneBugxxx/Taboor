import * as React from 'react'
import { useSearch } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import {
  AlertCircleIcon,
  CalendarClockIcon,
  CheckCircle2Icon,
  ClockIcon,
  InboxIcon,
  Loader2Icon,
} from 'lucide-react'
import PageHeader from '#/components/layout/PageHeader'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { SummaryCards } from '#/components/ui/summary-cards'
import { Skeleton } from '#/components/ui/skeleton'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '#/components/ui/table'
import { useBillingJobs, useBillingJobsSummary, useBillingMutations } from '../hooks/use-billing'
import { validateBillingJobsSearch } from '../utils/billing-route-search'

export function BillingJobsPage() {
  const { t } = useTranslation('billing')
  const rawSearch = useSearch({ strict: false })
  const validatedSearch = React.useMemo(
    () => validateBillingJobsSearch(rawSearch),
    [rawSearch],
  )
  const environmentFilter = validatedSearch.environment
  const statusFilter = validatedSearch.status
  const { data: summary, isLoading: summaryLoading, isError: summaryError } = useBillingJobsSummary(
    environmentFilter ? { environment: environmentFilter } : undefined,
  )
  const { data: jobs, isLoading } = useBillingJobs({
    pageNumber: 1,
    pageSize: 20,
    status: statusFilter,
    environment: environmentFilter,
  })
  const { retryJob } = useBillingMutations()

  return (
    <div className="space-y-6">
      <PageHeader title={t('jobs.title')} description={t('jobs.subtitle')} />

      <SummaryCards
        isLoading={summaryLoading}
        isError={summaryError}
        containerClassName="@container/summary"
        gridClassName="grid-cols-1 @[480px]/summary:grid-cols-2 @[900px]/summary:grid-cols-3 @[1280px]/summary:grid-cols-5"
        items={[
          {
            key: 'scheduled',
            label: t('jobs.scheduled'),
            value: summary?.scheduledCount,
            icon: CalendarClockIcon,
            tone: 'muted',
          },
          {
            key: 'pending',
            label: t('jobs.pending'),
            value: summary?.pendingCount,
            icon: ClockIcon,
            tone: 'warning',
          },
          {
            key: 'running',
            label: t('jobs.running'),
            value: summary?.runningCount,
            icon: Loader2Icon,
            tone: 'primary',
          },
          {
            key: 'completed',
            label: t('jobs.completed'),
            value: summary?.completedCount,
            icon: CheckCircle2Icon,
            tone: 'success',
          },
          {
            key: 'failed',
            label: t('jobs.failed'),
            value: summary?.failedCount,
            icon: AlertCircleIcon,
            tone: 'destructive',
          },
        ]}
      />

      <div className="@container/table min-w-0 overflow-hidden rounded-xl border border-border bg-card shadow-xs">
        <Table>
          <TableHeader>
            <TableRow>
                  <TableHead>{t('jobs.columns.jobType')}</TableHead>
                  <TableHead>{t('jobs.columns.status')}</TableHead>
                  <TableHead>{t('jobs.columns.attempts')}</TableHead>
                  <TableHead>{t('jobs.columns.scheduled')}</TableHead>
                  <TableHead>{t('jobs.columns.error')}</TableHead>
                  <TableHead className="text-end">{t('jobs.columns.actions')}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {isLoading ? (
                  Array.from({ length: 5 }).map((_, idx) => (
                    <TableRow key={`sk-${idx}`}>
                      <TableCell><Skeleton className="h-4 w-32" /></TableCell>
                      <TableCell><Skeleton className="h-5 w-20 rounded-full" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-14" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-32" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-40" /></TableCell>
                      <TableCell className="text-end"><Skeleton className="ms-auto h-7 w-16 rounded-md" /></TableCell>
                    </TableRow>
                  ))
                ) : !jobs?.items.length ? (
                  <TableRow>
                    <TableCell colSpan={6} className="py-14 text-center">
                      <div className="mx-auto flex max-w-sm flex-col items-center gap-2">
                        <div className="flex size-12 items-center justify-center rounded-full bg-muted text-muted-foreground">
                          <InboxIcon className="size-6" />
                        </div>
                        <p className="text-sm font-medium text-foreground">{t('jobs.emptyTitle')}</p>
                        <p className="text-xs text-muted-foreground">{t('jobs.emptyDescription')}</p>
                      </div>
                    </TableCell>
                  </TableRow>
                ) : (
                  jobs.items.map((j) => (
                    <TableRow key={j.id}>
                      <TableCell className="font-medium">{j.jobType}</TableCell>
                      <TableCell>
                        <Badge variant={j.status === 'Failed' ? 'destructive' : 'secondary'}>
                          {t(`jobs.${j.status.toLowerCase()}`, { defaultValue: j.status })}
                        </Badge>
                      </TableCell>
                      <TableCell className="tabular-nums">
                        {j.attemptCount} / {j.maxAttempts}
                      </TableCell>
                      <TableCell className="whitespace-nowrap text-xs text-muted-foreground">
                        {new Date(j.scheduledForUtc).toLocaleString()}
                      </TableCell>
                      <TableCell className="max-w-xs truncate text-xs text-muted-foreground">
                        {j.lastErrorSafe ?? '—'}
                      </TableCell>
                      <TableCell className="text-end">
                        {j.status === 'Failed' && (
                          <Button size="xs" variant="outline" onClick={() => retryJob.mutate(j.id)}>
                            {t('jobs.retry')}
                          </Button>
                        )}
                      </TableCell>
                    </TableRow>
                  ))
                )}
              </TableBody>
            </Table>
      </div>
    </div>
  )
}
