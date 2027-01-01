import * as React from 'react'
import { useSearch } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import { AlertTriangleIcon, CheckCircle2Icon, ChevronDownIcon, PlayIcon, RefreshCwIcon, ScaleIcon } from 'lucide-react'
import PageHeader from '#/components/layout/PageHeader'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { SummaryCards } from '#/components/ui/summary-cards'
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle } from '#/components/ui/dialog'
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuTrigger } from '#/components/ui/dropdown-menu'
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import { Skeleton } from '#/components/ui/skeleton'
import { Spinner } from '#/components/ui/spinner'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '#/components/ui/table'
import { useBillingMutations, useBillingSettings, useReconciliationRuns, useReconciliationSummary } from '../hooks/use-billing'
import type { ReconciliationDiscrepancyItem } from '../billing-types'
import { validateBillingReconciliationSearch } from '../utils/billing-route-search'

export function BillingReconciliationPage() {
  const { t } = useTranslation('billing')
  const rawSearch = useSearch({ strict: false })
  const validatedSearch = React.useMemo(
    () => validateBillingReconciliationSearch(rawSearch),
    [rawSearch],
  )
  const environmentFilter = validatedSearch.environment
  const { data, isLoading } = useReconciliationRuns({
    pageNumber: 1,
    pageSize: 15,
    environment: environmentFilter,
  })
  const { data: summary, isLoading: summaryLoading, isError: summaryError } = useReconciliationSummary(
    environmentFilter ? { environment: environmentFilter } : undefined,
  )
  const { runReconciliation, resolveDiscrepancy } = useBillingMutations()
  const { data: billingSettings, isLoading: settingsLoading, isError: settingsError } = useBillingSettings()
  const activeEnvironment = billingSettings?.activeEnvironment
  const hasEnvironmentMismatch = Boolean(
    environmentFilter && activeEnvironment && environmentFilter !== activeEnvironment,
  )
  const cannotRunReconciliation =
    runReconciliation.isPending ||
    Boolean(environmentFilter && (settingsLoading || settingsError || !activeEnvironment || hasEnvironmentMismatch))
  const effectiveRunEnvironment = environmentFilter ?? activeEnvironment

  const [selectedDisc, setSelectedDisc] = React.useState<ReconciliationDiscrepancyItem | null>(null)
  const [notes, setNotes] = React.useState('')

  const submitResolve = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!selectedDisc) return
    await resolveDiscrepancy.mutateAsync({ id: selectedDisc.id, dismiss: false, resolutionNotes: notes })
    setSelectedDisc(null)
    setNotes('')
  }

  return (
    <div className="space-y-6">
      <PageHeader
        title={t('reconciliation.title')}
        description={t('reconciliation.subtitle')}
        actions={
          <div className="flex flex-wrap items-center gap-2">
            {environmentFilter && (
              <Badge
                variant="outline"
                data-testid="reconciliation-environment-badge"
                className={
                  environmentFilter === 'Test'
                    ? 'border-amber-500/50 bg-amber-500/15 text-amber-800 dark:text-amber-300'
                    : ''
                }
              >
                {environmentFilter}
              </Badge>
            )}
            <Button
              onClick={() =>
                runReconciliation.mutate({
                  providerKey: 'paymob',
                  environment: effectiveRunEnvironment,
                })
              }
              disabled={cannotRunReconciliation}
            >
              {runReconciliation.isPending ? (
                <Spinner className="me-1.5 size-4" />
              ) : (
                <PlayIcon className="me-1.5 size-4" />
              )}
              {t('reconciliation.runNow')}
            </Button>
          </div>
        }
      />

      {hasEnvironmentMismatch && (
        <div
          role="alert"
          data-testid="reconciliation-environment-mismatch"
          className="flex items-start gap-2 rounded-lg border border-amber-500/40 bg-amber-500/10 px-4 py-3 text-xs font-medium text-amber-900 dark:text-amber-200"
        >
          <AlertTriangleIcon className="mt-0.5 size-4 shrink-0" />
          <span>
            {t('reconciliation.environmentMismatch', {
              defaultValue: `Viewing ${environmentFilter} records while active billing environment is ${activeEnvironment}. Run Now is disabled to prevent cross-environment reconciliation.`,
              viewEnv: environmentFilter,
              activeEnv: activeEnvironment,
            })}
          </span>
        </div>
      )}

      <SummaryCards
        isLoading={summaryLoading}
        isError={summaryError}
        items={[
          {
            key: 'runs',
            label: t('reconciliation.summary.totalRuns'),
            value: summary?.totalRuns,
            icon: RefreshCwIcon,
            tone: 'primary',
          },
          {
            key: 'checked',
            label: t('reconciliation.summary.totalChecked'),
            value: summary?.totalChecked,
            icon: ScaleIcon,
            tone: 'muted',
          },
          {
            key: 'open',
            label: t('reconciliation.summary.openDiscrepancies'),
            value: summary?.openDiscrepancies,
            icon: AlertTriangleIcon,
            tone: 'destructive',
          },
          {
            key: 'resolved',
            label: t('reconciliation.summary.resolvedDiscrepancies'),
            value: summary?.resolvedDiscrepancies,
            icon: CheckCircle2Icon,
            tone: 'success',
          },
        ]}
      />

      <div className="@container/table min-w-0 overflow-hidden rounded-xl border border-border bg-card shadow-xs">
        <Table>
          <TableHeader>
            <TableRow>
                  <TableHead>{t('reconciliation.startedAt')}</TableHead>
                  <TableHead>{t('reconciliation.provider')}</TableHead>
                  <TableHead>{t('reconciliation.checked')}</TableHead>
                  <TableHead>{t('reconciliation.discrepancies')}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {isLoading ? (
                  Array.from({ length: 5 }).map((_, idx) => (
                    <TableRow key={`sk-${idx}`}>
                      <TableCell><Skeleton className="h-4 w-36" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-28" /></TableCell>
                      <TableCell><Skeleton className="h-4 w-12" /></TableCell>
                      <TableCell><Skeleton className="h-5 w-16 rounded-full" /></TableCell>
                    </TableRow>
                  ))
                ) : !data?.items.length ? (
                  <TableRow>
                    <TableCell colSpan={4} className="py-14 text-center">
                      <div className="mx-auto flex max-w-sm flex-col items-center gap-2">
                        <div className="flex size-12 items-center justify-center rounded-full bg-muted text-muted-foreground">
                          <ScaleIcon className="size-6" />
                        </div>
                        <p className="text-sm font-medium text-foreground">{t('common.empty')}</p>
                        <p className="text-xs text-muted-foreground">{t('reconciliation.subtitle')}</p>
                      </div>
                    </TableCell>
                  </TableRow>
                ) : (
                  data.items.map((run) => {
                    const openDiscs = run.discrepancies.filter((d) => d.status === 'Open')
                    return (
                    <TableRow key={run.id}>
                      <TableCell className="whitespace-nowrap">
                        <span className="tabular-nums text-xs text-muted-foreground" dir="ltr">
                          {new Date(run.startedAtUtc).toLocaleString()}
                        </span>
                      </TableCell>
                      <TableCell className="whitespace-nowrap">
                        <span dir="ltr">{run.providerKey} ({run.environment})</span>
                      </TableCell>
                      <TableCell className="tabular-nums">{run.totalChecked}</TableCell>
                      <TableCell className="whitespace-nowrap">
                        <div className="flex items-center gap-2">
                          <Badge variant={run.discrepanciesFound > 0 ? 'destructive' : 'secondary'}>
                            {run.discrepanciesFound}
                          </Badge>
                          {openDiscs.length > 0 && (
                            <DropdownMenu>
                              <DropdownMenuTrigger
                                render={
                                  <Button size="xs" variant="outline">
                                    {t('reconciliation.resolve')} ({openDiscs.length})
                                    <ChevronDownIcon className="ms-1 size-3.5" />
                                  </Button>
                                }
                              />
                              <DropdownMenuContent align="end" className="min-w-64">
                                {openDiscs.map((d) => (
                                  <DropdownMenuItem
                                    key={d.id}
                                    onClick={() => setSelectedDisc(d)}
                                  >
                                    <div className="flex min-w-0 flex-col gap-0.5">
                                      <span className="font-medium">
                                        {t(`reconciliation.types.${d.discrepancyType}`, { defaultValue: d.discrepancyType })}
                                      </span>
                                      {d.summary && (
                                        <span className="max-w-xs truncate text-xs text-muted-foreground">
                                          {d.summary}
                                        </span>
                                      )}
                                    </div>
                                  </DropdownMenuItem>
                                ))}
                              </DropdownMenuContent>
                            </DropdownMenu>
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

      <Dialog open={!!selectedDisc} onOpenChange={(o) => !o && setSelectedDisc(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {t('reconciliation.resolve')} — {selectedDisc ? t(`reconciliation.types.${selectedDisc.discrepancyType}`, { defaultValue: selectedDisc.discrepancyType }) : ''}
            </DialogTitle>
          </DialogHeader>
          <form onSubmit={submitResolve} className="space-y-4">
            <p className="text-sm text-muted-foreground">{selectedDisc?.summary}</p>
            <div className="space-y-1.5">
              <Label>{t('reconciliation.resolutionNotes')}</Label>
              <Input value={notes} onChange={(e) => setNotes(e.target.value)} minLength={5} required />
            </div>
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setSelectedDisc(null)}>{t('invoices.cancel')}</Button>
              <Button type="submit" disabled={resolveDiscrepancy.isPending}>
                {resolveDiscrepancy.isPending && <Spinner className="me-1.5 size-4" />}
                {t('invoices.submit')}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </div>
  )
}
