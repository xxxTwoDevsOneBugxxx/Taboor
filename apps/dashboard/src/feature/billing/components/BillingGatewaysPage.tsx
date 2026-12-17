import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '#/components/ui/card'
import { Skeleton } from '#/components/ui/skeleton'
import { useBillingMutations, usePaymentGateways } from '../hooks/use-billing'

export function BillingGatewaysPage() {
  const { t, i18n } = useTranslation('billing')
  const { data, isLoading } = usePaymentGateways()
  const { toggleGateway, setDefaultGateway, testGatewayConnection } = useBillingMutations()
  const isAr = i18n.language === 'ar'

  return (
    <div className="space-y-6">
      <PageHeader title={t('gateways.title')} description={t('gateways.subtitle')} />

      {isLoading ? (
        <div className="grid gap-4 md:grid-cols-2">
          <Skeleton className="h-44 w-full rounded-xl" />
          <Skeleton className="h-44 w-full rounded-xl" />
        </div>
      ) : (
        <div className="grid gap-4 md:grid-cols-2">
          {(data ?? []).map((gw) => (
            <Card key={gw.id}>
              <CardHeader className="flex flex-row items-center justify-between">
                <div>
                  <CardTitle className="text-base">{isAr ? gw.displayNameAr : gw.displayNameEn}</CardTitle>
                  <p className="text-xs text-muted-foreground font-mono mt-0.5">
                    {gw.key} · {t(`environment.${gw.environment}`)}
                  </p>
                </div>
                <div className="flex items-center gap-1.5">
                  {gw.isDefault && <Badge>{t('gateways.default')}</Badge>}
                  <Badge variant={gw.isEnabled ? 'default' : 'secondary'}>
                    {gw.isEnabled ? t('gateways.enabled') : t('gateways.disabled')}
                  </Badge>
                </div>
              </CardHeader>
              <CardContent className="space-y-4">
                <div className="flex flex-wrap gap-1.5 text-xs">
                  <Badge variant="outline">Checkout: {gw.supportsCheckout ? 'Yes' : 'No'}</Badge>
                  <Badge variant="outline">Webhooks: {gw.supportsWebhooks ? 'Yes' : 'No'}</Badge>
                  <Badge variant="outline">API Key: {gw.hasApiKey ? 'Configured' : 'Missing'}</Badge>
                  <Badge variant="outline">HMAC: {gw.hasHmacSecret ? 'Configured' : 'Missing'}</Badge>
                </div>

                <div className="flex flex-wrap gap-2">
                  <Button
                    size="sm"
                    variant="outline"
                    onClick={() =>
                      toggleGateway.mutate({
                        id: gw.id,
                        isEnabled: !gw.isEnabled,
                        concurrencyStamp: gw.concurrencyStamp,
                      })
                    }
                  >
                    {gw.isEnabled ? t('gateways.disable') : t('gateways.enable')}
                  </Button>
                  {gw.isEnabled && !gw.isDefault && (
                    <Button
                      size="sm"
                      variant="secondary"
                      onClick={() =>
                        setDefaultGateway.mutate({ id: gw.id, concurrencyStamp: gw.concurrencyStamp })
                      }
                    >
                      {t('gateways.setDefault')}
                    </Button>
                  )}
                  <Button
                    size="sm"
                    variant="ghost"
                    onClick={() => testGatewayConnection.mutate(gw.id)}
                    disabled={testGatewayConnection.isPending}
                  >
                    {t('gateways.testConnection')}
                  </Button>
                </div>
              </CardContent>
            </Card>
          ))}
        </div>
      )}
    </div>
  )
}
