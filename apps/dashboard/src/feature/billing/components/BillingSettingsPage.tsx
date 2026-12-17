import * as React from 'react'
import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '#/components/ui/card'
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import { Skeleton } from '#/components/ui/skeleton'
import { Checkbox } from '#/components/ui/checkbox'
import { useBillingMutations, useBillingSettings } from '../hooks/use-billing'

export function BillingSettingsPage() {
  const { t } = useTranslation('billing')
  const { data, isLoading } = useBillingSettings()
  const { updateSettings } = useBillingMutations()

  const [graceDays, setGraceDays] = React.useState('3')
  const [retryHours, setRetryHours] = React.useState('24')
  const [allowManual, setAllowManual] = React.useState(true)
  const [allowPartial, setAllowPartial] = React.useState(true)
  const [allowComplimentary, setAllowComplimentary] = React.useState(true)
  const [legalNameEn, setLegalNameEn] = React.useState('')
  const [legalNameAr, setLegalNameAr] = React.useState('')
  const [supportEmail, setSupportEmail] = React.useState('')

  React.useEffect(() => {
    if (!data) return
    setGraceDays(String(data.gracePeriodDays))
    setRetryHours(String(data.paymentRetryIntervalHours))
    setAllowManual(data.allowManualBilling)
    setAllowPartial(data.allowPartialPayments)
    setAllowComplimentary(data.allowComplimentarySubscriptions)
    setLegalNameEn(data.legalBusinessNameEn ?? '')
    setLegalNameAr(data.legalBusinessNameAr ?? '')
    setSupportEmail(data.supportBillingEmail ?? '')
  }, [data])

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!data) return
    await updateSettings.mutateAsync({
      ...data,
      gracePeriodDays: Number(graceDays),
      paymentRetryIntervalHours: Number(retryHours),
      allowManualBilling: allowManual,
      allowPartialPayments: allowPartial,
      allowComplimentarySubscriptions: allowComplimentary,
      legalBusinessNameEn: legalNameEn || null,
      legalBusinessNameAr: legalNameAr || null,
      supportBillingEmail: supportEmail || null,
      concurrencyStamp: data.concurrencyStamp,
    })
  }

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <PageHeader title={t('settings.title')} description={t('settings.subtitle')} />
        {data && (
          <Badge variant={data.activeEnvironment === 'Live' ? 'default' : 'secondary'}>
            {t(`environment.${data.activeEnvironment}`)} · v{data.version}
          </Badge>
        )}
      </div>

      {isLoading || !data ? (
        <Skeleton className="h-72 w-full rounded-xl" />
      ) : (
        <form onSubmit={handleSave} className="space-y-6">
          <Card>
            <CardHeader>
              <CardTitle className="text-base">{t('settings.title')}</CardTitle>
            </CardHeader>
            <CardContent className="grid gap-4 md:grid-cols-2">
              <div className="space-y-1.5">
                <Label>{t('settings.defaultCurrency')}</Label>
                <Input value={data.defaultCurrency} disabled />
              </div>
              <div className="space-y-1.5">
                <Label>{t('settings.gracePeriodDays')}</Label>
                <Input type="number" min={0} max={30} value={graceDays} onChange={(e) => setGraceDays(e.target.value)} />
              </div>
              <div className="space-y-1.5">
                <Label>{t('settings.retryIntervalHours')}</Label>
                <Input type="number" min={1} max={168} value={retryHours} onChange={(e) => setRetryHours(e.target.value)} />
              </div>
              <div className="space-y-1.5">
                <Label>{t('settings.supportBillingEmail')}</Label>
                <Input type="email" value={supportEmail} onChange={(e) => setSupportEmail(e.target.value)} />
              </div>
              <div className="space-y-1.5">
                <Label>{t('settings.legalBusinessNameEn')}</Label>
                <Input value={legalNameEn} onChange={(e) => setLegalNameEn(e.target.value)} />
              </div>
              <div className="space-y-1.5">
                <Label>{t('settings.legalBusinessNameAr')}</Label>
                <Input value={legalNameAr} onChange={(e) => setLegalNameAr(e.target.value)} />
              </div>

              <div className="flex items-center justify-between rounded-lg border p-3 md:col-span-2">
                <Label>{t('settings.allowManualBilling')}</Label>
                <Checkbox checked={allowManual} onCheckedChange={(v) => setAllowManual(v === true)} />
              </div>
              <div className="flex items-center justify-between rounded-lg border p-3 md:col-span-2">
                <Label>{t('settings.allowPartialPayments')}</Label>
                <Checkbox checked={allowPartial} onCheckedChange={(v) => setAllowPartial(v === true)} />
              </div>
              <div className="flex items-center justify-between rounded-lg border p-3 md:col-span-2">
                <Label>{t('settings.allowComplimentary')}</Label>
                <Checkbox checked={allowComplimentary} onCheckedChange={(v) => setAllowComplimentary(v === true)} />
              </div>
            </CardContent>
          </Card>

          <div className="flex justify-end">
            <Button type="submit" disabled={updateSettings.isPending}>
              {t('settings.save')}
            </Button>
          </div>
        </form>
      )}
    </div>
  )
}
