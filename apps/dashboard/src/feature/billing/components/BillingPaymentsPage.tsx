import * as React from 'react'
import { useTranslation } from 'react-i18next'
import { RotateCcwIcon, ShieldAlertIcon, CheckCircle2Icon } from 'lucide-react'
import PageHeader from '#/components/layout/PageHeader'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Card, CardContent } from '#/components/ui/card'
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle } from '#/components/ui/dialog'
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '#/components/ui/table'
import { useBillingMutations, useBillingPayments } from '../hooks/use-billing'
import type { BillingPaymentListItem } from '../billing-types'

export function BillingPaymentsPage() {
  const { t } = useTranslation('billing')
  const [pageNumber, setPageNumber] = React.useState(1)
  const [search, setSearch] = React.useState('')
  const { data, isLoading } = useBillingPayments({ pageNumber, pageSize: 15, search: search || undefined })
  const { verifyPayment, executeRefund, openDispute } = useBillingMutations()

  const [refundTarget, setRefundTarget] = React.useState<BillingPaymentListItem | null>(null)
  const [refundAmount, setRefundAmount] = React.useState('')
  const [refundReason, setRefundReason] = React.useState('')
  const [refundIdempotencyKey, setRefundIdempotencyKey] = React.useState('')

  const createRefundKey = () =>
    typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
      ? `refund-${crypto.randomUUID()}`
      : `refund-${Date.now()}-${Math.random().toString(36).slice(2, 10)}`

  const [disputeTarget, setDisputeTarget] = React.useState<BillingPaymentListItem | null>(null)
  const [disputeId, setDisputeId] = React.useState('')
  const [disputedAmount, setDisputedAmount] = React.useState('')
  const [chargebackFee, setChargebackFee] = React.useState('0')
  const [disputeReason, setDisputeReason] = React.useState('')

  const handleRefund = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!refundTarget) return
    const key = refundIdempotencyKey || createRefundKey()
    if (!refundIdempotencyKey) {
      setRefundIdempotencyKey(key)
    }
    try {
      await executeRefund.mutateAsync({
        paymentId: refundTarget.id,
        amount: Number(refundAmount),
        reason: refundReason,
        invoiceId: refundTarget.invoiceId,
        idempotencyKey: key,
      })
      setRefundTarget(null)
      setRefundAmount('')
      setRefundReason('')
      setRefundIdempotencyKey('')
    } catch {
      // Preserve dialog state and refundIdempotencyKey for retry; error toast is shown by mutation onError.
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

      <Card>
        <CardContent className="pt-6 space-y-4">
          <Input
            className="max-w-xs"
            placeholder={t('payments.reference')}
            value={search}
            onChange={(e) => { setSearch(e.target.value); setPageNumber(1) }}
          />

          <div className="rounded-md border overflow-x-auto">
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
                  <TableHead />
                </TableRow>
              </TableHeader>
              <TableBody>
                {isLoading ? (
                  <TableRow><TableCell colSpan={8} className="text-center py-6">{t('common.loading')}</TableCell></TableRow>
                ) : !data?.items.length ? (
                  <TableRow><TableCell colSpan={8} className="text-center py-6">{t('common.empty')}</TableCell></TableRow>
                ) : (
                  data.items.map((p) => (
                    <TableRow key={p.id}>
                      <TableCell className="font-mono text-xs">{p.internalReference}</TableCell>
                      <TableCell>{p.tenantName}</TableCell>
                      <TableCell className="font-mono text-xs">{p.invoiceNumber ?? '—'}</TableCell>
                      <TableCell>{p.manualPaymentMethod ?? p.gatewayKey}</TableCell>
                      <TableCell><Badge variant={p.status === 'Succeeded' ? 'default' : 'secondary'}>{p.status}</Badge></TableCell>
                      <TableCell>{p.amount.toFixed(2)} {p.currency}</TableCell>
                      <TableCell>{p.refundedAmount.toFixed(2)} {p.currency}</TableCell>
                      <TableCell>
                        <div className="flex items-center gap-1.5">
                          {(p.status === 'Pending' || p.status === 'Unknown') && p.workflowType !== 'Manual' && (
                            <Button size="xs" variant="outline" onClick={() => verifyPayment.mutate(p.id)}>
                              <CheckCircle2Icon className="size-3.5 me-1" />
                              {t('payments.verify')}
                            </Button>
                          )}
                          {(p.status === 'Succeeded' || p.status === 'PartiallyRefunded') && p.amount - p.refundedAmount > 0 && (
                            <Button
                              size="xs"
                              variant="outline"
                              onClick={() => {
                                setRefundTarget(p)
                                setRefundAmount((p.amount - p.refundedAmount).toString())
                                setRefundReason('')
                                setRefundIdempotencyKey(createRefundKey())
                              }}
                            >
                              <RotateCcwIcon className="size-3.5 me-1" />
                              {t('payments.refund')}
                            </Button>
                          )}
                          {p.status === 'Succeeded' && (
                            <Button
                              size="xs"
                              variant="ghost"
                              onClick={() => {
                                setDisputeTarget(p)
                                setDisputedAmount(p.amount.toString())
                              }}
                            >
                              <ShieldAlertIcon className="size-3.5 me-1" />
                              {t('payments.openDispute')}
                            </Button>
                          )}
                        </div>
                      </TableCell>
                    </TableRow>
                  ))
                )}
              </TableBody>
            </Table>
          </div>
        </CardContent>
      </Card>

      <Dialog open={!!refundTarget} onOpenChange={(o) => {
        if (!o) {
          setRefundTarget(null)
          setRefundIdempotencyKey('')
        }
      }}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t('payments.refund')} — {refundTarget?.internalReference}</DialogTitle>
          </DialogHeader>
          <form onSubmit={handleRefund} className="space-y-4">
            <div className="space-y-1.5">
              <Label>{t('invoices.amount')}</Label>
              <Input
                type="number"
                step="0.01"
                value={refundAmount}
                onChange={(e) => {
                  setRefundAmount(e.target.value)
                  setRefundIdempotencyKey(createRefundKey())
                }}
                required
              />
            </div>
            <div className="space-y-1.5">
              <Label>{t('invoices.reason')}</Label>
              <Input
                value={refundReason}
                onChange={(e) => {
                  setRefundReason(e.target.value)
                  setRefundIdempotencyKey(createRefundKey())
                }}
                minLength={5}
                required
              />
            </div>
            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                onClick={() => {
                  setRefundTarget(null)
                  setRefundIdempotencyKey('')
                }}
              >
                {t('invoices.cancel')}
              </Button>
              <Button type="submit" disabled={executeRefund.isPending}>{t('invoices.submit')}</Button>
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
              <Label>{t('payments.disputeId')}</Label>
              <Input value={disputeId} onChange={(e) => setDisputeId(e.target.value)} required />
            </div>
            <div className="space-y-1.5">
              <Label>{t('invoices.amount')}</Label>
              <Input type="number" step="0.01" value={disputedAmount} onChange={(e) => setDisputedAmount(e.target.value)} required />
            </div>
            <div className="space-y-1.5">
              <Label>{t('payments.chargebackFee')}</Label>
              <Input type="number" step="0.01" value={chargebackFee} onChange={(e) => setChargebackFee(e.target.value)} required />
            </div>
            <div className="space-y-1.5">
              <Label>{t('invoices.reason')}</Label>
              <Input value={disputeReason} onChange={(e) => setDisputeReason(e.target.value)} required />
            </div>
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setDisputeTarget(null)}>{t('invoices.cancel')}</Button>
              <Button type="submit" disabled={openDispute.isPending}>{t('invoices.submit')}</Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </div>
  )
}
