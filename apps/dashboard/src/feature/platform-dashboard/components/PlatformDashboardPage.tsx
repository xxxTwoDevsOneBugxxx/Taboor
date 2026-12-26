import * as React from 'react'
import { AlertTriangleIcon, FlaskConicalIcon, RefreshCwIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Card, CardContent } from '#/components/ui/card'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { SegmentedControl } from '#/components/ui/segmented-control'
import { Spinner } from '#/components/ui/spinner'
import { useMyPlatformPermissions } from '#/feature/roles/hooks/use-roles'
import { DashboardActionsCard } from './DashboardActionsCard'
import { DashboardActivityCard } from './DashboardActivityCard'
import { DashboardHealthCard } from './DashboardHealthCard'
import { DashboardQuickActions } from './DashboardQuickActions'
import { DashboardSummaryCards } from './DashboardSummaryCards'
import { DashboardTrendsSection } from './DashboardTrendsSection'
import {
  useDashboardBillingSettings,
  usePlatformDashboardActions,
  usePlatformDashboardActivity,
  usePlatformDashboardHealth,
  usePlatformDashboardSummary,
  usePlatformDashboardTrends,
} from '../hooks/use-platform-dashboard'
import type {
  DashboardEnvironment,
  DashboardPeriod,
} from '../platform-dashboard-types'

function createInteractionId(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return `pdash-${crypto.randomUUID()}`
  }
  return `pdash-${Date.now()}-${Math.random().toString(36).slice(2, 8)}`
}

export function PlatformDashboardPage() {
  const { t, i18n } = useTranslation('platformDashboard')
  const { data: permissions } = useMyPlatformPermissions()
  const hasPerm = (perm: string) => Boolean(permissions?.includes(perm))

  const canViewBilling = hasPerm('Platform.Billing.View')
  const canViewAnyActions =
    canViewBilling ||
    hasPerm('Platform.Support.ViewAssigned') ||
    hasPerm('Platform.Support.ViewAll') ||
    hasPerm('Platform.Support.ViewUnassigned')
  const canViewAnyTrends =
    canViewBilling ||
    hasPerm('Platform.Reports.ViewTenants') ||
    hasPerm('Platform.Reports.ViewSubscriptions')
  const canViewHistory = hasPerm('Platform.History.View')
  const canViewHealth = hasPerm('Platform.Settings.SystemHealth.View')

  const {
    data: billingSettings,
    isLoading: isBillingSettingsLoading,
    isError: isBillingSettingsError,
  } = useDashboardBillingSettings(canViewBilling)
  const supportedCurrencies = React.useMemo(() => {
    const list = billingSettings?.supportedCurrencies
      .map((c) => c.trim().toUpperCase())
      .filter(Boolean)
    return list ? [...new Set(list)] : []
  }, [billingSettings?.supportedCurrencies])
  const hasAuthoritativeCurrencies = supportedCurrencies.length > 0

  const [period, setPeriod] = React.useState<DashboardPeriod>('Last30Days')
  const [environment, setEnvironment] = React.useState<DashboardEnvironment>('Live')
  const [previousEnvironment, setPreviousEnvironment] = React.useState<
    DashboardEnvironment | 'None'
  >('None')
  const [currency, setCurrency] = React.useState<string>('')
  const [interactionId, setInteractionId] = React.useState<string>(
    () => createInteractionId(),
  )

  React.useEffect(() => {
    if (!hasAuthoritativeCurrencies) {
      return
    }
    if (!currency || !supportedCurrencies.includes(currency)) {
      const preferred = billingSettings?.defaultCurrency.trim().toUpperCase()
      const next =
        preferred && supportedCurrencies.includes(preferred)
          ? preferred
          : supportedCurrencies[0]
      setCurrency(next)
    }
  }, [
    billingSettings?.defaultCurrency,
    currency,
    hasAuthoritativeCurrencies,
    supportedCurrencies,
  ])

  const handlePeriodChange = (next: DashboardPeriod) => {
    if (next === period) return
    setPeriod(next)
    if (environment === 'Test') {
      setInteractionId(createInteractionId())
    }
  }

  const handleCurrencyChange = (next: string) => {
    if (next === currency) return
    setCurrency(next)
    if (environment === 'Test') {
      setInteractionId(createInteractionId())
    }
  }

  const handleEnvironmentChange = (next: DashboardEnvironment) => {
    if (next === environment) return
    setPreviousEnvironment(environment)
    setEnvironment(next)
    if (next === 'Test') {
      setInteractionId(createInteractionId())
    }
  }

  const effectiveEnvironment: DashboardEnvironment = canViewBilling
    ? environment
    : 'Live'

  const {
    data: summary,
    isLoading,
    isFetching,
    isError,
    refetch,
  } = usePlatformDashboardSummary({
    period,
    environment: effectiveEnvironment,
    currency,
    interactionId: effectiveEnvironment === 'Test' ? interactionId : undefined,
    previousEnvironment:
      effectiveEnvironment === 'Test' ? previousEnvironment : undefined,
  })

  const actionsQuery = usePlatformDashboardActions({
    environment: effectiveEnvironment,
    currency,
    interactionId: effectiveEnvironment === 'Test' ? interactionId : undefined,
    previousEnvironment:
      effectiveEnvironment === 'Test' ? previousEnvironment : undefined,
    enabled: canViewAnyActions,
  })

  const trendsQuery = usePlatformDashboardTrends({
    period,
    environment: effectiveEnvironment,
    currency,
    interactionId: effectiveEnvironment === 'Test' ? interactionId : undefined,
    previousEnvironment:
      effectiveEnvironment === 'Test' ? previousEnvironment : undefined,
    enabled: canViewAnyTrends,
  })

  const activityQuery = usePlatformDashboardActivity({
    environment: effectiveEnvironment,
    enabled: canViewHistory,
  })

  const healthQuery = usePlatformDashboardHealth({
    enabled: canViewHealth,
  })

  const isAnyFetching =
    isFetching ||
    actionsQuery.isFetching ||
    trendsQuery.isFetching ||
    activityQuery.isFetching ||
    healthQuery.isFetching

  const handleRefreshAll = () => {
    void refetch()
    if (canViewAnyActions) void actionsQuery.refetch()
    if (canViewAnyTrends) void trendsQuery.refetch()
    if (canViewHistory) void activityQuery.refetch()
    if (canViewHealth) void healthQuery.refetch()
  }

  const isTestMode =
    canViewBilling &&
    (effectiveEnvironment === 'Test' || Boolean(summary?.isTestPreview))

  const locale = i18n.language.startsWith('ar') ? 'ar-EG' : 'en-US'
  const timestamps = [
    summary?.generatedAtUtc,
    actionsQuery.data?.generatedAtUtc,
    trendsQuery.data?.generatedAtUtc,
    activityQuery.data?.generatedAtUtc,
    healthQuery.data?.generatedAtUtc,
  ].filter((ts): ts is string => Boolean(ts))
  const latestTimestamp =
    timestamps.length > 0
      ? timestamps.reduce((max, cur) => (cur > max ? cur : max))
      : null
  const lastUpdatedLabel = latestTimestamp
    ? t('lastUpdated', {
        time: new Date(latestTimestamp).toLocaleTimeString(locale, {
          hour: '2-digit',
          minute: '2-digit',
        }),
      })
    : null

  return (
    <div className="min-w-0 space-y-4 sm:space-y-6">
      <PageHeader
        title={t('title')}
        description={t('subtitle')}
      />
          <div className="flex min-w-0 w-full flex-wrap items-center gap-2">
            <SegmentedControl<DashboardPeriod>
              asTabs
              ariaLabel={t('controls.period')}
              value={period}
              onValueChange={handlePeriodChange}
              options={[
                { value: 'Last7Days', label: t('controls.periodLast7Days') },
                { value: 'Last30Days', label: t('controls.periodLast30Days') },
                { value: 'Last90Days', label: t('controls.periodLast90Days') },
              ]}
              className="max-w-full overflow-x-auto"
            />

            {canViewBilling && (
              <>
                <SegmentedControl<DashboardEnvironment>
                  asTabs
                  ariaLabel={t('controls.environment')}
                  value={environment}
                  onValueChange={handleEnvironmentChange}
                  options={[
                    { value: 'Live', label: t('controls.envLive') },
                    { value: 'Test', label: t('controls.envTest') },
                  ]}
                />

                <Select
                  value={hasAuthoritativeCurrencies ? currency : ''}
                  disabled={!hasAuthoritativeCurrencies}
                  onValueChange={(value) => {
                    if (value) handleCurrencyChange(value)
                  }}
                >
                  <SelectTrigger
                    aria-label={t('controls.currency')}
                    data-testid="dashboard-currency-select"
                    className="h-8 w-[112px] text-xs"
                  >
                    <SelectValue
                      placeholder={
                        isBillingSettingsLoading
                          ? t('controls.currencyLoading')
                          : isBillingSettingsError
                            ? t('controls.currencyError')
                            : t('controls.currencyUnavailable')
                      }
                    />
                  </SelectTrigger>
                  <SelectContent>
                    {supportedCurrencies.map((code) => (
                      <SelectItem key={code} value={code}>
                        {code}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </>
            )}

            <Button
              type="button"
              variant="outline"
              size="sm"
              disabled={isAnyFetching}
              onClick={handleRefreshAll}
              className="h-8 min-w-[96px] gap-1.5"
            >
              {isAnyFetching ? (
                <>
                  <Spinner className="size-3.5" />
                  <span>{t('refreshing')}</span>
                </>
              ) : (
                <>
                  <RefreshCwIcon className="size-3.5" />
                  <span>{t('refresh')}</span>
                </>
              )}
            </Button>
          </div>

      {isTestMode && (
        <div
          role="status"
          className="flex flex-wrap items-center gap-2.5 rounded-xl border border-amber-500/40 bg-amber-500/10 px-4 py-3 text-xs font-medium text-amber-900 dark:text-amber-200"
        >
          <Badge
            variant="outline"
            data-testid="test-mode-badge"
            className="shrink-0 gap-1.5 border-amber-500/50 bg-amber-500/15 text-xs font-semibold text-amber-800 dark:text-amber-300"
          >
            <FlaskConicalIcon className="size-3.5" aria-hidden="true" />
            {t('testModeBadge')}
          </Badge>
          <span className="min-w-0 flex-1 basis-48">{t('testModeBanner')}</span>
        </div>
      )}

      {isError && (
        <Card className="border-destructive/30">
          <CardContent className="flex flex-wrap items-center justify-between gap-3 px-5 py-4">
            <div className="flex items-start gap-2.5">
              <AlertTriangleIcon className="mt-0.5 size-4 shrink-0 text-destructive" />
              <div>
                <p className="text-sm font-medium text-foreground">
                  {t('loadErrorTitle')}
                </p>
                <p className="text-xs text-muted-foreground">
                  {t('loadErrorDescription')}
                </p>
              </div>
            </div>
            <Button
              type="button"
              variant="outline"
              size="sm"
              onClick={() => void refetch()}
            >
              {t('retry')}
            </Button>
          </CardContent>
        </Card>
      )}

      <section aria-label={t('title')} className="space-y-2">
        <DashboardSummaryCards summary={summary} isLoading={isLoading} />
        {lastUpdatedLabel && !isLoading && (
          <p className="text-end text-xs text-muted-foreground">
            {lastUpdatedLabel}
          </p>
        )}
      </section>

      <div className="grid min-w-0 grid-cols-1 items-stretch gap-4 xl:grid-cols-2 [&>*]:min-w-0">
        <DashboardActionsCard
          actions={actionsQuery.data}
          isLoading={actionsQuery.isLoading}
          isError={actionsQuery.isError}
        />
        <DashboardQuickActions />
      </div>

      <DashboardTrendsSection
        trends={trendsQuery.data}
        isLoading={trendsQuery.isLoading}
        isError={trendsQuery.isError}
      />

      <DashboardActivityCard
        activity={activityQuery.data}
        isLoading={activityQuery.isLoading}
        isError={activityQuery.isError}
      />

      <DashboardHealthCard
        health={healthQuery.data}
        isLoading={healthQuery.isLoading}
        isError={healthQuery.isError}
      />
    </div>
  )
}
