import * as React from 'react'
import { useTranslation } from 'react-i18next'
import {
  CheckCircle2Icon,
  CreditCardIcon,
  KeyRoundIcon,
  Settings2Icon,
  ShieldCheckIcon,
  WebhookIcon,
  WifiIcon,
  XCircleIcon,
} from 'lucide-react'
import PageHeader from '#/components/layout/PageHeader'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Card, CardContent, CardFooter, CardHeader, CardTitle } from '#/components/ui/card'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import { SegmentedControl } from '#/components/ui/segmented-control'
import { Skeleton } from '#/components/ui/skeleton'
import { Spinner } from '#/components/ui/spinner'
import { useBillingMutations, usePaymentGateways } from '../hooks/use-billing'
import type { PaymentGatewayItem } from '../billing-types'

export function BillingGatewaysPage() {
  const { t, i18n } = useTranslation('billing')
  const { data, isLoading } = usePaymentGateways()
  const {
    toggleGateway,
    setDefaultGateway,
    testGatewayConnection,
    updateGatewayConfiguration,
    updateGatewayCredentials,
  } = useBillingMutations()
  const isAr = i18n.language === 'ar'

  const [editingGateway, setEditingGateway] = React.useState<PaymentGatewayItem | null>(null)
  const [dialogOpen, setDialogOpen] = React.useState(false)
  const closeTimeoutRef = React.useRef<ReturnType<typeof setTimeout> | null>(null)
  const [activeTab, setActiveTab] = React.useState<'config' | 'credentials'>('config')
  const [testingGatewayId, setTestingGatewayId] = React.useState<string | null>(null)
  const [merchantId, setMerchantId] = React.useState('')
  const [integrationId, setIntegrationId] = React.useState('')
  const [iframeId, setIframeId] = React.useState('')
  const [publicKey, setPublicKey] = React.useState('')

  const [apiKey, setApiKey] = React.useState('')
  const [secretKey, setSecretKey] = React.useState('')
  const [hmacSecret, setHmacSecret] = React.useState('')

  React.useEffect(() => {
    return () => {
      if (closeTimeoutRef.current) clearTimeout(closeTimeoutRef.current)
    }
  }, [])

  const openConfigureDialog = (gw: PaymentGatewayItem) => {
    if (closeTimeoutRef.current) {
      clearTimeout(closeTimeoutRef.current)
      closeTimeoutRef.current = null
    }
    setEditingGateway(gw)
    setDialogOpen(true)
    setActiveTab('config')
    setMerchantId(gw.merchantId ?? '')
    setIntegrationId(gw.integrationId ?? '')
    setIframeId(gw.iframeId ?? '')
    setPublicKey(gw.publicKey ?? '')
    setApiKey('')
    setSecretKey('')
    setHmacSecret('')
  }

  const closeConfigureDialog = () => {
    setDialogOpen(false)
    setApiKey('')
    setSecretKey('')
    setHmacSecret('')
    if (closeTimeoutRef.current) clearTimeout(closeTimeoutRef.current)
    closeTimeoutRef.current = setTimeout(() => {
      setEditingGateway(null)
      closeTimeoutRef.current = null
    }, 220)
  }

  const handleSaveConfiguration = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!editingGateway) return
    await updateGatewayConfiguration.mutateAsync({
      id: editingGateway.id,
      payload: {
        displayNameEn: editingGateway.displayNameEn,
        displayNameAr: editingGateway.displayNameAr,
        merchantId: merchantId.trim() || null,
        integrationId: integrationId.trim() || null,
        iframeId: iframeId.trim() || null,
        publicKey: publicKey.trim() || null,
        concurrencyStamp: editingGateway.concurrencyStamp,
      },
    })
    closeConfigureDialog()
  }

  const handleSaveCredentials = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!editingGateway) return
    const trimmedApi = apiKey.trim()
    const trimmedSecret = secretKey.trim()
    const trimmedHmac = hmacSecret.trim()
    if (!trimmedApi && !trimmedSecret && !trimmedHmac) return

    await updateGatewayCredentials.mutateAsync({
      id: editingGateway.id,
      payload: {
        apiKey: trimmedApi || null,
        clearApiKey: false,
        secretKey: trimmedSecret || null,
        clearSecretKey: false,
        hmacSecret: trimmedHmac || null,
        clearHmacSecret: false,
        concurrencyStamp: editingGateway.concurrencyStamp,
      },
    })
    closeConfigureDialog()
  }

  const hasAnyCredentialInput = Boolean(apiKey.trim() || secretKey.trim() || hmacSecret.trim())

  return (
    <div className="space-y-6">
      <PageHeader title={t('gateways.title')} description={t('gateways.subtitle')} />

      {isLoading ? (
        <div className="grid gap-5 md:grid-cols-2">
          {Array.from({ length: 2 }).map((_, idx) => (
            <Card key={`sk-gw-${idx}`} className="flex flex-col overflow-hidden">
              <CardHeader className="flex flex-row items-start justify-between gap-4 border-b pb-4">
                <div className="flex items-center gap-3">
                  <Skeleton className="size-10 shrink-0 rounded-lg" />
                  <div className="space-y-1.5">
                    <Skeleton className="h-4 w-36" />
                    <Skeleton className="h-3 w-28" />
                  </div>
                </div>
                <div className="flex items-center gap-1.5">
                  <Skeleton className="h-5 w-14 rounded-full" />
                  <Skeleton className="h-5 w-14 rounded-full" />
                </div>
              </CardHeader>
              <CardContent className="flex-1 space-y-3 p-5">
                <Skeleton className="h-3.5 w-32" />
                <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-2">
                  {Array.from({ length: 4 }).map((__, capIdx) => (
                    <div
                      key={`sk-cap-${capIdx}`}
                      className="flex items-center justify-between rounded-lg border bg-muted/20 px-3 py-2.5"
                    >
                      <Skeleton className="h-3.5 w-20" />
                      <Skeleton className="h-3.5 w-14" />
                    </div>
                  ))}
                </div>
              </CardContent>
              <CardFooter className="flex items-center justify-between gap-2 border-t bg-muted/20 px-5 py-3">
                <div className="flex items-center gap-2">
                  <Skeleton className="h-8 w-16 rounded-md" />
                  <Skeleton className="h-8 w-24 rounded-md" />
                </div>
                <Skeleton className="h-8 w-28 rounded-md" />
              </CardFooter>
            </Card>
          ))}
        </div>
      ) : (
        <div className="grid gap-5 md:grid-cols-2">
          {(data ?? []).map((gw) => (
            <Card key={gw.id} className="flex flex-col overflow-hidden">
              <CardHeader className="flex flex-row items-start justify-between gap-4 border-b pb-4">
                <div className="flex items-center gap-3">
                  <div className="flex size-10 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary">
                    <CreditCardIcon className="size-5" />
                  </div>
                  <div className="space-y-0.5">
                    <CardTitle className="text-base">{isAr ? gw.displayNameAr : gw.displayNameEn}</CardTitle>
                    <p className="font-mono text-xs text-muted-foreground">
                      {gw.key} · {t(`environment.${gw.environment}`)}
                    </p>
                  </div>
                </div>
                <div className="flex flex-wrap items-center justify-end gap-1.5">
                  {gw.isDefault && <Badge>{t('gateways.default')}</Badge>}
                  <Badge variant={gw.isEnabled ? 'default' : 'secondary'}>
                    {gw.isEnabled ? t('gateways.enabled') : t('gateways.disabled')}
                  </Badge>
                </div>
              </CardHeader>

              <CardContent className="flex-1 space-y-3 p-5">
                <p className="text-xs font-medium text-muted-foreground">{t('gateways.capabilities')}</p>
                <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-2">
                  <div className="flex items-center justify-between rounded-lg border bg-muted/20 px-3 py-2.5 text-xs">
                    <span className="flex items-center gap-2 text-muted-foreground">
                      <CreditCardIcon className="size-3.5" />
                      {t('gateways.checkout')}
                    </span>
                    {gw.supportsCheckout ? (
                      <span className="flex items-center gap-1 font-medium text-emerald-600 dark:text-emerald-400">
                        <CheckCircle2Icon className="size-3.5" />
                        {t('gateways.supported')}
                      </span>
                    ) : (
                      <span className="flex items-center gap-1 text-muted-foreground">
                        <XCircleIcon className="size-3.5" />
                        {t('gateways.notSupported')}
                      </span>
                    )}
                  </div>

                  <div className="flex items-center justify-between rounded-lg border bg-muted/20 px-3 py-2.5 text-xs">
                    <span className="flex items-center gap-2 text-muted-foreground">
                      <WebhookIcon className="size-3.5" />
                      {t('gateways.webhooks')}
                    </span>
                    {gw.supportsWebhooks ? (
                      <span className="flex items-center gap-1 font-medium text-emerald-600 dark:text-emerald-400">
                        <CheckCircle2Icon className="size-3.5" />
                        {t('gateways.supported')}
                      </span>
                    ) : (
                      <span className="flex items-center gap-1 text-muted-foreground">
                        <XCircleIcon className="size-3.5" />
                        {t('gateways.notSupported')}
                      </span>
                    )}
                  </div>

                  <div className="flex items-center justify-between rounded-lg border bg-muted/20 px-3 py-2.5 text-xs">
                    <span className="flex items-center gap-2 text-muted-foreground">
                      <KeyRoundIcon className="size-3.5" />
                      {t('gateways.apiKey')}
                    </span>
                    {gw.hasApiKey ? (
                      <span className="flex items-center gap-1 font-medium text-emerald-600 dark:text-emerald-400">
                        <CheckCircle2Icon className="size-3.5" />
                        {t('gateways.configured')}
                      </span>
                    ) : (
                      <span className="flex items-center gap-1 font-medium text-amber-600 dark:text-amber-400">
                        <XCircleIcon className="size-3.5" />
                        {t('gateways.missing')}
                      </span>
                    )}
                  </div>

                  <div className="flex items-center justify-between rounded-lg border bg-muted/20 px-3 py-2.5 text-xs">
                    <span className="flex items-center gap-2 text-muted-foreground">
                      <ShieldCheckIcon className="size-3.5" />
                      {t('gateways.hmacSecret')}
                    </span>
                    {gw.hasHmacSecret ? (
                      <span className="flex items-center gap-1 font-medium text-emerald-600 dark:text-emerald-400">
                        <CheckCircle2Icon className="size-3.5" />
                        {t('gateways.configured')}
                      </span>
                    ) : (
                      <span className="flex items-center gap-1 font-medium text-amber-600 dark:text-amber-400">
                        <XCircleIcon className="size-3.5" />
                        {t('gateways.missing')}
                      </span>
                    )}
                  </div>
                </div>
              </CardContent>

              <CardFooter className="flex flex-wrap items-center justify-between gap-2 border-t bg-muted/20 px-5 py-3">
                <div className="flex flex-wrap items-center gap-2">
                  <Button
                    size="sm"
                    variant="outline"
                    onClick={() => openConfigureDialog(gw)}
                  >
                    <Settings2Icon className="me-1.5 size-3.5" />
                    {t('gateways.configure')}
                  </Button>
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
                </div>
                <Button
                  size="sm"
                  variant="outline"
                  onClick={() => {
                    setTestingGatewayId(gw.id)
                    testGatewayConnection.mutate(gw.id, {
                      onSettled: () => setTestingGatewayId(null),
                    })
                  }}
                  disabled={testGatewayConnection.isPending}
                >
                  {testingGatewayId === gw.id ? (
                    <Spinner className="me-1.5 size-3.5" />
                  ) : (
                    <WifiIcon className="me-1.5 size-3.5" />
                  )}
                  {t('gateways.testConnection')}
                </Button>
              </CardFooter>
            </Card>
          ))}
        </div>
      )}

      <Dialog open={dialogOpen} onOpenChange={(open) => !open && closeConfigureDialog()}>
        <DialogContent className="flex max-h-[90vh] w-[min(96vw,600px)] max-w-[min(96vw,600px)] flex-col gap-0 overflow-hidden border-border p-0 shadow-lg sm:max-w-[min(96vw,600px)]">
          <DialogHeader className="shrink-0 border-b border-border bg-surface-subtle/40 px-6 py-4 pe-12 text-start">
            <div className="flex items-center gap-3">
              <div className="flex size-10 shrink-0 items-center justify-center rounded-xl bg-primary/10 text-primary">
                <CreditCardIcon className="size-5" />
              </div>
              <div className="min-w-0">
                <div className="flex flex-wrap items-center gap-2">
                  <DialogTitle className="text-base">
                    {editingGateway
                      ? isAr
                        ? editingGateway.displayNameAr
                        : editingGateway.displayNameEn
                      : t('gateways.configureTitle')}
                  </DialogTitle>
                  {editingGateway && (
                    <Badge variant={editingGateway.environment === 'Live' ? 'default' : 'secondary'}>
                      {t(`environment.${editingGateway.environment}`)}
                    </Badge>
                  )}
                </div>
                <DialogDescription className="mt-0.5 text-xs text-muted-foreground">
                  {t('gateways.configureDescription')}
                </DialogDescription>
              </div>
            </div>

            <div className="mt-4 overflow-x-auto">
              <SegmentedControl
                asTabs
                ariaLabel={t('gateways.configureTitle')}
                value={activeTab}
                onValueChange={(v) => setActiveTab(v)}
                options={[
                  { value: 'config', label: t('gateways.configurationSection') },
                  { value: 'credentials', label: t('gateways.credentialsSection') },
                ]}
              />
            </div>
          </DialogHeader>

          {editingGateway && activeTab === 'config' && (
            <form onSubmit={handleSaveConfiguration} className="flex flex-col">
              <div className="space-y-4 px-6 py-5">
                <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                  <div className="space-y-1.5">
                    <Label htmlFor="gw-merchant-id">{t('gateways.merchantId')}</Label>
                    <Input
                      id="gw-merchant-id"
                      dir="ltr"
                      placeholder={t('gateways.merchantIdPlaceholder')}
                      value={merchantId}
                      onChange={(e) => setMerchantId(e.target.value)}
                    />
                  </div>
                  <div className="space-y-1.5">
                    <Label htmlFor="gw-integration-id">{t('gateways.integrationId')}</Label>
                    <Input
                      id="gw-integration-id"
                      dir="ltr"
                      placeholder={t('gateways.integrationIdPlaceholder')}
                      value={integrationId}
                      onChange={(e) => setIntegrationId(e.target.value)}
                    />
                  </div>
                </div>
                <div className="space-y-1.5">
                  <Label htmlFor="gw-iframe-id">{t('gateways.iframeId')}</Label>
                  <Input
                    id="gw-iframe-id"
                    dir="ltr"
                    placeholder={t('gateways.iframeIdPlaceholder')}
                    value={iframeId}
                    onChange={(e) => setIframeId(e.target.value)}
                  />
                </div>
                <div className="space-y-1.5">
                  <Label htmlFor="gw-public-key">{t('gateways.publicKey')}</Label>
                  <Input
                    id="gw-public-key"
                    dir="ltr"
                    autoComplete="off"
                    placeholder={t('gateways.publicKeyPlaceholder')}
                    value={publicKey}
                    onChange={(e) => setPublicKey(e.target.value)}
                  />
                </div>
              </div>
              <DialogFooter className="shrink-0 border-t border-border bg-surface-subtle/30 px-6 py-3.5">
                <Button type="button" variant="outline" onClick={closeConfigureDialog}>
                  {t('gateways.cancel')}
                </Button>
                <Button type="submit" disabled={updateGatewayConfiguration.isPending}>
                  {updateGatewayConfiguration.isPending && (
                    <Spinner className="me-1.5 size-4" />
                  )}
                  {t('gateways.saveConfiguration')}
                </Button>
              </DialogFooter>
            </form>
          )}

          {editingGateway && activeTab === 'credentials' && (
            <form onSubmit={handleSaveCredentials} className="flex flex-col">
              <div className="space-y-4 px-6 py-5">
                <div className="flex items-start gap-2.5 rounded-lg border border-border bg-muted/30 px-3.5 py-2.5 text-xs text-muted-foreground">
                  <ShieldCheckIcon className="mt-0.5 size-4 shrink-0 text-primary" />
                  <span>{t('gateways.credentialsHint')}</span>
                </div>

                <div className="space-y-1.5">
                  <div className="flex items-center justify-between gap-2">
                    <Label htmlFor="gw-api-key">{t('gateways.apiKey')}</Label>
                    <Badge variant={editingGateway.hasApiKey ? 'default' : 'secondary'} className="text-[11px]">
                      {editingGateway.hasApiKey ? t('gateways.configured') : t('gateways.missing')}
                    </Badge>
                  </div>
                  <Input
                    id="gw-api-key"
                    type="password"
                    dir="ltr"
                    autoComplete="off"
                    data-lpignore="true"
                    placeholder={
                      editingGateway.hasApiKey
                        ? t('gateways.secretPlaceholderSet')
                        : t('gateways.secretPlaceholderUnset')
                    }
                    value={apiKey}
                    onChange={(e) => setApiKey(e.target.value)}
                  />
                  <p className="text-[11px] text-muted-foreground">{t('gateways.apiKeyHint')}</p>
                </div>

                <div className="space-y-1.5">
                  <div className="flex items-center justify-between gap-2">
                    <Label htmlFor="gw-secret-key">{t('gateways.secretKey')}</Label>
                    <Badge variant={editingGateway.hasSecretKey ? 'default' : 'secondary'} className="text-[11px]">
                      {editingGateway.hasSecretKey ? t('gateways.configured') : t('gateways.missing')}
                    </Badge>
                  </div>
                  <Input
                    id="gw-secret-key"
                    type="password"
                    dir="ltr"
                    autoComplete="off"
                    data-lpignore="true"
                    placeholder={
                      editingGateway.hasSecretKey
                        ? t('gateways.secretPlaceholderSet')
                        : t('gateways.secretPlaceholderUnset')
                    }
                    value={secretKey}
                    onChange={(e) => setSecretKey(e.target.value)}
                  />
                  <p className="text-[11px] text-muted-foreground">{t('gateways.secretKeyHint')}</p>
                </div>

                <div className="space-y-1.5">
                  <div className="flex items-center justify-between gap-2">
                    <Label htmlFor="gw-hmac-secret">{t('gateways.hmacSecret')}</Label>
                    <Badge variant={editingGateway.hasHmacSecret ? 'default' : 'secondary'} className="text-[11px]">
                      {editingGateway.hasHmacSecret ? t('gateways.configured') : t('gateways.missing')}
                    </Badge>
                  </div>
                  <Input
                    id="gw-hmac-secret"
                    type="password"
                    dir="ltr"
                    autoComplete="off"
                    data-lpignore="true"
                    placeholder={
                      editingGateway.hasHmacSecret
                        ? t('gateways.secretPlaceholderSet')
                        : t('gateways.secretPlaceholderUnset')
                    }
                    value={hmacSecret}
                    onChange={(e) => setHmacSecret(e.target.value)}
                  />
                  <p className="text-[11px] text-muted-foreground">{t('gateways.hmacSecretHint')}</p>
                </div>
              </div>
              <DialogFooter className="shrink-0 border-t border-border bg-surface-subtle/30 px-6 py-3.5">
                <Button type="button" variant="outline" onClick={closeConfigureDialog}>
                  {t('gateways.cancel')}
                </Button>
                <Button
                  type="submit"
                  disabled={!hasAnyCredentialInput || updateGatewayCredentials.isPending}
                >
                  {updateGatewayCredentials.isPending && (
                    <Spinner className="me-1.5 size-4" />
                  )}
                  {t('gateways.saveCredentials')}
                </Button>
              </DialogFooter>
            </form>
          )}
        </DialogContent>
      </Dialog>
    </div>
  )
}
