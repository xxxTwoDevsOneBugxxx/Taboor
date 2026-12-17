import * as React from 'react'
import { useTranslation } from 'react-i18next'
import { PlayIcon } from 'lucide-react'
import PageHeader from '#/components/layout/PageHeader'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Card, CardContent } from '#/components/ui/card'
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle } from '#/components/ui/dialog'
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '#/components/ui/table'
import { useBillingMutations, useReconciliationRuns } from '../hooks/use-billing'
import type { ReconciliationDiscrepancyItem } from '../billing-types'

export function BillingReconciliationPage() {
  const { t } = useTranslation('billing')
  const { data, isLoading } = useReconciliationRuns({ pageNumber: 1, pageSize: 15 })
  const { runReconciliation, resolveDiscrepancy } = useBillingMutations()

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
      <div className="flex flex-wrap items-center justify-between gap-4">
        <PageHeader title={t('reconciliation.title')} description={t('reconciliation.subtitle')} />
        <Button onClick={() => runReconciliation.mutate('paymob')} disabled={runReconciliation.isPending}>
          <PlayIcon className="size-4 me-2" />
          {t('reconciliation.runNow')}
        </Button>
      </div>

      <Card>
        <CardContent className="pt-6 space-y-6">
          <div className="rounded-md border overflow-x-auto">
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
                  <TableRow><TableCell colSpan={4} className="text-center py-6">{t('common.loading')}</TableCell></TableRow>
                ) : !data?.items.length ? (
                  <TableRow><TableCell colSpan={4} className="text-center py-6">{t('common.empty')}</TableCell></TableRow>
                ) : (
                  data.items.map((run) => (
                    <TableRow key={run.id}>
                      <TableCell>{new Date(run.startedAtUtc).toLocaleString()}</TableCell>
                      <TableCell>{run.providerKey} ({run.environment})</TableCell>
                      <TableCell>{run.totalChecked}</TableCell>
                      <TableCell>
                        <div className="flex flex-wrap items-center gap-2">
                          <Badge variant={run.discrepanciesFound > 0 ? 'destructive' : 'secondary'}>
                            {run.discrepanciesFound}
                          </Badge>
                          {run.discrepancies.filter((d) => d.status === 'Open').map((d) => (
                            <Button key={d.id} size="xs" variant="outline" onClick={() => setSelectedDisc(d)}>
                              {t('reconciliation.resolve')}: {d.discrepancyType}
                            </Button>
                          ))}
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

      <Dialog open={!!selectedDisc} onOpenChange={(o) => !o && setSelectedDisc(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t('reconciliation.resolve')} — {selectedDisc?.discrepancyType}</DialogTitle>
          </DialogHeader>
          <form onSubmit={submitResolve} className="space-y-4">
            <p className="text-sm text-muted-foreground">{selectedDisc?.summary}</p>
            <div className="space-y-1.5">
              <Label>{t('reconciliation.resolutionNotes')}</Label>
              <Input value={notes} onChange={(e) => setNotes(e.target.value)} minLength={5} required />
            </div>
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setSelectedDisc(null)}>{t('invoices.cancel')}</Button>
              <Button type="submit" disabled={resolveDiscrepancy.isPending}>{t('invoices.submit')}</Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </div>
  )
}
