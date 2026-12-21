import * as React from 'react'
import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Card, CardContent, CardFooter, CardHeader, CardTitle } from '#/components/ui/card'
import { Checkbox } from '#/components/ui/checkbox'
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import { Skeleton } from '#/components/ui/skeleton'
import { Spinner } from '#/components/ui/spinner'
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
          <Badge variant={data.activeEnvironment === 'Live' ? 'default' : 'secondary'} className="px-3 py-1">
            {t(`environment.${data.activeEnvironment}`)} · v{data.version}
          </Badge>
        )}
      </div>

      {isLoading || !data ? (
        <div className="space-y-6">
          <Card>
            <CardHeader className="border-b pb-4">
              <Skeleton className="h-5 w-36" />
            </CardHeader>
            <CardContent className="grid gap-5 p-6 md:grid-cols-2">
              {Array.from({ length: 6 }).map((_, idx) => (
                <div key={`sk-field-${idx}`} className="space-y-2">
                  <Skeleton className="h-4 w-32" />
                  <Skeleton className="h-10 w-full rounded-lg" />
                </div>
              ))}
            </CardContent>
          </Card>

          <Card>
            <CardHeader className="border-b pb-4">
              <Skeleton className="h-5 w-32" />
            </CardHeader>
            <CardContent className="space-y-3 p-6">
              {Array.from({ length: 3 }).map((_, idx) => (
                <div
                  key={`sk-policy-${idx}`}
                  className="flex items-center justify-between gap-4 rounded-lg border px-4 py-3.5"
                >
                  <div className="space-y-1.5">
                    <Skeleton className="h-4 w-44" />
                    <Skeleton className="h-3 w-72 max-w-full" />
                  </div>
                  <Skeleton className="size-4 shrink-0 rounded-sm" />
                </div>
              ))}
            </CardContent>
            <CardFooter className="flex justify-end border-t bg-muted/20 px-6 py-4">
              <Skeleton className="h-9 w-28 rounded-md" />
            </CardFooter>
          </Card>
        </div>
      ) : (
        <form onSubmit={handleSave} className="space-y-6">
          <Card>
            <CardHeader className="border-b pb-4">
              <CardTitle className="text-base">{t('settings.generalSection')}</CardTitle>
            </CardHeader>
            <CardContent className="grid gap-5 p-6 md:grid-cols-2">
              <div className="space-y-1.5">
                <Label>{t('settings.defaultCurrency')}</Label>
                <Input value={data.defaultCurrency} disabled />
              </div>
              <div className="space-y-1.5">
                <Label>{t('settings.gracePeriodDays')}</Label>
                <Input type="number" min={0} max={30} placeholder={t('settings.placeholders.gracePeriodDays')} value={graceDays} onChange={(e) => setGraceDays(e.target.value)} />
              </div>
              <div className="space-y-1.5">
                <Label>{t('settings.retryIntervalHours')}</Label>
                <Input type="number" min={1} max={168} placeholder={t('settings.placeholders.retryIntervalHours')} value={retryHours} onChange={(e) => setRetryHours(e.target.value)} />
              </div>
              <div className="space-y-1.5">
                <Label>{t('settings.supportBillingEmail')}</Label>
                <Input type="email" placeholder={t('settings.placeholders.supportBillingEmail')} value={supportEmail} onChange={(e) => setSupportEmail(e.target.value)} />
              </div>
              <div className="space-y-1.5">
                <Label>{t('settings.legalBusinessNameEn')}</Label>
                <Input dir="ltr" placeholder={t('settings.placeholders.legalBusinessNameEn')} value={legalNameEn} onChange={(e) => setLegalNameEn(e.target.value)} />
              </div>
              <div className="space-y-1.5">
                <Label>{t('settings.legalBusinessNameAr')}</Label>
                <Input dir="rtl" placeholder={t('settings.placeholders.legalBusinessNameAr')} value={legalNameAr} onChange={(e) => setLegalNameAr(e.target.value)} />
              </div>
            </CardContent>
          </Card>

          <Card>
            <CardHeader className="border-b pb-4">
              <CardTitle className="text-base">{t('settings.policiesSection')}</CardTitle>
            </CardHeader>
            <CardContent className="space-y-3 p-6">
              <label className="flex cursor-pointer items-center justify-between gap-4 rounded-lg border bg-background px-4 py-3.5 transition-colors hover:bg-muted/30">
                <div className="space-y-0.5 text-start">
                  <div className="text-sm font-medium">{t('settings.allowManualBilling')}</div>
                  <p className="text-xs text-muted-foreground">{t('settings.allowManualBillingHint')}</p>
                </div>
                <Checkbox
                  checked={allowManual}
                  onCheckedChange={(v) => setAllowManual(v === true)}
                  className="shrink-0"
                />
              </label>

              <label className="flex cursor-pointer items-center justify-between gap-4 rounded-lg border bg-background px-4 py-3.5 transition-colors hover:bg-muted/30">
                <div className="space-y-0.5 text-start">
                  <div className="text-sm font-medium">{t('settings.allowPartialPayments')}</div>
                  <p className="text-xs text-muted-foreground">{t('settings.allowPartialPaymentsHint')}</p>
                </div>
                <Checkbox
                  checked={allowPartial}
                  onCheckedChange={(v) => setAllowPartial(v === true)}
                  className="shrink-0"
                />
              </label>

              <label className="flex cursor-pointer items-center justify-between gap-4 rounded-lg border bg-background px-4 py-3.5 transition-colors hover:bg-muted/30">
                <div className="space-y-0.5 text-start">
                  <div className="text-sm font-medium">{t('settings.allowComplimentary')}</div>
                  <p className="text-xs text-muted-foreground">{t('settings.allowComplimentaryHint')}</p>
                </div>
                <Checkbox
                  checked={allowComplimentary}
                  onCheckedChange={(v) => setAllowComplimentary(v === true)}
                  className="shrink-0"
                />
              </label>
            </CardContent>
            <CardFooter className="flex justify-end border-t bg-muted/20 px-6 py-4">
              <Button type="submit" disabled={updateSettings.isPending}>
                {updateSettings.isPending && <Spinner className="me-1.5 size-4" />}
                {t('settings.save')}
              </Button>
            </CardFooter>
          </Card>
        </form>
      )}
    </div>
  )
}
