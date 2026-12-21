import * as React from 'react'
import { useTranslation } from 'react-i18next'
import { CheckCircle2Icon, ClockIcon, RotateCcwIcon, WalletIcon, XCircleIcon } from 'lucide-react'
import PageHeader from '#/components/layout/PageHeader'
import { Badge } from '#/components/ui/badge'
import { SummaryCards } from '#/components/ui/summary-cards'
import { Skeleton } from '#/components/ui/skeleton'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '#/components/ui/table'
import { useBillingRefunds, useBillingRefundsSummary } from '../hooks/use-billing'

export function BillingRefundsPage() {
  const { t } = useTranslation('billing')
  const [pageNumber] = React.useState(1)
  const { data, isLoading } = useBillingRefunds({ pageNumber, pageSize: 20 })
  const { data: summary, isLoading: summaryLoading, isError: summaryError } = useBillingRefundsSummary()

  return (
    <div className="space-y-6">
      <PageHeader title={t('refunds.title')} description={t('refunds.subtitle')} />

      <SummaryCards
        isLoading={summaryLoading}
        isError={summaryError}
        items={[
          {
            key: 'amount',
            label: t('refunds.summary.confirmedAmount'),
            value: summary
              ? `${summary.confirmedAmount.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })} ${summary.currency}`
              : undefined,
            dir: 'ltr',
            icon: WalletIcon,
            tone: 'destructive',
          },
          {
            key: 'confirmed',
            label: t('refunds.summary.confirmed'),
            value: summary?.confirmedCount,
            icon: CheckCircle2Icon,
            tone: 'success',
          },
          {
            key: 'unresolved',
            label: t('refunds.summary.unresolved'),
            value: summary?.unresolvedCount,
            icon: ClockIcon,
            tone: 'warning',
          },
          {
            key: 'failed',
            label: t('refunds.summary.failed'),
            value: summary?.failedCount,
            icon: XCircleIcon,
            tone: 'destructive',
          },
        ]}
      />
      <div className="@container/table min-w-0 overflow-hidden rounded-xl border border-border bg-card shadow-xs">
        <Table>
          <TableHeader>
            <TableRow>
                  <TableHead>{t('refunds.tenant')}</TableHead>
                  <TableHead>{t('refunds.invoice')}</TableHead>
                  <TableHead>{t('refunds.creditNote')}</TableHead>
                  <TableHead>{t('refunds.amount')}</TableHead>
                  <TableHead>{t('refunds.status')}</TableHead>
                  <TableHead>{t('refunds.reason')}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {isLoading ? (
                  Array.from({ length: 5 }).map((_, idx) => (
                    <TableRow key={`sk-${idx}`}>
                      <TableCell><Skeleton className="h-4 w-32" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-24" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-24" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-20" /></TableCell>
                      <TableCell><Skeleton className="h-5 w-20 rounded-full" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-40" /></TableCell>
                    </TableRow>
                  ))
                ) : !data?.items.length ? (
                  <TableRow>
                    <TableCell colSpan={6} className="py-14 text-center">
                      <div className="mx-auto flex max-w-sm flex-col items-center gap-2">
                        <div className="flex size-12 items-center justify-center rounded-full bg-muted text-muted-foreground">
                          <RotateCcwIcon className="size-6" />
                        </div>
                        <p className="text-sm font-medium text-foreground">{t('common.empty')}</p>
                        <p className="text-xs text-muted-foreground">{t('refunds.subtitle')}</p>
                      </div>
                    </TableCell>
                  </TableRow>
                ) : (
                  data.items.map((r) => (
                    <TableRow key={r.id}>
                      <TableCell>{r.tenantName}</TableCell>
                      <TableCell className="font-mono text-xs">{r.invoiceNumber ?? '—'}</TableCell>
                      <TableCell className="font-mono text-xs">{r.creditNoteNumber ?? '—'}</TableCell>
                      <TableCell>{r.amount.toFixed(2)} {r.currency}</TableCell>
                      <TableCell><Badge>{r.status}</Badge></TableCell>
                      <TableCell className="max-w-xs truncate">{r.reason}</TableCell>
                    </TableRow>
                  ))
                )}
              </TableBody>
            </Table>
      </div>
    </div>
  )
}
