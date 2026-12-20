import * as React from 'react'
import { useTranslation } from 'react-i18next'
import {
  AlertTriangleIcon,
  BarChart3Icon,
  CheckCircle2Icon,
  ClockIcon,
  CreditCardIcon,
  DownloadIcon,
  RefreshCwIcon,
  TrendingUpIcon,
  WalletIcon,
} from 'lucide-react'
import PageHeader from '#/components/layout/PageHeader'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '#/components/ui/card'
import { Input } from '#/components/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '#/components/ui/select'
import { Skeleton } from '#/components/ui/skeleton'
import { SummaryCards } from '#/components/ui/summary-cards'
import type { SummaryCardItem } from '#/components/ui/summary-cards'
import { ExportDialog } from '#/feature/exports/components/ExportDialog'
import { useBillingOverview } from '../hooks/use-billing'
import type { BillingEnvironment } from '../billing-types'

export function BillingOverviewPage() {
  const { t } = useTranslation('billing')
  const [environment, setEnvironment] = React.useState<BillingEnvironment>('Test')
  const [fromDate, setFromDate] = React.useState('')
  const [toDate, setToDate] = React.useState('')
  const [methodKey, setMethodKey] = React.useState('ALL')
  const [exportOpen, setExportOpen] = React.useState(false)

  const fromUtc = fromDate ? `${fromDate}T00:00:00.000Z` : undefined
  const toUtc = toDate ? `${toDate}T23:59:59.999Z` : undefined
  const { data, isLoading, isError, refetch, isFetching } = useBillingOverview(environment, {
    fromUtc,
    toUtc,
    methodKey: methodKey === 'ALL' ? undefined : methodKey,
  })

  const formatMoney = (val: number, cur = data?.currency ?? 'EGP') =>
    `${val.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })} ${cur}`

  const formatMethodLabel = (key: string) =>
    t(`overview.methods.${key}`, { nsSeparator: false, defaultValue: key })

  const kpiCards: readonly SummaryCardItem[] = [
    {
      key: 'gross',
      label: t('overview.grossCollections'),
      value: data ? formatMoney(data.grossCollections) : undefined,
      dir: 'ltr',
      icon: WalletIcon,
      tone: 'primary',
    },
    {
      key: 'net',
      label: t('overview.netCollections'),
      value: data ? formatMoney(data.netCollections) : undefined,
      dir: 'ltr',
      icon: TrendingUpIcon,
      tone: 'success',
    },
    {
      key: 'receivables',
      label: t('overview.outstandingReceivables'),
      value: data ? formatMoney(data.outstandingReceivables) : undefined,
      description: data ? t('overview.overdueCount', { count: data.overdueInvoicesCount }) : undefined,
      dir: 'ltr',
      icon: ClockIcon,
      tone: 'warning',
    },
    {
      key: 'refunds',
      label: t('overview.refundsTotal'),
      value: data ? formatMoney(data.refundsTotal) : undefined,
      dir: 'ltr',
      icon: CreditCardIcon,
      tone: 'destructive',
    },
    {
      key: 'successRate',
      label: t('overview.successRate'),
      value: data ? `${data.paymentSuccessRatePercent.toFixed(1)}%` : undefined,
      description: data ? `${data.succeededPaymentsCount} / ${data.succeededPaymentsCount + data.failedPaymentsCount}` : undefined,
      dir: 'ltr',
      icon: CheckCircle2Icon,
      tone: 'success',
    },
    {
      key: 'renewals',
      label: t('overview.upcomingRenewals'),
      value: data?.upcomingRenewalsCount,
      icon: ClockIcon,
      tone: 'primary',
    },
    {
      key: 'disputes',
      label: t('overview.openDisputes'),
      value: data?.openDisputesCount,
      icon: AlertTriangleIcon,
      tone: 'warning',
    },
    {
      key: 'discrepancies',
      label: t('overview.openDiscrepancies'),
      value: data?.openReconciliationDiscrepanciesCount,
      icon: AlertTriangleIcon,
      tone: 'destructive',
    },
  ]

  return (
    <div className="space-y-6">
      <PageHeader title={t('overview.title')} description={t('overview.subtitle')} />

      <Card>
        <CardContent className="flex flex-col gap-3 p-3.5 sm:flex-row sm:flex-wrap sm:items-center sm:justify-between">
          <div className="grid w-full grid-cols-2 gap-2.5 sm:flex sm:w-auto sm:flex-wrap sm:items-center">
            <Input
              type="date"
              aria-label={t('overview.dateFrom')}
              value={fromDate}
              onChange={(e) => setFromDate(e.target.value)}
              className="h-9 w-full sm:w-[150px]"
            />
            <Input
              type="date"
              aria-label={t('overview.dateTo')}
              value={toDate}
              onChange={(e) => setToDate(e.target.value)}
              className="h-9 w-full sm:w-[150px]"
            />
            <Select value={methodKey} onValueChange={(v) => v && setMethodKey(v)}>
              <SelectTrigger className="h-9 w-full sm:w-[165px]">
                <SelectValue>
                  {methodKey === 'ALL' ? t('overview.allMethods') : formatMethodLabel(methodKey)}
                </SelectValue>
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="ALL">{t('overview.allMethods')}</SelectItem>
                <SelectItem value="paymob">{formatMethodLabel('paymob')}</SelectItem>
                <SelectItem value="Manual:Cash">{formatMethodLabel('Manual:Cash')}</SelectItem>
                <SelectItem value="Manual:BankTransfer">{formatMethodLabel('Manual:BankTransfer')}</SelectItem>
                <SelectItem value="Manual:InstaPay">{formatMethodLabel('Manual:InstaPay')}</SelectItem>
                <SelectItem value="Manual:MobileWallet">{formatMethodLabel('Manual:MobileWallet')}</SelectItem>
                <SelectItem value="Manual:Other">{formatMethodLabel('Manual:Other')}</SelectItem>
              </SelectContent>
            </Select>
            <Select value={environment} onValueChange={(v) => setEnvironment(v as BillingEnvironment)}>
              <SelectTrigger className="h-9 w-full sm:w-[145px]">
                <SelectValue>{t(`environment.${environment}`)}</SelectValue>
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="Test">{t('environment.Test')}</SelectItem>
                <SelectItem value="Live">{t('environment.Live')}</SelectItem>
              </SelectContent>
            </Select>
          </div>

          <div className="flex items-center gap-2">
            <Button variant="outline" size="sm" onClick={() => setExportOpen(true)}>
              <DownloadIcon className="me-1.5 size-4" />
              {t('overview.export')}
            </Button>
            <Button variant="outline" size="icon-sm" onClick={() => refetch()} disabled={isFetching}>
              <RefreshCwIcon className={`size-4 ${isFetching ? 'animate-spin' : ''}`} />
            </Button>
          </div>
        </CardContent>
      </Card>

      <ExportDialog
        moduleKey="billing"
        subTab="payments"
        parameters={{
          startDate: fromDate || undefined,
          endDate: toDate || undefined,
          filters: {
            environment,
            methodKey: methodKey === 'ALL' ? undefined : methodKey,
          },
        }}
        open={exportOpen}
        onOpenChange={setExportOpen}
      />

      <SummaryCards
        items={kpiCards}
        isLoading={isLoading}
        isError={isError}
      />

      {isLoading ? (
        <Card className="overflow-hidden">
          <CardHeader className="flex flex-row items-center justify-between border-b pb-4">
            <Skeleton className="h-5 w-44" />
            <Skeleton className="h-5 w-20 rounded-full" />
          </CardHeader>
          <CardContent className="space-y-4 p-6">
            {Array.from({ length: 3 }).map((_, idx) => (
              <div key={`sk-bar-${idx}`} className="space-y-2">
                <div className="flex items-center justify-between">
                  <Skeleton className="h-4 w-32" />
                  <Skeleton className="h-4 w-24" />
                </div>
                <Skeleton className="h-2.5 w-full rounded-full" />
              </div>
            ))}
          </CardContent>
        </Card>
      ) : data ? (
        <>
          <Card className="overflow-hidden">
            <CardHeader className="flex flex-row items-center justify-between border-b pb-4">
              <CardTitle className="text-base">{t('overview.methodDistribution')}</CardTitle>
              <Badge variant={data.environment === 'Live' ? 'default' : 'secondary'}>
                {t(`environment.${data.environment}`)}
              </Badge>
            </CardHeader>
            <CardContent className="p-6">
              {data.methodBreakdown.length === 0 ? (
                <div className="mx-auto flex max-w-sm flex-col items-center gap-2 py-8 text-center">
                  <div className="flex size-12 items-center justify-center rounded-full bg-muted text-muted-foreground">
                    <BarChart3Icon className="size-6" />
                  </div>
                  <p className="text-sm text-muted-foreground">{t('overview.noCollections')}</p>
                </div>
              ) : (
                <div className="space-y-4">
                  {data.methodBreakdown.map((m) => {
                    const pct = data.grossCollections > 0 ? Math.round((m.amount / data.grossCollections) * 100) : 0
                    return (
                      <div key={m.methodKey} className="space-y-1.5">
                        <div className="flex items-center justify-between text-sm">
                          <span className="font-medium">
                            {formatMethodLabel(m.methodKey)} ({m.count})
                          </span>
                          <span className="tabular-nums text-muted-foreground" dir="ltr">
                            {formatMoney(m.amount)} ({pct}%)
                          </span>
                        </div>
                        <div className="h-2.5 w-full overflow-hidden rounded-full bg-muted">
                          <div className="h-full rounded-full bg-primary transition-all" style={{ width: `${pct}%` }} />
                        </div>
                      </div>
                    )
                  })}
                </div>
              )}
            </CardContent>
          </Card>
        </>
      ) : null}
    </div>
  )
}
