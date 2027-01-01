import * as React from 'react'
import { useSearch } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import { CheckCircle2Icon, ScaleIcon, ShieldAlertIcon, WalletIcon, XCircleIcon } from 'lucide-react'
import PageHeader from '#/components/layout/PageHeader'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { SummaryCards } from '#/components/ui/summary-cards'
import { ResponsiveRowActions } from '#/components/ui/responsive-row-actions'
import type { RowActionItem } from '#/components/ui/responsive-row-actions'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import { Skeleton } from '#/components/ui/skeleton'
import { Spinner } from '#/components/ui/spinner'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '#/components/ui/table'
import {
  useBillingDisputeAccountingContext,
  useBillingDisputes,
  useBillingDisputesSummary,
  useBillingMutations,
} from '../hooks/use-billing'
import type {
  DisputeAccountingEvidenceSource,
  DisputeReversalAccountingMode,
  PaymentDisputeItem,
} from '../billing-types'
import { validateBillingDisputesSearch } from '../utils/billing-route-search'

type DialogMode = 'resolveLost' | 'correctAccounting'

export function BillingDisputesPage() {
  const { t } = useTranslation('billing')
  const rawSearch = useSearch({ strict: false })
  const validatedSearch = React.useMemo(
    () => validateBillingDisputesSearch(rawSearch),
    [rawSearch],
  )
  const environmentFilter = validatedSearch.environment
  const statusFilter = validatedSearch.status
  const currencyFilter = validatedSearch.currency
  const [pageNumber] = React.useState(1)
  const { data, isLoading } = useBillingDisputes({
    pageNumber,
    pageSize: 20,
    status: statusFilter,
    environment: environmentFilter,
  })
  const { data: summary, isLoading: summaryLoading, isError: summaryError } = useBillingDisputesSummary(
    environmentFilter || currencyFilter
      ? { environment: environmentFilter, currency: currencyFilter }
      : undefined,
  )
  const { resolveDispute, correctDisputeAccounting, restoreDisputeEntitlement } = useBillingMutations()

  const [activeDispute, setActiveDispute] = React.useState<PaymentDisputeItem | null>(null)
  const [dialogMode, setDialogMode] = React.useState<DialogMode>('resolveLost')

  const [accountingMode, setAccountingMode] = React.useState<DisputeReversalAccountingMode>('Unclassified')
  const [evidenceSource, setEvidenceSource] = React.useState<DisputeAccountingEvidenceSource>('None')
  const [evidenceReference, setEvidenceReference] = React.useState('')
  const [justification, setJustification] = React.useState('')
  const [selectedTarget, setSelectedTarget] = React.useState('')
  const [overlapAmount, setOverlapAmount] = React.useState('')
  const [adminNotes, setAdminNotes] = React.useState('')
  const [restorationReason, setRestorationReason] = React.useState('')
  const [confirmRestoration, setConfirmRestoration] = React.useState(false)

  const contextQuery = useBillingDisputeAccountingContext(activeDispute?.id ?? null)
  const ctx = contextQuery.data

  const openDialog = (dispute: PaymentDisputeItem, mode: DialogMode) => {
    setActiveDispute(dispute)
    setDialogMode(mode)
    const initialMode: DisputeReversalAccountingMode =
      mode === 'correctAccounting'
        ? dispute.reversalAccountingMode && dispute.reversalAccountingMode !== 'Unclassified'
          ? dispute.reversalAccountingMode
          : 'Independent'
        : 'Unclassified'
    setAccountingMode(initialMode)
    setEvidenceSource(dispute.accountingEvidenceSource ?? 'None')
    setEvidenceReference(dispute.accountingEvidenceReference ?? '')
    setJustification(dispute.accountingJustification ?? '')
    if (dispute.overlappingRefundId) {
      setSelectedTarget(`refund:${dispute.overlappingRefundId}`)
    } else if (dispute.overlappingDisputeId) {
      setSelectedTarget(`dispute:${dispute.overlappingDisputeId}`)
    } else {
      setSelectedTarget('')
    }
    setOverlapAmount(dispute.overlappingAmount != null ? String(dispute.overlappingAmount) : '')
    setAdminNotes(dispute.adminNotes ?? '')
    setRestorationReason('')
    setConfirmRestoration(false)
  }

  const closeDialog = () => {
    setActiveDispute(null)
  }

  const requiresEvidence =
    dialogMode === 'correctAccounting' ||
    accountingMode === 'OverlapsExistingReversal' ||
    (accountingMode === 'Independent' && Boolean(ctx?.requiresEvidenceForClassification))

  const selectedTargetInfo = React.useMemo(() => {
    if (!ctx || !selectedTarget) return null
    if (selectedTarget.startsWith('refund:')) {
      const id = selectedTarget.slice('refund:'.length)
      const r = ctx.confirmedRefunds.find((x) => x.refundId === id)
      return r ? { kind: 'refund' as const, id: r.refundId, remaining: r.remainingOverlappableAmount } : null
    }
    if (selectedTarget.startsWith('dispute:')) {
      const id = selectedTarget.slice('dispute:'.length)
      const d = ctx.otherLostDisputes.find((x) => x.disputeId === id && x.isOverlapTargetEligible)
      return d ? { kind: 'dispute' as const, id: d.disputeId, remaining: d.remainingOverlappableAmount } : null
    }
    return null
  }, [ctx, selectedTarget])

  const maxAllowedOverlap = React.useMemo(() => {
    if (!activeDispute || !selectedTargetInfo) return 0
    return Math.min(activeDispute.disputedAmount, selectedTargetInfo.remaining)
  }, [activeDispute, selectedTargetInfo])

  const validationError = React.useMemo(() => {
    if (!activeDispute || !ctx) return null
    if (requiresEvidence) {
      const refLen = evidenceReference.trim().length
      const justLen = justification.trim().length
      if (evidenceSource === 'None' || refLen < 6 || justLen < 5) {
        return t('disputes.dialog.validationError.evidenceRequired')
      }
    }
    if (accountingMode === 'OverlapsExistingReversal') {
      if (!selectedTargetInfo) {
        return t('disputes.dialog.validationError.targetRequired')
      }
      if (overlapAmount.trim().length > 0) {
        const parsed = Number(overlapAmount)
        if (!Number.isFinite(parsed) || parsed <= 0 || parsed > maxAllowedOverlap) {
          return t('disputes.dialog.validationError.amountInvalid', {
            max: maxAllowedOverlap.toFixed(2),
            currency: activeDispute.currency,
          })
        }
      }
    }
    return null
  }, [
    activeDispute,
    ctx,
    requiresEvidence,
    evidenceSource,
    evidenceReference,
    justification,
    accountingMode,
    selectedTargetInfo,
    overlapAmount,
    maxAllowedOverlap,
    t,
  ])

  const handleSubmit = async () => {
    if (!activeDispute || !ctx || validationError) return

    const overlappingRefundId =
      accountingMode === 'OverlapsExistingReversal' && selectedTargetInfo?.kind === 'refund'
        ? selectedTargetInfo.id
        : null
    const overlappingDisputeId =
      accountingMode === 'OverlapsExistingReversal' && selectedTargetInfo?.kind === 'dispute'
        ? selectedTargetInfo.id
        : null
    const parsedOverlapAmount =
      accountingMode === 'OverlapsExistingReversal' && overlapAmount.trim().length > 0
        ? Number(overlapAmount)
        : null

    if (dialogMode === 'resolveLost') {
      await resolveDispute.mutateAsync({
        id: activeDispute.id,
        won: false,
        adminNotes: adminNotes.trim() || undefined,
        reversalAccountingMode: accountingMode,
        overlappingRefundId,
        overlappingDisputeId,
        overlappingAmount: parsedOverlapAmount,
        evidenceSource: requiresEvidence ? evidenceSource : 'None',
        evidenceReference: requiresEvidence ? evidenceReference.trim() : null,
        justification: requiresEvidence ? justification.trim() : null,
      })
    } else {
      if (accountingMode === 'Unclassified') return
      await correctDisputeAccounting.mutateAsync({
        id: activeDispute.id,
        expectedConcurrencyStamp: ctx.dispute.concurrencyStamp,
        reversalAccountingMode: accountingMode,
        evidenceSource,
        evidenceReference: evidenceReference.trim(),
        justification: justification.trim(),
        overlappingRefundId,
        overlappingDisputeId,
        overlappingAmount: parsedOverlapAmount,
      })
    }

    closeDialog()
  }

  const isSubmitting =
    resolveDispute.isPending || correctDisputeAccounting.isPending || restoreDisputeEntitlement.isPending

  return (
    <div className="space-y-6">
      <PageHeader
        title={t('disputes.title')}
        description={t('disputes.subtitle')}
        actions={
          currencyFilter || environmentFilter ? (
            <div className="flex flex-wrap items-center gap-2">
              {currencyFilter && (
                <Badge variant="outline" data-testid="disputes-currency-scope-notice" className="text-xs text-muted-foreground">
                  {t('common.currencySummaryOnlyNotice', {
                    defaultValue: `Summary filtered by ${currencyFilter} · List shows all currencies`,
                    currency: currencyFilter,
                  })}
                </Badge>
              )}
              {environmentFilter && (
                <Badge
                  variant="outline"
                  data-testid="disputes-environment-filter"
                  className={
                    environmentFilter === 'Test'
                      ? 'border-amber-500/50 bg-amber-500/15 text-amber-800 dark:text-amber-300'
                      : ''
                  }
                >
                  {environmentFilter}
                </Badge>
              )}
            </div>
          ) : undefined
        }
      />

      <SummaryCards
        isLoading={summaryLoading}
        isError={summaryError}
        items={[
          {
            key: 'open',
            label: t('disputes.summary.open'),
            value: summary?.openCount,
            icon: ShieldAlertIcon,
            tone: 'warning',
          },
          {
            key: 'won',
            label: t('disputes.summary.won'),
            value: summary?.wonCount,
            icon: CheckCircle2Icon,
            tone: 'success',
          },
          {
            key: 'lost',
            label: t('disputes.summary.lost'),
            value: summary?.lostCount,
            icon: XCircleIcon,
            tone: 'destructive',
          },
          {
            key: 'fees',
            label: t('disputes.summary.totalFees'),
            value: summary
              ? `${summary.totalFees.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })} ${summary.currency}`
              : undefined,
            dir: 'ltr',
            icon: WalletIcon,
            tone: 'primary',
          },
        ]}
      />
      <div className="@container/table min-w-0 overflow-hidden rounded-xl border border-border bg-card shadow-xs">
        <Table>
          <TableHeader>
            <TableRow>
                  <TableHead>{t('disputes.disputeId')}</TableHead>
                  <TableHead>{t('disputes.tenant')}</TableHead>
                  <TableHead>{t('disputes.amount')}</TableHead>
                  <TableHead>{t('disputes.fee')}</TableHead>
                  <TableHead>{t('disputes.status')}</TableHead>
                  <TableHead>{t('disputes.accounting')}</TableHead>
                  <TableHead>{t('disputes.reason')}</TableHead>
                  <TableHead className="w-px whitespace-nowrap text-end">{t('invoices.actions')}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {isLoading ? (
                  Array.from({ length: 5 }).map((_, idx) => (
                    <TableRow key={`sk-${idx}`}>
                      <TableCell><Skeleton className="h-4 w-28" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-32" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-20" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-16" /></TableCell>
                      <TableCell><Skeleton className="h-5 w-20 rounded-full" /></TableCell>
                      <TableCell><Skeleton className="h-5 w-24 rounded-full" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-36" /></TableCell>
                      <TableCell className="text-end"><Skeleton className="ms-auto h-7 w-24 rounded-md" /></TableCell>
                    </TableRow>
                  ))
                ) : !data?.items.length ? (
                  <TableRow>
                    <TableCell colSpan={8} className="py-14 text-center">
                      <div className="mx-auto flex max-w-sm flex-col items-center gap-2">
                        <div className="flex size-12 items-center justify-center rounded-full bg-muted text-muted-foreground">
                          <ShieldAlertIcon className="size-6" />
                        </div>
                        <p className="text-sm font-medium text-foreground">{t('common.empty')}</p>
                        <p className="text-xs text-muted-foreground">{t('disputes.subtitle')}</p>
                      </div>
                    </TableCell>
                  </TableRow>
                ) : (
                  data.items.map((d) => {
                    const mode = d.reversalAccountingMode ?? 'Unclassified'
                    const statusVariant =
                      d.status === 'Won'
                        ? 'default'
                        : d.status === 'Lost'
                          ? 'destructive'
                          : 'secondary'
                    return (
                      <TableRow key={d.id}>
                        <TableCell className="whitespace-nowrap">
                          <span className="font-mono text-xs" dir="ltr">{d.providerDisputeId}</span>
                        </TableCell>
                        <TableCell className="font-medium whitespace-nowrap">{d.tenantName}</TableCell>
                        <TableCell className="whitespace-nowrap">
                          <span className="tabular-nums" dir="ltr">{d.disputedAmount.toFixed(2)} {d.currency}</span>
                        </TableCell>
                        <TableCell className="whitespace-nowrap">
                          <span className="tabular-nums" dir="ltr">{d.chargebackFeeAmount.toFixed(2)} {d.currency}</span>
                        </TableCell>
                        <TableCell className="whitespace-nowrap">
                          <Badge variant={statusVariant}>
                            {t(`disputes.statuses.${d.status}`, { defaultValue: d.status })}
                          </Badge>
                        </TableCell>
                        <TableCell className="whitespace-nowrap">
                          <div className="flex flex-col items-start gap-1">
                            <Badge variant={mode === 'Unclassified' && d.status === 'Lost' ? 'outline' : 'secondary'}>
                              {t(`disputes.modes.${mode}`)}
                            </Badge>
                            {d.accountingEvidenceReference && (
                              <span className="font-mono text-[11px] text-muted-foreground" dir="ltr">
                                {d.accountingEvidenceReference}
                              </span>
                            )}
                          </div>
                        </TableCell>
                        <TableCell className="max-w-xs truncate">{d.reason}</TableCell>
                        <TableCell className="text-end">
                          <ResponsiveRowActions
                            menuLabel={t('invoices.actions')}
                            actions={[
                              {
                                id: 'mark-won',
                                label: t('disputes.markWon'),
                                icon: CheckCircle2Icon,
                                priority: 1,
                                visible: d.status === 'Opened' || d.status === 'UnderReview',
                                onSelect: () => resolveDispute.mutate({ id: d.id, won: true }),
                              },
                              {
                                id: 'mark-lost',
                                label: t('disputes.markLost'),
                                icon: XCircleIcon,
                                variant: 'destructive',
                                priority: 2,
                                visible: d.status === 'Opened' || d.status === 'UnderReview',
                                onSelect: () => openDialog(d, 'resolveLost'),
                              },
                              {
                                id: 'review-accounting',
                                label: t('disputes.reviewAccounting'),
                                icon: ScaleIcon,
                                priority: 1,
                                visible: d.status === 'Lost',
                                onSelect: () => openDialog(d, 'correctAccounting'),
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

      <Dialog open={Boolean(activeDispute)} onOpenChange={(open) => !open && closeDialog()}>
        <DialogContent className="w-[min(96vw,42rem)] max-w-[min(96vw,42rem)] max-h-[90vh] overflow-y-auto">
          <DialogHeader>
            <DialogTitle>
              {dialogMode === 'resolveLost' ? t('disputes.dialog.resolveTitle') : t('disputes.dialog.correctTitle')}
            </DialogTitle>
            <DialogDescription>
              {dialogMode === 'resolveLost'
                ? t('disputes.dialog.resolveDescription')
                : t('disputes.dialog.correctDescription')}
            </DialogDescription>
          </DialogHeader>

          {contextQuery.isLoading ? (
            <div className="py-6 text-sm text-muted-foreground">{t('disputes.dialog.loadingContext')}</div>
          ) : contextQuery.isError || !ctx ? (
            <div className="py-4 space-y-3">
              <p className="text-sm text-destructive">{t('disputes.dialog.contextError')}</p>
              <Button size="sm" variant="outline" onClick={() => contextQuery.refetch()}>
                {t('disputes.dialog.retry')}
              </Button>
            </div>
          ) : (
            <div className="space-y-4">
              <div className="rounded-md border p-3 text-sm space-y-2 bg-muted/30">
                <div className="flex flex-wrap justify-between gap-2">
                  <span>
                    <strong>{t('disputes.dialog.paymentSummary')}:</strong>{' '}
                    {ctx.paymentAmount.toFixed(2)} {ctx.dispute.currency} ({ctx.paymentStatus})
                  </span>
                  <span className="font-mono text-xs">{ctx.dispute.providerDisputeId}</span>
                </div>
                {ctx.relatedInvoices.length > 0 && (
                  <div>
                    <p className="font-medium text-xs text-muted-foreground mb-1">{t('disputes.dialog.relatedInvoices')}</p>
                    <ul className="space-y-1 text-xs">
                      {ctx.relatedInvoices.map((inv) => (
                        <li key={inv.invoiceId} className="flex justify-between gap-2">
                          <span className="font-mono">{inv.invoiceNumber} ({inv.purpose})</span>
                          <span>
                            {inv.allocatedPaymentAmount.toFixed(2)} / {inv.total.toFixed(2)} {ctx.dispute.currency}
                            {inv.subscriptionStatus ? ` · ${inv.subscriptionStatus}` : ''}
                          </span>
                        </li>
                      ))}
                    </ul>
                  </div>
                )}
              </div>

              {ctx.openDiscrepancies.length > 0 && (
                <div className="rounded-md border border-amber-500/40 bg-amber-500/10 p-3 space-y-1">
                  <p className="text-xs font-semibold">{t('disputes.dialog.openDiscrepancies')}</p>
                  {ctx.openDiscrepancies.map((disc) => (
                    <p key={disc.discrepancyId} className="text-xs">
                      [{disc.discrepancyType}] {disc.summary}
                    </p>
                  ))}
                </div>
              )}

              {ctx.requiresEvidenceForClassification && (
                <div className="rounded-md border border-blue-500/30 bg-blue-500/10 p-2.5 text-xs">
                  {t('disputes.dialog.evidenceRequiredNotice')}
                </div>
              )}

              <div className="space-y-3">
                <div className="space-y-1.5">
                  <Label htmlFor="dispute-accounting-mode">{t('disputes.dialog.modeLabel')}</Label>
                  <select
                    id="dispute-accounting-mode"
                    className="w-full rounded-md border bg-background px-3 py-2 text-sm"
                    value={accountingMode}
                    onChange={(e) => setAccountingMode(e.target.value as DisputeReversalAccountingMode)}
                  >
                    {dialogMode === 'resolveLost' && (
                      <option value="Unclassified">{t('disputes.modes.Unclassified')}</option>
                    )}
                    <option value="Independent">{t('disputes.modes.Independent')}</option>
                    <option value="OverlapsExistingReversal">{t('disputes.modes.OverlapsExistingReversal')}</option>
                  </select>
                </div>

                {accountingMode === 'OverlapsExistingReversal' && (
                  <>
                    <div className="space-y-1.5">
                      <Label htmlFor="dispute-overlap-target">{t('disputes.dialog.overlapTargetLabel')}</Label>
                      <select
                        id="dispute-overlap-target"
                        className="w-full rounded-md border bg-background px-3 py-2 text-sm"
                        value={selectedTarget}
                        onChange={(e) => setSelectedTarget(e.target.value)}
                      >
                        <option value="">{t('disputes.dialog.selectTarget')}</option>
                        {ctx.confirmedRefunds
                          .filter((r) => r.remainingOverlappableAmount > 0)
                          .map((r) => (
                            <option key={r.refundId} value={`refund:${r.refundId}`}>
                              {t('disputes.dialog.refundTargetOption', {
                                amount: r.amount.toFixed(2),
                                currency: ctx.dispute.currency,
                                remaining: r.remainingOverlappableAmount.toFixed(2),
                              })}
                            </option>
                          ))}
                        {ctx.otherLostDisputes
                          .filter((d) => d.isOverlapTargetEligible)
                          .map((d) => (
                            <option key={d.disputeId} value={`dispute:${d.disputeId}`}>
                              {t('disputes.dialog.disputeTargetOption', {
                                id: d.providerDisputeId,
                                amount: d.disputedAmount.toFixed(2),
                                currency: ctx.dispute.currency,
                                remaining: d.remainingOverlappableAmount.toFixed(2),
                              })}
                            </option>
                          ))}
                      </select>
                    </div>

                    <div className="space-y-1.5">
                      <Label htmlFor="dispute-overlap-amount">{t('disputes.dialog.overlapAmountLabel')}</Label>
                      <Input
                        id="dispute-overlap-amount"
                        type="number"
                        step="0.01"
                        min="0.01"
                        max={maxAllowedOverlap > 0 ? maxAllowedOverlap : undefined}
                        value={overlapAmount}
                        onChange={(e) => setOverlapAmount(e.target.value)}
                        placeholder={maxAllowedOverlap > 0 ? maxAllowedOverlap.toFixed(2) : ''}
                      />
                    </div>
                  </>
                )}

                {requiresEvidence && (
                  <>
                    <div className="space-y-1.5">
                      <Label htmlFor="dispute-evidence-source">{t('disputes.dialog.evidenceSourceLabel')}</Label>
                      <select
                        id="dispute-evidence-source"
                        className="w-full rounded-md border bg-background px-3 py-2 text-sm"
                        value={evidenceSource}
                        onChange={(e) => setEvidenceSource(e.target.value as DisputeAccountingEvidenceSource)}
                      >
                        <option value="None">{t('disputes.evidenceSources.None')}</option>
                        <option value="ProviderSettlementReport">
                          {t('disputes.evidenceSources.ProviderSettlementReport')}
                        </option>
                        <option value="BankChargebackNotice">
                          {t('disputes.evidenceSources.BankChargebackNotice')}
                        </option>
                        <option value="AcquirerLedgerReference">
                          {t('disputes.evidenceSources.AcquirerLedgerReference')}
                        </option>
                      </select>
                    </div>

                    <div className="space-y-1.5">
                      <Label htmlFor="dispute-evidence-ref">{t('disputes.dialog.evidenceReferenceLabel')}</Label>
                      <Input
                        id="dispute-evidence-ref"
                        value={evidenceReference}
                        onChange={(e) => setEvidenceReference(e.target.value)}
                        placeholder={t('disputes.dialog.evidenceReferencePlaceholder')}
                      />
                    </div>

                    <div className="space-y-1.5">
                      <Label htmlFor="dispute-justification">{t('disputes.dialog.justificationLabel')}</Label>
                      <Input
                        id="dispute-justification"
                        value={justification}
                        onChange={(e) => setJustification(e.target.value)}
                        placeholder={t('disputes.dialog.justificationPlaceholder')}
                      />
                    </div>
                  </>
                )}

                {dialogMode === 'resolveLost' && (
                  <div className="space-y-1.5">
                    <Label htmlFor="dispute-admin-notes">{t('disputes.dialog.adminNotesLabel')}</Label>
                    <Input
                      id="dispute-admin-notes"
                      value={adminNotes}
                      onChange={(e) => setAdminNotes(e.target.value)}
                    />
                  </div>
                )}

                {requiresEvidence && (
                  <p className="text-[11px] text-muted-foreground">
                    {t('disputes.dialog.attestationNotice')}
                  </p>
                )}

                {validationError && (
                  <p className="text-xs text-destructive">{validationError}</p>
                )}
              </div>

              {dialogMode === 'correctAccounting' &&
                ctx.relatedInvoices.some((inv) => inv.subscriptionId && (inv.isEligibleForManualRestoration || inv.restorationIneligibilityReason)) && (
                  <div className="rounded-md border p-3 space-y-3">
                    <p className="text-xs font-semibold">{t('disputes.dialog.restoration.title')}</p>
                    <p className="text-xs text-muted-foreground">{t('disputes.dialog.restoration.description')}</p>
                    {ctx.relatedInvoices
                      .filter((inv) => inv.subscriptionId)
                      .map((inv) =>
                        inv.isEligibleForManualRestoration && inv.subscriptionConcurrencyStamp ? (
                          <div key={inv.invoiceId} className="space-y-2 border-t pt-2">
                            <p className="text-xs font-mono">
                              {inv.invoiceNumber} · {inv.subscriptionStatus}
                            </p>
                            <div className="space-y-1">
                              <Label htmlFor={`restore-reason-${inv.invoiceId}`}>
                                {t('disputes.dialog.restoration.reasonLabel')}
                              </Label>
                              <Input
                                id={`restore-reason-${inv.invoiceId}`}
                                value={restorationReason}
                                onChange={(e) => setRestorationReason(e.target.value)}
                                placeholder={t('disputes.dialog.restoration.reasonPlaceholder')}
                              />
                            </div>
                            <label className="flex items-start gap-2 text-xs">
                              <input
                                type="checkbox"
                                checked={confirmRestoration}
                                onChange={(e) => setConfirmRestoration(e.target.checked)}
                              />
                              <span>{t('disputes.dialog.restoration.confirmLabel')}</span>
                            </label>
                            <Button
                              size="sm"
                              variant="outline"
                              disabled={
                                isSubmitting ||
                                restorationReason.trim().length < 5 ||
                                !confirmRestoration
                              }
                              onClick={async () => {
                                await restoreDisputeEntitlement.mutateAsync({
                                  id: activeDispute!.id,
                                  subscriptionId: inv.subscriptionId!,
                                  invoiceId: inv.invoiceId,
                                  expectedSubscriptionConcurrencyStamp: inv.subscriptionConcurrencyStamp!,
                                  reason: restorationReason.trim(),
                                  confirmRestoration: true,
                                })
                                closeDialog()
                              }}
                            >
                              {t('disputes.dialog.restoration.submit')}
                            </Button>
                          </div>
                        ) : inv.restorationIneligibilityReason ? (
                          <p key={inv.invoiceId} className="text-xs text-muted-foreground">
                            {inv.invoiceNumber}: {t('disputes.dialog.restoration.ineligibleLabel')} — {inv.restorationIneligibilityReason}
                          </p>
                        ) : null,
                      )}
                  </div>
                )}

              {dialogMode === 'correctAccounting' && (
                <div className="rounded-md border p-3 space-y-2">
                  <p className="text-xs font-semibold">{t('disputes.dialog.historyTitle')}</p>
                  {ctx.accountingHistory.length === 0 ? (
                    <p className="text-xs text-muted-foreground">{t('disputes.dialog.noHistory')}</p>
                  ) : (
                    <ul className="space-y-1.5 text-xs">
                      {ctx.accountingHistory.map((h) => (
                        <li key={h.historyId} className="border-b pb-1 last:border-b-0">
                          <div className="flex justify-between">
                            <span>
                              {t(`disputes.modes.${h.previousMode}`)} → {t(`disputes.modes.${h.newMode}`)}
                            </span>
                            <span className="font-mono text-[11px]">{h.evidenceReference}</span>
                          </div>
                          <div className="text-muted-foreground">
                            {h.justification}
                            {h.entitlementEvaluationOutcome ? ` · ${h.entitlementEvaluationOutcome}` : ''}
                          </div>
                        </li>
                      ))}
                    </ul>
                  )}
                </div>
              )}
            </div>
          )}

          <DialogFooter>
            <Button variant="outline" onClick={closeDialog} disabled={isSubmitting}>
              {t('disputes.dialog.cancel')}
            </Button>
            <Button
              variant={dialogMode === 'resolveLost' ? 'destructive' : 'default'}
              onClick={handleSubmit}
              disabled={!ctx || Boolean(validationError) || isSubmitting}
            >
              {isSubmitting && <Spinner className="me-1.5 size-4" />}
              {dialogMode === 'resolveLost'
                ? t('disputes.dialog.submitResolveLost')
                : t('disputes.dialog.submitCorrection')}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  )
}
