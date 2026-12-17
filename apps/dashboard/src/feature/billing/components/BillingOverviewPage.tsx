import * as React from 'react'
import { useTranslation } from 'react-i18next'
import {
  AlertTriangleIcon,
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
  const { data, isLoading, refetch, isFetching } = useBillingOverview(environment, {
    fromUtc,
    toUtc,
    methodKey: methodKey === 'ALL' ? undefined : methodKey,
  })

  const formatMoney = (val: number, cur = data?.currency ?? 'EGP') =>
    `${val.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })} ${cur}`

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <PageHeader title={t('overview.title')} description={t('overview.subtitle')} />
        <div className="flex flex-wrap items-center gap-2">
          <Input
            type="date"
            aria-label={t('overview.dateFrom')}
            value={fromDate}
            onChange={(e) => setFromDate(e.target.value)}
            className="w-[145px]"
          />
          <Input
            type="date"
            aria-label={t('overview.dateTo')}
            value={toDate}
            onChange={(e) => setToDate(e.target.value)}
            className="w-[145px]"
          />
          <Select value={methodKey} onValueChange={(v) => v && setMethodKey(v)}>
            <SelectTrigger className="w-[155px]">
              <SelectValue>{methodKey === 'ALL' ? t('overview.allMethods') : methodKey}</SelectValue>
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="ALL">{t('overview.allMethods')}</SelectItem>
              <SelectItem value="paymob">Paymob</SelectItem>
              <SelectItem value="Manual:Cash">Manual: Cash</SelectItem>
              <SelectItem value="Manual:BankTransfer">Manual: Bank Transfer</SelectItem>
              <SelectItem value="Manual:InstaPay">Manual: InstaPay</SelectItem>
              <SelectItem value="Manual:MobileWallet">Manual: Mobile Wallet</SelectItem>
            </SelectContent>
          </Select>
          <Select value={environment} onValueChange={(v) => setEnvironment(v as BillingEnvironment)}>
            <SelectTrigger className="w-[140px]">
              <SelectValue>{t(`environment.${environment}`)}</SelectValue>
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="Test">{t('environment.Test')}</SelectItem>
              <SelectItem value="Live">{t('environment.Live')}</SelectItem>
            </SelectContent>
          </Select>
          <Button variant="outline" size="sm" onClick={() => setExportOpen(true)}>
            <DownloadIcon className="size-4 me-1.5" />
            {t('overview.export')}
          </Button>
          <Button variant="outline" size="sm" onClick={() => refetch()} disabled={isFetching}>
            <RefreshCwIcon className={`size-4 ${isFetching ? 'animate-spin' : ''}`} />
          </Button>
        </div>
      </div>

      <ExportDialog
        moduleKey="billing"
        subTab="payments"
        parameters={{
          startDate: fromDate || undefined,
          endDate: toDate || undefined,
          filters: { environment },
        }}
        open={exportOpen}
        onOpenChange={setExportOpen}
      />

      {isLoading ? (
        <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
          {Array.from({ length: 8 }).map((_, idx) => (
            <Skeleton key={idx} className="h-28 w-full rounded-xl" />
          ))}
        </div>
      ) : data ? (
        <>
          <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
            <Card>
              <CardHeader className="flex flex-row items-center justify-between pb-2">
                <CardTitle className="text-sm font-medium text-muted-foreground">
                  {t('overview.grossCollections')}
                </CardTitle>
                <WalletIcon className="size-4 text-primary" />
              </CardHeader>
              <CardContent>
                <div className="text-2xl font-bold">{formatMoney(data.grossCollections)}</div>
              </CardContent>
            </Card>

            <Card>
              <CardHeader className="flex flex-row items-center justify-between pb-2">
                <CardTitle className="text-sm font-medium text-muted-foreground">
                  {t('overview.netCollections')}
                </CardTitle>
                <TrendingUpIcon className="size-4 text-emerald-600" />
              </CardHeader>
              <CardContent>
                <div className="text-2xl font-bold">{formatMoney(data.netCollections)}</div>
              </CardContent>
            </Card>

            <Card>
              <CardHeader className="flex flex-row items-center justify-between pb-2">
                <CardTitle className="text-sm font-medium text-muted-foreground">
                  {t('overview.outstandingReceivables')}
                </CardTitle>
                <ClockIcon className="size-4 text-amber-600" />
              </CardHeader>
              <CardContent>
                <div className="text-2xl font-bold">{formatMoney(data.outstandingReceivables)}</div>
                <p className="text-xs text-muted-foreground mt-1">
                  {t('overview.overdueCount', { count: data.overdueInvoicesCount })}
                </p>
              </CardContent>
            </Card>

            <Card>
              <CardHeader className="flex flex-row items-center justify-between pb-2">
                <CardTitle className="text-sm font-medium text-muted-foreground">
                  {t('overview.refundsTotal')}
                </CardTitle>
                <CreditCardIcon className="size-4 text-rose-600" />
              </CardHeader>
              <CardContent>
                <div className="text-2xl font-bold">{formatMoney(data.refundsTotal)}</div>
              </CardContent>
            </Card>

            <Card>
              <CardHeader className="flex flex-row items-center justify-between pb-2">
                <CardTitle className="text-sm font-medium text-muted-foreground">
                  {t('overview.successRate')}
                </CardTitle>
                <CheckCircle2Icon className="size-4 text-emerald-600" />
              </CardHeader>
              <CardContent>
                <div className="text-2xl font-bold">{data.paymentSuccessRatePercent.toFixed(1)}%</div>
                <p className="text-xs text-muted-foreground mt-1">
                  {data.succeededPaymentsCount} / {data.succeededPaymentsCount + data.failedPaymentsCount}
                </p>
              </CardContent>
            </Card>

            <Card>
              <CardHeader className="flex flex-row items-center justify-between pb-2">
                <CardTitle className="text-sm font-medium text-muted-foreground">
                  {t('overview.upcomingRenewals')}
                </CardTitle>
                <ClockIcon className="size-4 text-muted-foreground" />
              </CardHeader>
              <CardContent>
                <div className="text-2xl font-bold">{data.upcomingRenewalsCount}</div>
              </CardContent>
            </Card>

            <Card>
              <CardHeader className="flex flex-row items-center justify-between pb-2">
                <CardTitle className="text-sm font-medium text-muted-foreground">
                  {t('overview.openDisputes')}
                </CardTitle>
                <AlertTriangleIcon className="size-4 text-amber-600" />
              </CardHeader>
              <CardContent>
                <div className="text-2xl font-bold">{data.openDisputesCount}</div>
              </CardContent>
            </Card>

            <Card>
              <CardHeader className="flex flex-row items-center justify-between pb-2">
                <CardTitle className="text-sm font-medium text-muted-foreground">
                  {t('overview.openDiscrepancies')}
                </CardTitle>
                <AlertTriangleIcon className="size-4 text-rose-600" />
              </CardHeader>
              <CardContent>
                <div className="text-2xl font-bold">{data.openReconciliationDiscrepanciesCount}</div>
              </CardContent>
            </Card>
          </div>

          <Card>
            <CardHeader className="flex flex-row items-center justify-between">
              <CardTitle className="text-base">{t('overview.methodDistribution')}</CardTitle>
              <Badge variant={data.environment === 'Live' ? 'default' : 'secondary'}>
                {t(`environment.${data.environment}`)}
              </Badge>
            </CardHeader>
            <CardContent>
              {data.methodBreakdown.length === 0 ? (
                <p className="text-sm text-muted-foreground">{t('overview.noCollections')}</p>
              ) : (
                <div className="space-y-3">
                  {data.methodBreakdown.map((m) => {
                    const pct = data.grossCollections > 0 ? Math.round((m.amount / data.grossCollections) * 100) : 0
                    return (
                      <div key={m.methodKey} className="space-y-1">
                        <div className="flex items-center justify-between text-sm">
                          <span className="font-medium">{m.methodKey} ({m.count})</span>
                          <span>{formatMoney(m.amount)} ({pct}%)</span>
                        </div>
                        <div className="h-2 w-full overflow-hidden rounded-full bg-muted">
                          <div className="h-full rounded-full bg-primary" style={{ width: `${pct}%` }} />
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
