import * as React from 'react'
import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Card, CardContent } from '#/components/ui/card'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '#/components/ui/table'
import { useBillingDisputes, useBillingMutations } from '../hooks/use-billing'

export function BillingDisputesPage() {
  const { t } = useTranslation('billing')
  const [pageNumber] = React.useState(1)
  const { data, isLoading } = useBillingDisputes({ pageNumber, pageSize: 20 })
  const { resolveDispute } = useBillingMutations()

  return (
    <div className="space-y-6">
      <PageHeader title={t('disputes.title')} description={t('disputes.subtitle')} />
      <Card>
        <CardContent className="pt-6">
          <div className="rounded-md border overflow-x-auto">
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t('disputes.disputeId')}</TableHead>
                  <TableHead>{t('disputes.tenant')}</TableHead>
                  <TableHead>{t('disputes.amount')}</TableHead>
                  <TableHead>{t('disputes.fee')}</TableHead>
                  <TableHead>{t('disputes.status')}</TableHead>
                  <TableHead>{t('disputes.reason')}</TableHead>
                  <TableHead />
                </TableRow>
              </TableHeader>
              <TableBody>
                {isLoading ? (
                  <TableRow><TableCell colSpan={7} className="text-center py-6">{t('common.loading')}</TableCell></TableRow>
                ) : !data?.items.length ? (
                  <TableRow><TableCell colSpan={7} className="text-center py-6">{t('common.empty')}</TableCell></TableRow>
                ) : (
                  data.items.map((d) => (
                    <TableRow key={d.id}>
                      <TableCell className="font-mono text-xs">{d.providerDisputeId}</TableCell>
                      <TableCell>{d.tenantName}</TableCell>
                      <TableCell>{d.disputedAmount.toFixed(2)} {d.currency}</TableCell>
                      <TableCell>{d.chargebackFeeAmount.toFixed(2)} {d.currency}</TableCell>
                      <TableCell><Badge variant="secondary">{d.status}</Badge></TableCell>
                      <TableCell className="max-w-xs truncate">{d.reason}</TableCell>
                      <TableCell>
                        {(d.status === 'Opened' || d.status === 'UnderReview') && (
                          <div className="flex gap-1.5">
                            <Button size="xs" onClick={() => resolveDispute.mutate({ id: d.id, won: true })}>
                              {t('disputes.markWon')}
                            </Button>
                            <Button size="xs" variant="destructive" onClick={() => resolveDispute.mutate({ id: d.id, won: false })}>
                              {t('disputes.markLost')}
                            </Button>
                          </div>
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
