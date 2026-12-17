import * as React from 'react'
import { useTranslation } from 'react-i18next'
import { FileDownIcon, Link2Icon, PlusCircleIcon, GiftIcon } from 'lucide-react'
import PageHeader from '#/components/layout/PageHeader'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Card, CardContent } from '#/components/ui/card'
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle } from '#/components/ui/dialog'
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '#/components/ui/select'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '#/components/ui/table'
import { billingApi } from '../api/billing-api'
import { useBillingInvoices, useBillingMutations } from '../hooks/use-billing'
import type { BillingInvoiceListItem } from '../billing-types'

export function BillingInvoicesPage() {
  const { t } = useTranslation('billing')
  const [pageNumber, setPageNumber] = React.useState(1)
  const [search, setSearch] = React.useState('')
  const [statusFilter, setStatusFilter] = React.useState<string>('ALL')
  const { data, isLoading } = useBillingInvoices({
    pageNumber,
    pageSize: 15,
    search: search || undefined,
    status: statusFilter === 'ALL' ? undefined : statusFilter,
  })
  const { recordManualPayment, createPaymentLink, markComplimentary } = useBillingMutations()

  const [manualTarget, setManualTarget] = React.useState<BillingInvoiceListItem | null>(null)
  const [amount, setAmount] = React.useState('')
  const [method, setMethod] = React.useState('BankTransfer')
  const [reference, setReference] = React.useState('')
  const [notes, setNotes] = React.useState('')
  const [proofFile, setProofFile] = React.useState<File | null>(null)

  const [compTarget, setCompTarget] = React.useState<BillingInvoiceListItem | null>(null)
  const [compReason, setCompReason] = React.useState('')

  const handleDownloadPdf = async (inv: BillingInvoiceListItem, lang: 'English' | 'Arabic') => {
    const blob = await billingApi.downloadInvoicePdf(inv.id, lang)
    const url = URL.createObjectURL(blob)
    const a = document.createElement('a')
    a.href = url
    a.download = `${inv.invoiceNumber}-${lang}.pdf`
    a.click()
    URL.revokeObjectURL(url)
  }

  const submitManualPayment = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!manualTarget) return
    const fd = new FormData()
    fd.append('Amount', amount)
    fd.append('Method', method)
    if (reference) fd.append('ExternalReference', reference)
    if (notes) fd.append('Notes', notes)
    if (proofFile) fd.append('Proof', proofFile)
    await recordManualPayment.mutateAsync({ invoiceId: manualTarget.id, formData: fd })
    setManualTarget(null)
    setAmount('')
    setReference('')
    setNotes('')
    setProofFile(null)
  }

  const submitComplimentary = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!compTarget) return
    await markComplimentary.mutateAsync({ invoiceId: compTarget.id, reason: compReason })
    setCompTarget(null)
    setCompReason('')
  }

  return (
    <div className="space-y-6">
      <PageHeader title={t('invoices.title')} description={t('invoices.subtitle')} />

      <Card>
        <CardContent className="pt-6 space-y-4">
          <div className="flex flex-wrap items-center gap-3">
            <Input
              className="max-w-xs"
              placeholder={t('invoices.searchPlaceholder')}
              value={search}
              onChange={(e) => {
                setSearch(e.target.value)
                setPageNumber(1)
              }}
            />
            <Select value={statusFilter} onValueChange={(v) => { if (v) { setStatusFilter(v); setPageNumber(1) } }}>
              <SelectTrigger className="w-[180px]">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="ALL">{t('common.all')}</SelectItem>
                <SelectItem value="Unpaid">Unpaid</SelectItem>
                <SelectItem value="PartiallyPaid">PartiallyPaid</SelectItem>
                <SelectItem value="Paid">Paid</SelectItem>
                <SelectItem value="Overdue">Overdue</SelectItem>
                <SelectItem value="Void">Void</SelectItem>
              </SelectContent>
            </Select>
          </div>

          <div className="rounded-md border overflow-x-auto">
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t('invoices.invoiceNumber')}</TableHead>
                  <TableHead>{t('invoices.tenant')}</TableHead>
                  <TableHead>{t('invoices.status')}</TableHead>
                  <TableHead>{t('invoices.total')}</TableHead>
                  <TableHead>{t('invoices.outstanding')}</TableHead>
                  <TableHead>{t('invoices.actions')}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {isLoading ? (
                  <TableRow>
                    <TableCell colSpan={6} className="text-center py-6 text-muted-foreground">
                      {t('common.loading')}
                    </TableCell>
                  </TableRow>
                ) : !data?.items.length ? (
                  <TableRow>
                    <TableCell colSpan={6} className="text-center py-6 text-muted-foreground">
                      {t('common.empty')}
                    </TableCell>
                  </TableRow>
                ) : (
                  data.items.map((inv) => {
                    const payable = inv.status === 'Unpaid' || inv.status === 'PartiallyPaid' || inv.status === 'Overdue'
                    return (
                      <TableRow key={inv.id}>
                        <TableCell className="font-mono text-xs font-medium">{inv.invoiceNumber}</TableCell>
                        <TableCell>{inv.tenantName}</TableCell>
                        <TableCell>
                          <Badge variant={inv.status === 'Paid' ? 'default' : 'secondary'}>{inv.status}</Badge>
                        </TableCell>
                        <TableCell>{inv.total.toFixed(2)} {inv.currency}</TableCell>
                        <TableCell>{inv.outstandingBalance.toFixed(2)} {inv.currency}</TableCell>
                        <TableCell>
                          <div className="flex flex-wrap items-center gap-1.5">
                            <Button size="xs" variant="outline" onClick={() => handleDownloadPdf(inv, 'English')}>
                              <FileDownIcon className="size-3.5 me-1" />
                              {t('invoices.downloadPdfEn')}
                            </Button>
                            <Button size="xs" variant="outline" onClick={() => handleDownloadPdf(inv, 'Arabic')}>
                              <FileDownIcon className="size-3.5 me-1" />
                              {t('invoices.downloadPdfAr')}
                            </Button>
                            {payable && (
                              <>
                                <Button
                                  size="xs"
                                  onClick={() => {
                                    setManualTarget(inv)
                                    setAmount(inv.outstandingBalance.toString())
                                  }}
                                >
                                  <PlusCircleIcon className="size-3.5 me-1" />
                                  {t('invoices.recordManualPayment')}
                                </Button>
                                <Button
                                  size="xs"
                                  variant="secondary"
                                  onClick={() => createPaymentLink.mutate({ invoiceId: inv.id })}
                                >
                                  <Link2Icon className="size-3.5 me-1" />
                                  {t('invoices.createPaymentLink')}
                                </Button>
                                <Button
                                  size="xs"
                                  variant="ghost"
                                  onClick={() => setCompTarget(inv)}
                                >
                                  <GiftIcon className="size-3.5 me-1" />
                                  {t('invoices.markComplimentary')}
                                </Button>
                              </>
                            )}
                          </div>
                        </TableCell>
                      </TableRow>
                    )
                  })
                )}
              </TableBody>
            </Table>
          </div>

          <div className="flex items-center justify-end gap-2">
            <Button variant="outline" size="sm" disabled={pageNumber <= 1} onClick={() => setPageNumber((p) => p - 1)}>
              {t('common.previous')}
            </Button>
            <Button
              variant="outline"
              size="sm"
              disabled={!data || pageNumber * 15 >= data.totalCount}
              onClick={() => setPageNumber((p) => p + 1)}
            >
              {t('common.next')}
            </Button>
          </div>
        </CardContent>
      </Card>

      <Dialog open={!!manualTarget} onOpenChange={(o) => !o && setManualTarget(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t('invoices.recordManualPayment')} — {manualTarget?.invoiceNumber}</DialogTitle>
          </DialogHeader>
          <form onSubmit={submitManualPayment} className="space-y-4">
            <div className="space-y-1.5">
              <Label>{t('invoices.amount')}</Label>
              <Input type="number" step="0.01" value={amount} onChange={(e) => setAmount(e.target.value)} required />
            </div>
            <div className="space-y-1.5">
              <Label>{t('invoices.method')}</Label>
              <Select value={method} onValueChange={(v) => { if (v) setMethod(v) }}>
                <SelectTrigger><SelectValue /></SelectTrigger>
                <SelectContent>
                  <SelectItem value="Cash">Cash</SelectItem>
                  <SelectItem value="BankTransfer">BankTransfer</SelectItem>
                  <SelectItem value="InstaPay">InstaPay</SelectItem>
                  <SelectItem value="MobileWallet">MobileWallet</SelectItem>
                  <SelectItem value="Other">Other</SelectItem>
                </SelectContent>
              </Select>
            </div>
            <div className="space-y-1.5">
              <Label>{t('invoices.reference')}</Label>
              <Input value={reference} onChange={(e) => setReference(e.target.value)} />
            </div>
            <div className="space-y-1.5">
              <Label>{t('invoices.notes')}</Label>
              <Input value={notes} onChange={(e) => setNotes(e.target.value)} />
            </div>
            <div className="space-y-1.5">
              <Label>{t('invoices.proofFile')}</Label>
              <Input type="file" accept=".pdf,.png,.jpg,.jpeg,.webp" onChange={(e) => setProofFile(e.target.files?.[0] ?? null)} />
            </div>
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setManualTarget(null)}>{t('invoices.cancel')}</Button>
              <Button type="submit" disabled={recordManualPayment.isPending}>{t('invoices.submit')}</Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      <Dialog open={!!compTarget} onOpenChange={(o) => !o && setCompTarget(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t('invoices.markComplimentary')} — {compTarget?.invoiceNumber}</DialogTitle>
          </DialogHeader>
          <form onSubmit={submitComplimentary} className="space-y-4">
            <div className="space-y-1.5">
              <Label>{t('invoices.reason')}</Label>
              <Input value={compReason} onChange={(e) => setCompReason(e.target.value)} minLength={5} required />
            </div>
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setCompTarget(null)}>{t('invoices.cancel')}</Button>
              <Button type="submit" disabled={markComplimentary.isPending}>{t('invoices.submit')}</Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </div>
  )
}
