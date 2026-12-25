import * as React from 'react'
import { useNavigate, useSearch } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import { RotateCcwIcon, ShieldAlertIcon, CheckCircle2Icon, CreditCardIcon, SearchIcon, ClockIcon, XCircleIcon, WalletIcon } from 'lucide-react'
import PageHeader from '#/components/layout/PageHeader'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { SummaryCards } from '#/components/ui/summary-cards'
import { ResponsiveRowActions } from '#/components/ui/responsive-row-actions'
import type { RowActionItem } from '#/components/ui/responsive-row-actions'
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle } from '#/components/ui/dialog'
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import { Skeleton } from '#/components/ui/skeleton'
import { Spinner } from '#/components/ui/spinner'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '#/components/ui/table'
import { useBillingMutations, useBillingPayments, useBillingPaymentsSummary, usePaymentUnresolvedRefunds } from '../hooks/use-billing'
import type { BillingPaymentListItem, PaymentUnresolvedRefundsSummary } from '../billing-types'
import {
  normalizeRefundAmount,
  persistAndVerifyRecoveryRecord,
  readValidatedRecoveryRecord,
  removeRecoveryRecordFromStorage,
  validateRecoveryRecord,
} from '../utils/refund-recovery'
import type { RefundRecoveryRecord } from '../utils/refund-recovery'
import { validateBillingPaymentsSearch } from '../utils/billing-route-search'

export function BillingPaymentsPage() {
  const { t } = useTranslation('billing')
  const navigate = useNavigate()
  const rawSearch = useSearch({ strict: false })
  const validatedSearch = React.useMemo(
    () => validateBillingPaymentsSearch(rawSearch),
    [rawSearch],
  )
  const statusFilter = validatedSearch.status
  const environmentFilter = validatedSearch.environment
  const currencyFilter = validatedSearch.currency
  const setStatusFilter = (next: string | undefined) => {
    void navigate({
      search: ((prev: Record<string, unknown>) => ({ ...prev, status: next })) as never,
    })
  }
  const setEnvironmentFilter = (next: 'Live' | 'Test' | undefined) => {
    void navigate({
      search: ((prev: Record<string, unknown>) => ({ ...prev, environment: next })) as never,
    })
  }
  const [pageNumber, setPageNumber] = React.useState(1)
  const [search, setSearch] = React.useState('')
  const { data, isLoading } = useBillingPayments({
    pageNumber,
    pageSize: 15,
    search: search || undefined,
    status: statusFilter,
    environment: environmentFilter,
  })
  const { data: paymentsSummary, isLoading: summaryLoading, isError: summaryError } = useBillingPaymentsSummary(
    environmentFilter || currencyFilter
      ? { environment: environmentFilter, currency: currencyFilter }
      : undefined,
  )
  const { verifyPayment, executeRefund, confirmRefund, openDispute } = useBillingMutations()

  const [refundTarget, setRefundTarget] = React.useState<BillingPaymentListItem | null>(null)
  const [refundAmount, setRefundAmount] = React.useState('')
  const [refundReason, setRefundReason] = React.useState('')
  const [submissionInFlight, setSubmissionInFlight] = React.useState(false)
  const submissionLockRef = React.useRef(false)

  const createRefundKey = () =>
    typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
      ? `refund-${crypto.randomUUID()}`
      : `refund-${Date.now()}-${Math.random().toString(36).slice(2, 10)}`

  const [recoveryRecord, setRecoveryRecord] = React.useState<RefundRecoveryRecord | null>(null)
  const [storageError, setStorageError] = React.useState<string | null>(null)

  const persistRecoveryRecord = (
    record: RefundRecoveryRecord,
    options?: { allowSameKeyUpdate?: boolean },
  ): { ok: true; record: RefundRecoveryRecord } | { ok: false; error: string } => {
    const res = persistAndVerifyRecoveryRecord(record, options)
    if (!res.ok) {
      setStorageError(res.error)
      return res
    }
    setStorageError(null)
    setRecoveryRecord(res.value)
    return { ok: true, record: res.value }
  }

  const removeRecoveryRecord = (paymentId: string): boolean => {
    const res = removeRecoveryRecordFromStorage(paymentId)
    if (!res.ok) {
      setStorageError(res.error)
      return false
    }
    setStorageError(null)
    setRecoveryRecord((prev) => (prev?.paymentId === paymentId ? null : prev))
    return true
  }

  const syncRecoveryFromStorage = (paymentId: string) => {
    const readRes = readValidatedRecoveryRecord(paymentId)
    if (readRes.ok) {
      setStorageError(null)
      setRecoveryRecord(readRes.value)
    } else {
      setStorageError(readRes.error)
    }
  }

  React.useEffect(() => {
    if (!refundTarget) {
      setRecoveryRecord(null)
      setStorageError(null)
      return
    }
    syncRecoveryFromStorage(refundTarget.id)
  }, [refundTarget])

  const unresolvedQuery = usePaymentUnresolvedRefunds(
    refundTarget?.id,
    recoveryRecord?.idempotencyKey,
    { enabled: !!refundTarget },
  )

  React.useEffect(() => {
    if (refundTarget && unresolvedQuery.dataUpdatedAt > 0) {
      void unresolvedQuery.refetch()
    }
    // Refetch cached payment state whenever the dialog reopens on the same QueryClient.
  }, [refundTarget?.id])

  const isAuthoritativeSummaryConsistent = (
    summary: PaymentUnresolvedRefundsSummary | undefined,
    targetPaymentId: string,
  ): summary is PaymentUnresolvedRefundsSummary => {
    if (!summary) return false
    if (summary.paymentId !== targetPaymentId) return false
    if (!Array.isArray(summary.unresolvedRefunds)) return false
    if (!Number.isFinite(summary.unresolvedCount) || summary.unresolvedCount < 0) return false
    if (summary.unresolvedRefunds.length > summary.unresolvedCount) return false
    if (summary.hasUnresolvedRefunds !== (summary.unresolvedCount > 0)) return false
    if (summary.unresolvedRefunds.length > 0 && !summary.hasUnresolvedRefunds) return false
    return true
  }

  React.useEffect(() => {
    if (!refundTarget || !unresolvedQuery.isSuccess) return
    const summary = unresolvedQuery.data
    if (!isAuthoritativeSummaryConsistent(summary, refundTarget.id)) return
    if (
      recoveryRecord
      && recoveryRecord.paymentId === refundTarget.id
      && summary.checkedIdempotencyKey === recoveryRecord.idempotencyKey
      && (summary.checkedIdempotencyKeyStatus === 'Confirmed'
        || summary.checkedIdempotencyKeyStatus === 'Failed')
    ) {
      removeRecoveryRecord(refundTarget.id)
    }
  }, [refundTarget, unresolvedQuery.isSuccess, unresolvedQuery.data, recoveryRecord])

  const summaryIsConsistent =
    !!refundTarget
    && unresolvedQuery.isSuccess
    && isAuthoritativeSummaryConsistent(unresolvedQuery.data, refundTarget.id)

  const canSubmitNewRefund = React.useMemo(() => {
    if (!refundTarget) return false
    if (storageError) return false
    if (submissionInFlight || executeRefund.isPending || confirmRefund.isPending) return false
    if (unresolvedQuery.isLoading || unresolvedQuery.isFetching || unresolvedQuery.isError || unresolvedQuery.isStale) return false
    if (!unresolvedQuery.isSuccess || !isAuthoritativeSummaryConsistent(unresolvedQuery.data, refundTarget.id)) return false
    if (unresolvedQuery.data.hasUnresolvedRefunds || unresolvedQuery.data.unresolvedCount > 0) return false
    if (unresolvedQuery.data.unresolvedRefunds.length > 0) return false
    if (recoveryRecord && recoveryRecord.paymentId === refundTarget.id) return false
    return true
  }, [
    refundTarget,
    storageError,
    submissionInFlight,
    executeRefund.isPending,
    confirmRefund.isPending,
    unresolvedQuery.isLoading,
    unresolvedQuery.isFetching,
    unresolvedQuery.isError,
    unresolvedQuery.isStale,
    unresolvedQuery.isSuccess,
    unresolvedQuery.data,
    recoveryRecord,
  ])

  const [disputeTarget, setDisputeTarget] = React.useState<BillingPaymentListItem | null>(null)
  const [disputeId, setDisputeId] = React.useState('')
  const [disputedAmount, setDisputedAmount] = React.useState('')
  const [chargebackFee, setChargebackFee] = React.useState('0')
  const [disputeReason, setDisputeReason] = React.useState('')

  const handleRefund = async (e: React.FormEvent) => {
    e.preventDefault()
    if (submissionLockRef.current || !canSubmitNewRefund || !refundTarget) return

    submissionLockRef.current = true
    setSubmissionInFlight(true)

    const normalizedAmount = normalizeRefundAmount(refundAmount.trim())
    const normalizedReason = refundReason.trim()
    if (!normalizedAmount) {
      setStorageError('Refund amount must be finite, positive, and have at most 2 decimal places.')
      submissionLockRef.current = false
      setSubmissionInFlight(false)
      return
    }

    const key = createRefundKey()
    const record: RefundRecoveryRecord = {
      paymentId: refundTarget.id,
      idempotencyKey: key,
      invoiceId: refundTarget.invoiceId ?? null,
      amount: normalizedAmount,
      reason: normalizedReason,
      localState: 'Submitting',
    }

    try {
      const persisted = persistRecoveryRecord(record)
      if (!persisted.ok) {
        return
      }
      const verifiedRecord = persisted.record

      const result = await executeRefund.mutateAsync({
        paymentId: verifiedRecord.paymentId,
        amount: Number(verifiedRecord.amount),
        reason: verifiedRecord.reason,
        invoiceId: verifiedRecord.invoiceId,
        idempotencyKey: verifiedRecord.idempotencyKey,
      })

      if (result.status === 'Confirmed' || result.status === 'Failed') {
        if (removeRecoveryRecord(verifiedRecord.paymentId)) {
          setRefundTarget(null)
          setRefundAmount('')
          setRefundReason('')
        }
      } else {
        persistRecoveryRecord(
          {
            ...verifiedRecord,
            localState: result.status as 'Requested' | 'Pending' | 'Unknown',
            refundId: result.id,
          },
          { allowSameKeyUpdate: true },
        )
        void unresolvedQuery.refetch()
      }
    } catch {
      persistRecoveryRecord(
        {
          ...record,
          localState: 'TransportUncertain',
        },
        { allowSameKeyUpdate: true },
      )
      void unresolvedQuery.refetch()
    } finally {
      submissionLockRef.current = false
      setSubmissionInFlight(false)
    }
  }

  const handleRecoverOriginalSubmission = async () => {
    if (submissionLockRef.current || !recoveryRecord || !refundTarget) return
    if (recoveryRecord.paymentId !== refundTarget.id) return

    submissionLockRef.current = true
    setSubmissionInFlight(true)
    try {
      const candidateValidation = validateRecoveryRecord(recoveryRecord, refundTarget.id)
      if (!candidateValidation.ok) {
        setStorageError(candidateValidation.error)
        return
      }

      const persisted = persistRecoveryRecord(candidateValidation.value, { allowSameKeyUpdate: true })
      if (!persisted.ok) {
        return
      }
      const verifiedRecord = persisted.record

      const result = await executeRefund.mutateAsync({
        paymentId: verifiedRecord.paymentId,
        amount: Number(verifiedRecord.amount),
        reason: verifiedRecord.reason,
        invoiceId: verifiedRecord.invoiceId,
        idempotencyKey: verifiedRecord.idempotencyKey,
      })

      if (result.status === 'Confirmed' || result.status === 'Failed') {
        if (removeRecoveryRecord(verifiedRecord.paymentId)) {
          setRefundTarget(null)
          setRefundAmount('')
          setRefundReason('')
        }
      } else {
        persistRecoveryRecord(
          {
            ...verifiedRecord,
            localState: result.status as 'Requested' | 'Pending' | 'Unknown',
            refundId: result.id,
          },
          { allowSameKeyUpdate: true },
        )
        void unresolvedQuery.refetch()
      }
    } catch {
      persistRecoveryRecord(
        {
          ...recoveryRecord,
          localState: 'TransportUncertain',
        },
        { allowSameKeyUpdate: true },
      )
      void unresolvedQuery.refetch()
    } finally {
      submissionLockRef.current = false
      setSubmissionInFlight(false)
    }
  }

  const handleVerifyUnresolvedRefund = async (refundId: string) => {
    if (!refundTarget) return
    try {
      const confirmed = await confirmRefund.mutateAsync({ refundId })
      if (
        (confirmed.status === 'Confirmed' || confirmed.status === 'Failed')
        && recoveryRecord?.refundId === refundId
      ) {
        removeRecoveryRecord(refundTarget.id)
      }
    } catch {
      // invalidateAll() in confirmRefund.onError already refreshes authoritative state.
    }
  }

  const handleDispute = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!disputeTarget) return
    await openDispute.mutateAsync({
      paymentId: disputeTarget.id,
      providerDisputeId: disputeId,
      disputedAmount: Number(disputedAmount),
      chargebackFeeAmount: Number(chargebackFee),
      reason: disputeReason,
    })
    setDisputeTarget(null)
    setDisputeId('')
    setDisputedAmount('')
    setChargebackFee('0')
    setDisputeReason('')
  }

  return (
    <div className="space-y-6">
      <PageHeader title={t('payments.title')} description={t('payments.subtitle')} />

      <SummaryCards
        isLoading={summaryLoading}
        isError={summaryError}
        items={[
          {
            key: 'gross',
            label: t('payments.summary.grossCollected'),
            value: paymentsSummary
              ? `${paymentsSummary.grossCollected.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })} ${paymentsSummary.currency}`
              : undefined,
            dir: 'ltr',
            icon: WalletIcon,
            tone: 'primary',
          },
          {
            key: 'ok',
            label: t('payments.summary.succeeded'),
            value: paymentsSummary?.succeededCount,
            icon: CheckCircle2Icon,
            tone: 'success',
          },
          {
            key: 'pending',
            label: t('payments.summary.pendingOrUnknown'),
            value: paymentsSummary?.pendingOrUnknownCount,
            icon: ClockIcon,
            tone: 'warning',
          },
          {
            key: 'failed',
            label: t('payments.summary.failed'),
            value: paymentsSummary?.failedCount,
            icon: XCircleIcon,
            tone: 'destructive',
          },
        ]}
      />

      <div className="flex flex-wrap items-center gap-3">
        <div className="relative w-full max-w-xs">
          <SearchIcon className="pointer-events-none absolute top-1/2 start-3 size-4 -translate-y-1/2 text-muted-foreground" />
          <Input
            className="ps-9"
            placeholder={t('payments.reference')}
            value={search}
            onChange={(e) => { setSearch(e.target.value); setPageNumber(1) }}
          />
        </div>
        {environmentFilter && (
          <Badge
            variant="outline"
            data-testid="payments-environment-filter"
            className={
              environmentFilter === 'Test'
                ? 'gap-1.5 border-amber-500/50 bg-amber-500/15 text-amber-800 dark:text-amber-300'
                : 'gap-1.5'
            }
          >
            {environmentFilter}
            <button
              type="button"
              aria-label={t('invoices.cancel')}
              onClick={() => { setEnvironmentFilter(undefined); setPageNumber(1) }}
              className="ms-1 opacity-70 hover:opacity-100"
            >
              ×
            </button>
          </Badge>
        )}
        {statusFilter && (
          <Badge variant="secondary" data-testid="payments-status-filter" className="gap-1.5">
            {t(`payments.statuses.${statusFilter}`, { defaultValue: statusFilter })}
            <button
              type="button"
              aria-label={t('invoices.cancel')}
              onClick={() => { setStatusFilter(undefined); setPageNumber(1) }}
              className="ms-1 opacity-70 hover:opacity-100"
            >
              ×
            </button>
          </Badge>
        )}
        {currencyFilter && (
          <Badge variant="outline" data-testid="payments-currency-scope-notice" className="text-xs text-muted-foreground">
            {t('common.currencySummaryOnlyNotice', {
              defaultValue: `Summary filtered by ${currencyFilter} · List shows all currencies`,
              currency: currencyFilter,
            })}
          </Badge>
        )}
      </div>

      <div className="@container/table min-w-0 overflow-hidden rounded-xl border border-border bg-card shadow-xs">
        <Table>
          <TableHeader>
            <TableRow>
                  <TableHead>{t('payments.reference')}</TableHead>
                  <TableHead>{t('payments.tenant')}</TableHead>
                  <TableHead>{t('payments.invoice')}</TableHead>
                  <TableHead>{t('payments.gateway')}</TableHead>
                  <TableHead>{t('payments.status')}</TableHead>
                  <TableHead>{t('payments.amount')}</TableHead>
                  <TableHead>{t('payments.refunded')}</TableHead>
                  <TableHead className="w-px whitespace-nowrap text-end">{t('invoices.actions')}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {isLoading ? (
                  Array.from({ length: 6 }).map((_, idx) => (
                    <TableRow key={`sk-${idx}`}>
                      <TableCell><Skeleton className="h-4 w-28" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-32" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-24" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-20" /></TableCell>
                      <TableCell><Skeleton className="h-5 w-20 rounded-full" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-20" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-20" /></TableCell>
                      <TableCell className="text-end"><Skeleton className="ms-auto h-7 w-20 rounded-md" /></TableCell>
                    </TableRow>
                  ))
                ) : !data?.items.length ? (
                  <TableRow>
                    <TableCell colSpan={8} className="py-14 text-center">
                      <div className="mx-auto flex max-w-sm flex-col items-center gap-2">
                        <div className="flex size-12 items-center justify-center rounded-full bg-muted text-muted-foreground">
                          <CreditCardIcon className="size-6" />
                        </div>
                        <p className="text-sm font-medium text-foreground">{t('common.empty')}</p>
                        <p className="text-xs text-muted-foreground">{t('payments.subtitle')}</p>
                      </div>
                    </TableCell>
                  </TableRow>
                ) : (
                  data.items.map((p) => {
                    const badgeVariant =
                      p.status === 'Succeeded'
                        ? 'default'
                        : p.status === 'Failed' || p.status === 'Refunded'
                          ? 'destructive'
                          : 'secondary'
                    return (
                    <TableRow key={p.id}>
                      <TableCell className="whitespace-nowrap">
                        <span className="font-mono text-xs" dir="ltr">{p.internalReference}</span>
                      </TableCell>
                      <TableCell className="font-medium whitespace-nowrap">{p.tenantName}</TableCell>
                      <TableCell className="whitespace-nowrap">
                        <span className="font-mono text-xs" dir="ltr">{p.invoiceNumber ?? '—'}</span>
                      </TableCell>
                      <TableCell className="whitespace-nowrap">{p.manualPaymentMethod ?? p.gatewayKey}</TableCell>
                      <TableCell className="whitespace-nowrap">
                        <Badge variant={badgeVariant}>
                          {t(`payments.statuses.${p.status}`, { defaultValue: p.status })}
                        </Badge>
                      </TableCell>
                      <TableCell className="whitespace-nowrap">
                        <span className="tabular-nums" dir="ltr">{p.amount.toFixed(2)} {p.currency}</span>
                      </TableCell>
                      <TableCell className="whitespace-nowrap">
                        <span className="tabular-nums" dir="ltr">{p.refundedAmount.toFixed(2)} {p.currency}</span>
                      </TableCell>
                      <TableCell className="text-end">
                        <ResponsiveRowActions
                          menuLabel={t('invoices.actions')}
                          actions={[
                            {
                              id: 'verify',
                              label: t('payments.verify'),
                              icon: CheckCircle2Icon,
                              priority: 1,
                              visible: (p.status === 'Pending' || p.status === 'Unknown') && p.workflowType !== 'Manual',
                              onSelect: () => verifyPayment.mutate(p.id),
                            },
                            {
                              id: 'refund',
                              label: t('payments.refund'),
                              icon: RotateCcwIcon,
                              priority: 2,
                              visible: (p.status === 'Succeeded' || p.status === 'PartiallyRefunded') && p.amount - p.refundedAmount > 0,
                              onSelect: () => {
                                setRefundTarget(p)
                                const defaultAmount = (p.amount - p.refundedAmount).toString()
                                setRefundAmount(defaultAmount)
                                setRefundReason('')
                              },
                            },
                            {
                              id: 'open-dispute',
                              label: t('payments.openDispute'),
                              icon: ShieldAlertIcon,
                              priority: 3,
                              visible: p.status === 'Succeeded' || p.status === 'PartiallyRefunded',
                              onSelect: () => {
                                setDisputeTarget(p)
                                setDisputedAmount((p.amount - p.refundedAmount).toString())
                              },
                            },
                          ] satisfies RowActionItem[]}
                        />
                      </TableCell>
                    </TableRow>
                    )
                  })
                )}
              </TableBody>
            </Table>
      </div>

      <Dialog open={!!refundTarget} onOpenChange={(o) => {
        if (!o) {
          setRefundTarget(null)
        }
      }}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t('payments.refund')} — {refundTarget?.internalReference}</DialogTitle>
          </DialogHeader>
          <form onSubmit={handleRefund} className="space-y-4">
            {refundTarget?.gatewayKey.toLowerCase() === 'paymob' && (
              <div
                role="note"
                className="rounded-md border border-amber-500/40 bg-amber-500/10 p-3 text-xs text-amber-900 dark:text-amber-200"
              >
                {t('payments.refundGuard.paymobDisabled')}
              </div>
            )}
            <div className="space-y-1.5">
              <Label htmlFor="refund-amount">{t('invoices.amount')}</Label>
              <Input
                id="refund-amount"
                type="number"
                step="0.01"
                value={refundAmount}
                onChange={(e) => setRefundAmount(e.target.value)}
                required
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="refund-reason">{t('invoices.reason')}</Label>
              <Input
                id="refund-reason"
                value={refundReason}
                onChange={(e) => setRefundReason(e.target.value)}
                minLength={5}
                required
              />
            </div>
            {(unresolvedQuery.isLoading || unresolvedQuery.isFetching) && (
              <div role="status" className="rounded-md border border-border bg-muted/40 p-3 text-xs">
                {t('payments.refundGuard.loading')}
              </div>
            )}
            {!(unresolvedQuery.isLoading || unresolvedQuery.isFetching)
              && (unresolvedQuery.isError || unresolvedQuery.isStale || (unresolvedQuery.isSuccess && !summaryIsConsistent)) && (
              <div
                role="alert"
                className="rounded-md border border-destructive/40 bg-destructive/10 p-3 text-xs space-y-2"
              >
                <p className="font-medium">{t('payments.refundGuard.error')}</p>
                <Button
                  type="button"
                  size="xs"
                  variant="outline"
                  disabled={unresolvedQuery.isFetching}
                  onClick={() => void unresolvedQuery.refetch()}
                >
                  {t('payments.refundGuard.refresh')}
                </Button>
              </div>
            )}
            {storageError && refundTarget && (
              <div
                role="alert"
                className="rounded-md border border-destructive/40 bg-destructive/10 p-3 text-xs space-y-2"
              >
                <p className="font-medium">{t('payments.refundGuard.storageError')}</p>
                <Button
                  type="button"
                  size="xs"
                  variant="outline"
                  onClick={() => {
                    syncRecoveryFromStorage(refundTarget.id)
                    void unresolvedQuery.refetch()
                  }}
                >
                  {t('payments.refundGuard.retryStorage')}
                </Button>
              </div>
            )}
            {unresolvedQuery.isSuccess && (unresolvedQuery.data.hasUnresolvedRefunds || unresolvedQuery.data.unresolvedRefunds.length > 0) && (
              <div
                role="alert"
                className="rounded-md border border-amber-500/40 bg-amber-500/10 p-3 text-xs space-y-2"
              >
                <p className="font-medium">
                  {t('payments.refundGuard.unresolvedBanner', {
                    count: Math.max(unresolvedQuery.data.unresolvedCount, unresolvedQuery.data.unresolvedRefunds.length),
                  })}
                </p>
                <div className="space-y-2">
                  {unresolvedQuery.data.unresolvedRefunds.map((item) => (
                    <div key={item.id} className="rounded border border-amber-500/30 p-2 space-y-1">
                      <p className="font-medium">
                        {item.status} — {item.amount.toFixed(2)} {item.currency} — {item.reason}
                      </p>
                      <p className="font-mono text-[11px] opacity-80">ID: {item.id}</p>
                      <Button
                        type="button"
                        size="xs"
                        variant="outline"
                        disabled={confirmRefund.isPending}
                        onClick={() => void handleVerifyUnresolvedRefund(item.id)}
                      >
                        {confirmRefund.isPending && <Spinner className="me-1 size-3.5" />}
                        {t('payments.verify')}
                      </Button>
                    </div>
                  ))}
                </div>
              </div>
            )}
            {recoveryRecord &&
              refundTarget &&
              recoveryRecord.paymentId === refundTarget.id &&
              !submissionInFlight &&
              recoveryRecord.localState !== 'Submitting' && (
              <div
                role="alert"
                className="rounded-md border border-amber-500/40 bg-amber-500/10 p-3 text-xs space-y-2"
              >
                <p className="font-medium">{t('payments.refundGuard.transportUncertain')}</p>
                <p className="text-[11px] opacity-80">
                  {t('payments.refundGuard.originalRequest')}: {recoveryRecord.amount} — {recoveryRecord.reason}
                </p>
                {recoveryRecord.refundId && (
                  <p className="font-mono text-[11px] opacity-80">ID: {recoveryRecord.refundId}</p>
                )}
                <div className="flex items-center gap-2">
                  <Button
                    type="button"
                    size="xs"
                    variant="outline"
                    disabled={executeRefund.isPending}
                    onClick={() => void handleRecoverOriginalSubmission()}
                  >
                    {executeRefund.isPending && <Spinner className="me-1 size-3.5" />}
                    {t('payments.refundGuard.recoverOriginal')}
                  </Button>
                  <Button
                    type="button"
                    size="xs"
                    variant="ghost"
                    disabled={unresolvedQuery.isFetching}
                    onClick={() => void unresolvedQuery.refetch()}
                  >
                    {t('payments.refundGuard.refresh')}
                  </Button>
                </div>
              </div>
            )}
            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                onClick={() => setRefundTarget(null)}
              >
                {t('invoices.cancel')}
              </Button>
              <Button type="submit" disabled={!canSubmitNewRefund}>
                {(submissionInFlight || executeRefund.isPending) && <Spinner className="me-1.5 size-4" />}
                {t('invoices.submit')}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      <Dialog open={!!disputeTarget} onOpenChange={(o) => !o && setDisputeTarget(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t('payments.openDispute')} — {disputeTarget?.internalReference}</DialogTitle>
          </DialogHeader>
          <form onSubmit={handleDispute} className="space-y-4">
            <div className="space-y-1.5">
              <Label htmlFor="dispute-provider-id">{t('payments.disputeId')}</Label>
              <Input id="dispute-provider-id" value={disputeId} onChange={(e) => setDisputeId(e.target.value)} required />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="dispute-amount">{t('invoices.amount')}</Label>
              <Input id="dispute-amount" type="number" step="0.01" value={disputedAmount} onChange={(e) => setDisputedAmount(e.target.value)} required />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="dispute-fee">{t('payments.chargebackFee')}</Label>
              <Input id="dispute-fee" type="number" step="0.01" value={chargebackFee} onChange={(e) => setChargebackFee(e.target.value)} required />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="dispute-reason">{t('invoices.reason')}</Label>
              <Input id="dispute-reason" value={disputeReason} onChange={(e) => setDisputeReason(e.target.value)} required />
            </div>
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setDisputeTarget(null)}>{t('invoices.cancel')}</Button>
              <Button type="submit" disabled={openDispute.isPending}>
                {openDispute.isPending && <Spinner className="me-1.5 size-4" />}
                {t('invoices.submit')}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </div>
  )
}
