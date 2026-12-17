import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '#/components/ui/card'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '#/components/ui/table'
import { useBillingJobs, useBillingJobsSummary, useBillingMutations } from '../hooks/use-billing'

export function BillingJobsPage() {
  const { t } = useTranslation('billing')
  const { data: summary } = useBillingJobsSummary()
  const { data: jobs, isLoading } = useBillingJobs({ pageNumber: 1, pageSize: 20 })
  const { retryJob } = useBillingMutations()

  return (
    <div className="space-y-6">
      <PageHeader title={t('jobs.title')} description={t('jobs.subtitle')} />

      {summary && (
        <div className="grid gap-3 grid-cols-2 md:grid-cols-5">
          <Card><CardHeader className="pb-1"><CardTitle className="text-xs text-muted-foreground">{t('jobs.scheduled')}</CardTitle></CardHeader><CardContent><div className="text-xl font-bold">{summary.scheduledCount}</div></CardContent></Card>
          <Card><CardHeader className="pb-1"><CardTitle className="text-xs text-muted-foreground">{t('jobs.pending')}</CardTitle></CardHeader><CardContent><div className="text-xl font-bold">{summary.pendingCount}</div></CardContent></Card>
          <Card><CardHeader className="pb-1"><CardTitle className="text-xs text-muted-foreground">{t('jobs.running')}</CardTitle></CardHeader><CardContent><div className="text-xl font-bold">{summary.runningCount}</div></CardContent></Card>
          <Card><CardHeader className="pb-1"><CardTitle className="text-xs text-muted-foreground">{t('jobs.completed')}</CardTitle></CardHeader><CardContent><div className="text-xl font-bold text-emerald-600">{summary.completedCount}</div></CardContent></Card>
          <Card><CardHeader className="pb-1"><CardTitle className="text-xs text-muted-foreground">{t('jobs.failed')}</CardTitle></CardHeader><CardContent><div className="text-xl font-bold text-rose-600">{summary.failedCount}</div></CardContent></Card>
        </div>
      )}

      <Card>
        <CardContent className="pt-6">
          <div className="rounded-md border overflow-x-auto">
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>Job Type</TableHead>
                  <TableHead>Status</TableHead>
                  <TableHead>Attempts</TableHead>
                  <TableHead>Scheduled</TableHead>
                  <TableHead>Error</TableHead>
                  <TableHead />
                </TableRow>
              </TableHeader>
              <TableBody>
                {isLoading ? (
                  <TableRow><TableCell colSpan={6} className="text-center py-6">{t('common.loading')}</TableCell></TableRow>
                ) : !jobs?.items.length ? (
                  <TableRow><TableCell colSpan={6} className="text-center py-6">{t('common.empty')}</TableCell></TableRow>
                ) : (
                  jobs.items.map((j) => (
                    <TableRow key={j.id}>
                      <TableCell className="font-medium">{j.jobType}</TableCell>
                      <TableCell><Badge variant={j.status === 'Failed' ? 'destructive' : 'secondary'}>{j.status}</Badge></TableCell>
                      <TableCell>{j.attemptCount} / {j.maxAttempts}</TableCell>
                      <TableCell>{new Date(j.scheduledForUtc).toLocaleString()}</TableCell>
                      <TableCell className="max-w-xs truncate text-xs text-muted-foreground">{j.lastErrorSafe ?? '—'}</TableCell>
                      <TableCell>
                        {j.status === 'Failed' && (
                          <Button size="xs" variant="outline" onClick={() => retryJob.mutate(j.id)}>
                            {t('jobs.retry')}
                          </Button>
                        )}
                      </TableCell>
                    </TableRow>
                  ))
                )}
              </TableBody>
            </Table>
          </div>
        </CardContent>
      </Card>
    </div>
  )
}
