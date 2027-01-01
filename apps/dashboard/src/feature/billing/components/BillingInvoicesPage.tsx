import * as React from 'react'
import { useNavigate, useSearch } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import { CheckCircle2Icon, ChevronLeftIcon, ChevronRightIcon, ClockIcon, CopyIcon, ExternalLinkIcon, FileDownIcon, Link2Icon, PlusCircleIcon, GiftIcon, FileTextIcon, PlusIcon, SearchIcon, WalletIcon } from 'lucide-react'
import PageHeader from '#/components/layout/PageHeader'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { SummaryCards } from '#/components/ui/summary-cards'
import { ResponsiveRowActions } from '#/components/ui/responsive-row-actions'
import type { RowActionItem } from '#/components/ui/responsive-row-actions'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '#/components/ui/dialog'
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '#/components/ui/select'
import { Skeleton } from '#/components/ui/skeleton'
import { Spinner } from '#/components/ui/spinner'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '#/components/ui/table'
import { billingApi } from '../api/billing-api'
import { useBillingInvoices, useBillingInvoicesSummary, useBillingMutations, useBillingSettings } from '../hooks/use-billing'
import type { BillingInvoiceListItem } from '../billing-types'
import { validateBillingInvoicesSearch } from '../utils/billing-route-search'

export function BillingInvoicesPage() {
  const { t } = useTranslation(['billing', 'common'])
  const navigate = useNavigate()
  const rawSearch = useSearch({ strict: false })
  const validatedSearch = React.useMemo(
    () => validateBillingInvoicesSearch(rawSearch),
    [rawSearch],
  )
  const environmentFilter = validatedSearch.environment
  const currencyFilter = validatedSearch.currency
  const statusFilter = validatedSearch.status ?? 'ALL'
  const setStatusFilter = (next: string) => {
    void navigate({
      search: ((prev: Record<string, unknown>) => ({
        ...prev,
        status: next === 'ALL' ? undefined : next,
      })) as never,
    })
  }
  const [pageNumber, setPageNumber] = React.useState(1)
  const [pageSize, setPageSize] = React.useState(10)
  const [search, setSearch] = React.useState('')
  const { data, isLoading } = useBillingInvoices({
    pageNumber,
    pageSize,
    search: search || undefined,
    status: statusFilter === 'ALL' ? undefined : statusFilter,
    environment: environmentFilter,
    currency: currencyFilter,
  })
  const { data: invoicesSummary, isLoading: summaryLoading, isError: summaryError } = useBillingInvoicesSummary(
    environmentFilter || currencyFilter
      ? { environment: environmentFilter, currency: currencyFilter }
      : undefined,
  )
  const { data: billingSettings } = useBillingSettings()
  const activeCurrency = billingSettings?.defaultCurrency || invoicesSummary?.currency || 'EGP'
  const totalCount = data?.totalCount ?? 0
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize))
  const from = totalCount === 0 ? 0 : (pageNumber - 1) * pageSize + 1
  const to = Math.min(pageNumber * pageSize, totalCount)
  const { createDraftInvoice, issueInvoice, recordManualPayment, createPaymentLink, markComplimentary } = useBillingMutations()

  const [createOpen, setCreateOpen] = React.useState(false)
  const [newTenantId, setNewTenantId] = React.useState('')
  const [newAmount, setNewAmount] = React.useState('')
  const [newDescEn, setNewDescEn] = React.useState('')
  const [newDescAr, setNewDescAr] = React.useState('')

  const [checkoutUrl, setCheckoutUrl] = React.useState<string | null>(null)
  const [linkingInvoiceId, setLinkingInvoiceId] = React.useState<string | null>(null)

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

  const submitCreateInvoice = async (e: React.FormEvent) => {
    e.preventDefault()
    const parsed = Number(newAmount)
    if (!newTenantId.trim() || !Number.isFinite(parsed) || parsed <= 0) return
    const draft = await createDraftInvoice.mutateAsync({
      tenantId: newTenantId.trim(),
      tenantSubscriptionId: null,
      workflowType: 'OnlinePaymentLink',
      purpose: 'ManualBilling',
      currency: activeCurrency,
      lineItems: [
        {
          descriptionEn: newDescEn.trim(),
          descriptionAr: newDescAr.trim(),
          quantity: 1,
          unitPrice: parsed,
        },
      ],
    })
    await issueInvoice.mutateAsync({ id: draft.id, concurrencyStamp: draft.concurrencyStamp })
    setCreateOpen(false)
    setNewTenantId('')
    setNewAmount('')
    setNewDescEn('')
    setNewDescAr('')
  }

  return (
    <div className="space-y-6">
      <PageHeader
        title={t('invoices.title')}
        description={t('invoices.subtitle')}
        actions={
          <Button onClick={() => setCreateOpen(true)}>
            <PlusIcon className="me-1.5 size-4" />
            {t('invoices.newInvoice')}
          </Button>
        }
      />

      <SummaryCards
        isLoading={summaryLoading}
        isError={summaryError}
        items={[
          {
            key: 'total',
            label: t('invoices.summary.total'),
            value: invoicesSummary?.totalCount,
            icon: FileTextIcon,
            tone: 'primary',
          },
          {
            key: 'paid',
            label: t('invoices.summary.paid'),
            value: invoicesSummary?.paidCount,
            icon: CheckCircle2Icon,
            tone: 'success',
          },
          {
            key: 'unpaid',
            label: t('invoices.summary.unpaidOrPartial'),
            value: invoicesSummary?.unpaidOrPartialCount,
            icon: ClockIcon,
            tone: 'warning',
          },
          {
            key: 'outstanding',
            label: t('invoices.summary.outstandingTotal'),
            value: invoicesSummary
              ? `${invoicesSummary.outstandingTotal.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })} ${invoicesSummary.currency}`
              : undefined,
            dir: 'ltr',
            icon: WalletIcon,
            tone: 'destructive',
          },
        ]}
      />

      <div className="flex flex-col gap-3 sm:flex-row sm:flex-wrap sm:items-center">
        <div className="relative w-full sm:max-w-xs">
          <SearchIcon className="pointer-events-none absolute top-1/2 start-3 size-4 -translate-y-1/2 text-muted-foreground" />
          <Input
            className="ps-9"
            placeholder={t('invoices.searchPlaceholder')}
            value={search}
            onChange={(e) => {
              setSearch(e.target.value)
              setPageNumber(1)
            }}
          />
        </div>
        <Select value={statusFilter} onValueChange={(v) => { if (v) { setStatusFilter(v); setPageNumber(1) } }}>
          <SelectTrigger className="w-full sm:w-[180px]">
            <SelectValue>
              {statusFilter === 'ALL' ? t('common.all') : t(`invoices.statuses.${statusFilter}`, { defaultValue: statusFilter })}
            </SelectValue>
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="ALL">{t('common.all')}</SelectItem>
            <SelectItem value="Unpaid">{t('invoices.statuses.Unpaid')}</SelectItem>
            <SelectItem value="PartiallyPaid">{t('invoices.statuses.PartiallyPaid')}</SelectItem>
            <SelectItem value="Paid">{t('invoices.statuses.Paid')}</SelectItem>
            <SelectItem value="Overdue">{t('invoices.statuses.Overdue')}</SelectItem>
            <SelectItem value="Void">{t('invoices.statuses.Void')}</SelectItem>
          </SelectContent>
        </Select>
      </div>

      <div className="@container/table min-w-0 overflow-hidden rounded-xl border border-border bg-card shadow-xs">
        <Table>
          <TableHeader>
            <TableRow>
                  <TableHead>{t('invoices.invoiceNumber')}</TableHead>
                  <TableHead>{t('invoices.tenant')}</TableHead>
                  <TableHead>{t('invoices.status')}</TableHead>
                  <TableHead>{t('invoices.total')}</TableHead>
                  <TableHead>{t('invoices.outstanding')}</TableHead>
                  <TableHead className="w-[88px] text-end">{t('invoices.actions')}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {isLoading ? (
                  Array.from({ length: 6 }).map((_, idx) => (
                    <TableRow key={`sk-${idx}`}>
                      <TableCell><Skeleton className="h-4 w-28" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-32" /></TableCell>
                      <TableCell><Skeleton className="h-5 w-20 rounded-full" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-20" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-20" /></TableCell>
                      <TableCell className="text-end"><Skeleton className="ms-auto h-7 w-28 rounded-md" /></TableCell>
                    </TableRow>
                  ))
                ) : !data?.items.length ? (
                  <TableRow>
                    <TableCell colSpan={6} className="py-14 text-center">
                      <div className="mx-auto flex max-w-sm flex-col items-center gap-2">
                        <div className="flex size-12 items-center justify-center rounded-full bg-muted text-muted-foreground">
                          <FileTextIcon className="size-6" />
                        </div>
                        <p className="text-sm font-medium text-foreground">{t('common.empty')}</p>
                        <p className="text-xs text-muted-foreground">{t('invoices.subtitle')}</p>
                      </div>
                    </TableCell>
                  </TableRow>
                ) : (
                  data.items.map((inv) => {
                    const payable = inv.status === 'Unpaid' || inv.status === 'PartiallyPaid' || inv.status === 'Overdue'
                    const badgeVariant =
                      inv.status === 'Paid'
                        ? 'default'
                        : inv.status === 'Overdue' || inv.status === 'Void'
                          ? 'destructive'
                          : inv.status === 'Draft'
                            ? 'outline'
                            : 'secondary'
                    return (
                      <TableRow key={inv.id}>
                        <TableCell className="whitespace-nowrap">
                          <span className="font-mono text-xs font-medium" dir="ltr">
                            {inv.invoiceNumber}
                          </span>
                        </TableCell>
                        <TableCell className="font-medium">
                          {inv.tenantNameSnapshot || inv.tenantName || '—'}
                        </TableCell>
                        <TableCell>
                          <Badge variant={badgeVariant}>
                            {t(`invoices.statuses.${inv.status}`, { defaultValue: inv.status })}
                          </Badge>
                        </TableCell>
                        <TableCell className="whitespace-nowrap">
                          <span className="tabular-nums" dir="ltr">
                            {inv.total.toFixed(2)} {inv.currency}
                          </span>
                        </TableCell>
                        <TableCell className="whitespace-nowrap">
                          <span className="tabular-nums" dir="ltr">
                            {inv.outstandingBalance.toFixed(2)} {inv.currency}
                          </span>
                        </TableCell>
                        <TableCell className="text-end">
                          <ResponsiveRowActions
                            menuLabel={t('invoices.actions')}
                            actions={[
                              ...(payable
                                ? ([
                                    {
                                      id: 'manual-payment',
                                      label: t('invoices.recordManualPayment'),
                                      icon: PlusCircleIcon,
                                      priority: 1,
                                      onSelect: () => {
                                        setManualTarget(inv)
                                        setAmount(inv.outstandingBalance.toString())
                                      },
                                    },
                                    {
                                      id: 'payment-link',
                                      label: t('invoices.createPaymentLink'),
                                      icon: linkingInvoiceId === inv.id ? Spinner : Link2Icon,
                                      priority: 2,
                                      disabled: createPaymentLink.isPending,
                                      onSelect: () => {
                                        setLinkingInvoiceId(inv.id)
                                        createPaymentLink.mutate(
                                          { invoiceId: inv.id },
                                          {
                                            onSuccess: (res) => {
                                              if (res.externalCheckoutUrl) {
                                                setCheckoutUrl(res.externalCheckoutUrl)
                                              }
                                            },
                                            onSettled: () => setLinkingInvoiceId(null),
                                          },
                                        )
                                      },
                                    },
                                    {
                                      id: 'complimentary',
                                      label: t('invoices.markComplimentary'),
                                      icon: GiftIcon,
                                      priority: 3,
                                      onSelect: () => setCompTarget(inv),
                                    },
                                  ] satisfies RowActionItem[])
                                : []),
                              {
                                id: 'pdf-ar',
                                label: t('invoices.downloadPdfAr'),
                                icon: FileDownIcon,
                                priority: 4,
                                separatorBefore: payable,
                                onSelect: () => handleDownloadPdf(inv, 'Arabic'),
                              },
                              {
                                id: 'pdf-en',
                                label: t('invoices.downloadPdfEn'),
                                icon: FileDownIcon,
                                priority: 5,
                                onSelect: () => handleDownloadPdf(inv, 'English'),
                              },
                            ]}
                          />
                        </TableCell>
                      </TableRow>
                    )
                  })
                )}
              </TableBody>
            </Table>
      </div>

      <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-border bg-card px-4 py-2.5 text-sm">
        <div className="text-muted-foreground tabular-nums">
          {t('common:pagination.showing', {
            from,
            to,
            total: totalCount,
            defaultValue: `${from}–${to} / ${totalCount}`,
          })}
        </div>

        <div className="flex flex-wrap items-center gap-3">
          <Select
            value={String(pageSize)}
            onValueChange={(v) => {
              setPageSize(Number(v ?? 10))
              setPageNumber(1)
            }}
          >
            <SelectTrigger className="h-8 w-[74px]">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              {[10, 20, 50].map((size) => (
                <SelectItem key={size} value={String(size)}>
                  {size}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>

          <div className="flex items-center gap-1.5">
            <Button
              type="button"
              variant="outline"
              size="icon"
              className="size-8"
              disabled={pageNumber <= 1}
              onClick={() => setPageNumber((p) => p - 1)}
            >
              <ChevronLeftIcon className="size-4 rtl:rotate-180" />
            </Button>
            <span className="min-w-[48px] text-center text-xs tabular-nums">
              {pageNumber} / {totalPages}
            </span>
            <Button
              type="button"
              variant="outline"
              size="icon"
              className="size-8"
              disabled={pageNumber >= totalPages}
              onClick={() => setPageNumber((p) => p + 1)}
            >
              <ChevronRightIcon className="size-4 rtl:rotate-180" />
            </Button>
          </div>
        </div>
      </div>

      <Dialog open={!!manualTarget} onOpenChange={(o) => !o && setManualTarget(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t('invoices.recordManualPayment')} — {manualTarget?.invoiceNumber}</DialogTitle>
          </DialogHeader>
          <form onSubmit={submitManualPayment} className="space-y-4">
            <div className="space-y-1.5">
              <Label htmlFor="manual-amount">{t('invoices.amount')}</Label>
              <Input id="manual-amount" type="number" step="0.01" value={amount} onChange={(e) => setAmount(e.target.value)} required />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="manual-method">{t('invoices.method')}</Label>
              <Select value={method} onValueChange={(v) => { if (v) setMethod(v) }}>
                <SelectTrigger id="manual-method">
                  <SelectValue>{t(`invoices.methods.${method}`, { defaultValue: method })}</SelectValue>
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="Cash">{t('invoices.methods.Cash')}</SelectItem>
                  <SelectItem value="BankTransfer">{t('invoices.methods.BankTransfer')}</SelectItem>
                  <SelectItem value="InstaPay">{t('invoices.methods.InstaPay')}</SelectItem>
                  <SelectItem value="MobileWallet">{t('invoices.methods.MobileWallet')}</SelectItem>
                  <SelectItem value="Other">{t('invoices.methods.Other')}</SelectItem>
                </SelectContent>
              </Select>
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="manual-reference">{t('invoices.reference')}</Label>
              <Input id="manual-reference" value={reference} onChange={(e) => setReference(e.target.value)} />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="manual-notes">{t('invoices.notes')}</Label>
              <Input id="manual-notes" value={notes} onChange={(e) => setNotes(e.target.value)} />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="manual-proof">{t('invoices.proofFile')}</Label>
              <Input id="manual-proof" type="file" accept=".pdf,.png,.jpg,.jpeg,.webp" onChange={(e) => setProofFile(e.target.files?.[0] ?? null)} />
            </div>
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setManualTarget(null)}>{t('invoices.cancel')}</Button>
              <Button type="submit" disabled={recordManualPayment.isPending}>
                {recordManualPayment.isPending && <Spinner className="me-1.5 size-4" />}
                {t('invoices.submit')}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      <Dialog open={createOpen} onOpenChange={setCreateOpen}>
        <DialogContent className="flex w-[min(96vw,520px)] max-w-[min(96vw,520px)] flex-col gap-0 overflow-hidden border-border p-0 shadow-lg sm:max-w-[min(96vw,520px)]">
          <DialogHeader className="shrink-0 border-b border-border bg-surface-subtle/40 px-6 py-4 pe-12 text-start">
            <DialogTitle className="text-base">{t('invoices.newInvoiceTitle')}</DialogTitle>
            <DialogDescription className="text-xs text-muted-foreground">
              {t('invoices.newInvoiceDescription')}
            </DialogDescription>
          </DialogHeader>
          <form onSubmit={submitCreateInvoice} className="flex flex-col">
            <div className="space-y-4 px-6 py-5">
              <div className="space-y-1.5">
                <Label htmlFor="inv-tenant-id">{t('invoices.tenantIdLabel')}</Label>
                <Input
                  id="inv-tenant-id"
                  dir="ltr"
                  placeholder="00000000-0000-0000-0000-000000000000"
                  value={newTenantId}
                  onChange={(e) => setNewTenantId(e.target.value)}
                  required
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="inv-amount">{t('invoices.amount')} ({activeCurrency})</Label>
                <Input
                  id="inv-amount"
                  type="number"
                  dir="ltr"
                  step="0.01"
                  min="1"
                  placeholder={t('invoices.placeholders.amount')}
                  value={newAmount}
                  onChange={(e) => setNewAmount(e.target.value)}
                  required
                />
              </div>
              <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                <div className="space-y-1.5">
                  <Label htmlFor="inv-desc-en">{t('invoices.descriptionEnLabel')}</Label>
                  <Input
                    id="inv-desc-en"
                    dir="ltr"
                    placeholder={t('invoices.placeholders.descriptionEn')}
                    value={newDescEn}
                    onChange={(e) => setNewDescEn(e.target.value)}
                    required
                  />
                </div>
                <div className="space-y-1.5">
                  <Label htmlFor="inv-desc-ar">{t('invoices.descriptionArLabel')}</Label>
                  <Input
                    id="inv-desc-ar"
                    placeholder={t('invoices.placeholders.descriptionAr')}
                    value={newDescAr}
                    onChange={(e) => setNewDescAr(e.target.value)}
                    required
                  />
                </div>
              </div>
            </div>
            <DialogFooter className="shrink-0 border-t border-border bg-surface-subtle/30 px-6 py-3.5">
              <Button type="button" variant="outline" onClick={() => setCreateOpen(false)}>
                {t('invoices.cancel')}
              </Button>
              <Button type="submit" disabled={createDraftInvoice.isPending || issueInvoice.isPending}>
                {(createDraftInvoice.isPending || issueInvoice.isPending) && (
                  <Spinner className="me-1.5 size-4" />
                )}
                {t('invoices.createAndIssue')}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      <Dialog open={!!checkoutUrl} onOpenChange={(o) => !o && setCheckoutUrl(null)}>
        <DialogContent className="flex w-[min(96vw,520px)] max-w-[min(96vw,520px)] flex-col gap-0 overflow-hidden border-border p-0 shadow-lg sm:max-w-[min(96vw,520px)]">
          <DialogHeader className="shrink-0 border-b border-border bg-surface-subtle/40 px-6 py-4 pe-12 text-start">
            <DialogTitle className="text-base">{t('invoices.paymentLinkReadyTitle')}</DialogTitle>
            <DialogDescription className="text-xs text-muted-foreground">
              {t('invoices.paymentLinkReadyDescription')}
            </DialogDescription>
          </DialogHeader>
          <div className="space-y-3 px-6 py-5">
            <Input dir="ltr" readOnly value={checkoutUrl ?? ''} className="font-mono text-xs" />
          </div>
          <DialogFooter className="shrink-0 border-t border-border bg-surface-subtle/30 px-6 py-3.5">
            <Button type="button" variant="outline" onClick={() => setCheckoutUrl(null)}>
              {t('invoices.close')}
            </Button>
            <Button
              type="button"
              variant="secondary"
              onClick={() => {
                if (checkoutUrl) void navigator.clipboard.writeText(checkoutUrl)
              }}
            >
              <CopyIcon className="me-1.5 size-4" />
              {t('invoices.copyLink')}
            </Button>
            <Button
              type="button"
              onClick={() => {
                if (checkoutUrl) window.open(checkoutUrl, '_blank', 'noopener,noreferrer')
              }}
            >
              <ExternalLinkIcon className="me-1.5 size-4" />
              {t('invoices.openCheckout')}
            </Button>
          </DialogFooter>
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
              <Button type="submit" disabled={markComplimentary.isPending}>
                {markComplimentary.isPending && <Spinner className="me-1.5 size-4" />}
                {t('invoices.submit')}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </div>
  )
}
