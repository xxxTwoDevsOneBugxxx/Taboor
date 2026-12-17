import * as React from 'react'
import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import { Badge } from '#/components/ui/badge'
import { Card, CardContent } from '#/components/ui/card'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '#/components/ui/table'
import { useBillingRefunds } from '../hooks/use-billing'

export function BillingRefundsPage() {
  const { t } = useTranslation('billing')
  const [pageNumber] = React.useState(1)
  const { data, isLoading } = useBillingRefunds({ pageNumber, pageSize: 20 })

  return (
    <div className="space-y-6">
      <PageHeader title={t('refunds.title')} description={t('refunds.subtitle')} />
      <Card>
        <CardContent className="pt-6">
          <div className="rounded-md border overflow-x-auto">
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>{t('refunds.tenant')}</TableHead>
                  <TableHead>{t('refunds.invoice')}</TableHead>
                  <TableHead>{t('refunds.creditNote')}</TableHead>
                  <TableHead>{t('refunds.amount')}</TableHead>
                  <TableHead>{t('refunds.status')}</TableHead>
                  <TableHead>{t('refunds.reason')}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {isLoading ? (
                  <TableRow><TableCell colSpan={6} className="text-center py-6">{t('common.loading')}</TableCell></TableRow>
                ) : !data?.items.length ? (
                  <TableRow><TableCell colSpan={6} className="text-center py-6">{t('common.empty')}</TableCell></TableRow>
                ) : (
                  data.items.map((r) => (
                    <TableRow key={r.id}>
                      <TableCell>{r.tenantName}</TableCell>
                      <TableCell className="font-mono text-xs">{r.invoiceNumber ?? '—'}</TableCell>
                      <TableCell className="font-mono text-xs">{r.creditNoteNumber ?? '—'}</TableCell>
                      <TableCell>{r.amount.toFixed(2)} {r.currency}</TableCell>
                      <TableCell><Badge>{r.status}</Badge></TableCell>
                      <TableCell className="max-w-xs truncate">{r.reason}</TableCell>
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
