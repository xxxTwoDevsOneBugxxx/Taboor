import * as React from 'react'
import { createFileRoute } from '@tanstack/react-router'
import { DownloadIcon, PlusIcon, ShieldAlertIcon } from 'lucide-react'
import { ExportDialog } from '#/feature/exports/components/ExportDialog'
import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import { Button } from '#/components/ui/button'
import { useIntentionalViewTracking } from '#/feature/history/hooks/use-intentional-view-tracking'
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import { useDebounce } from '#/hooks/use-debounce'
import { SubscriptionsSummaryCards } from '#/feature/subscriptions/components/SubscriptionsSummaryCards'
import type { SubscriptionSummaryFilterKey } from '#/feature/subscriptions/components/SubscriptionsSummaryCards'
import { SubscriptionsToolbar } from '#/feature/subscriptions/components/SubscriptionsToolbar'
import type { SubscriptionSortKey } from '#/feature/subscriptions/components/SubscriptionsToolbar'
import { SubscriptionsTable } from '#/feature/subscriptions/components/SubscriptionsTable'
import { SubscriptionDetailDialog } from '#/feature/subscriptions/components/SubscriptionDetailDialog'
import { CreateSubscriptionDialog } from '#/feature/subscriptions/components/dialogs/CreateSubscriptionDialog'
import { RenewSubscriptionDialog } from '#/feature/subscriptions/components/dialogs/RenewSubscriptionDialog'
import { ChangeSubscriptionPlanDialog } from '#/feature/subscriptions/components/dialogs/ChangeSubscriptionPlanDialog'
import { ExtendTrialDialog } from '#/feature/subscriptions/components/dialogs/ExtendTrialDialog'
import { ConvertTrialDialog } from '#/feature/subscriptions/components/dialogs/ConvertTrialDialog'
import { CancelSubscriptionDialog } from '#/feature/subscriptions/components/dialogs/CancelSubscriptionDialog'
import { UndoCancellationDialog } from '#/feature/subscriptions/components/dialogs/UndoCancellationDialog'
import type { SubscriptionActionTarget } from '#/feature/subscriptions/components/dialogs/SubscriptionActionTarget'
import {
  useSubscriptionFilterMetadata,
  useSubscriptions,
  useSubscriptionsSummary,
} from '#/feature/subscriptions/hooks/use-subscriptions'
import type { PlatformSubscriptionListItem } from '#/feature/subscriptions/types/subscription-types'
import type { BillingCycle, SubscriptionStatus } from '#/feature/tenants/types/tenant-types'

export const Route = createFileRoute('/_authenticated/_platformAdmin/subscriptions')({
  component: SubscriptionsPage,
})

function toActionTarget(item: PlatformSubscriptionListItem): SubscriptionActionTarget {
  return {
    id: item.id,
    tenantId: item.tenantId,
    tenantName: item.tenantName,
    planId: item.planId,
    planName: item.planName,
    planPriceId: item.planPriceId,
    agreedPrice: item.agreedPrice,
    currency: item.currency,
    billingCycle: item.billingCycle,
    status: item.status,
    startDate: item.startDate,
    endDate: item.endDate,
    trialEndsAt: item.trialEndsAt,
    autoRenew: item.autoRenew,
    cancelAtPeriodEnd: item.cancelAtPeriodEnd,
    scheduledCancellationEffectiveAt: item.scheduledCancellationEffectiveAt,
    concurrencyStamp: item.concurrencyStamp,
  }
}

export function SubscriptionsPage() {
  const { t } = useTranslation(['subscriptions', 'reports'])
  const [exportOpen, setExportOpen] = React.useState(false)
  const canExport = useHasPlatformPermission('Platform.Subscriptions.Export')

  const canView = useHasPlatformPermission('Platform.Subscriptions.View')
  const canCreate = useHasPlatformPermission('Platform.Subscriptions.Create')
  const canRenew = useHasPlatformPermission('Platform.Subscriptions.Renew')
  const canChangePlan = useHasPlatformPermission('Platform.Subscriptions.ChangePlan')
  const canExtendTrial = useHasPlatformPermission('Platform.Subscriptions.ExtendTrial')
  const canConvertTrial = useHasPlatformPermission('Platform.Subscriptions.ConvertTrial')
  const canCancel = useHasPlatformPermission('Platform.Subscriptions.Cancel')
  const canUndoCancellation = useHasPlatformPermission('Platform.Subscriptions.UndoCancellation')
  const canViewUsage = useHasPlatformPermission('Platform.Subscriptions.ViewUsage')
  const canViewHistory = useHasPlatformPermission('Platform.Subscriptions.ViewHistory')
  const canViewActivity = useHasPlatformPermission('Platform.Subscriptions.ViewActivity')

  useIntentionalViewTracking(
    canView,
    {
      moduleKey: 'subscriptions',
      entityType: 'TenantSubscription',
      entityId: 'list',
      resourceName: 'Subscriptions Management',
    },
    'subscriptions-list',
    { skipOnReload: true },
  )

  const [search, setSearch] = React.useState('')
  const debouncedSearch = useDebounce(search, 300)

  const [summaryKey, setSummaryKey] = React.useState<SubscriptionSummaryFilterKey>('total')
  const [status, setStatus] = React.useState('all')
  const [planId, setPlanId] = React.useState('all')
  const [billingCycle, setBillingCycle] = React.useState('all')
  const [autoRenew, setAutoRenew] = React.useState('all')
  const [cancelAtPeriodEnd, setCancelAtPeriodEnd] = React.useState('all')
  const [expirationPreset, setExpirationPreset] = React.useState('all')
  const [expirationFrom, setExpirationFrom] = React.useState('')
  const [expirationTo, setExpirationTo] = React.useState('')
  const [sortKey, setSortKey] = React.useState<SubscriptionSortKey>('createdAt_desc')
  const [pageNumber, setPageNumber] = React.useState(1)
  const [pageSize, setPageSize] = React.useState(20)

  const [detailId, setDetailId] = React.useState<string | null>(null)
  const [detailOpen, setDetailOpen] = React.useState(false)
  const [createOpen, setCreateOpen] = React.useState(false)
  const [activeTarget, setActiveTarget] = React.useState<SubscriptionActionTarget | null>(null)
  const [activeDialog, setActiveDialog] = React.useState<
    'renew' | 'changePlan' | 'extendTrial' | 'convertTrial' | 'cancel' | 'undoCancel' | null
  >(null)

  const handleSummarySelect = (key: SubscriptionSummaryFilterKey) => {
    setSummaryKey(key)
    setPageNumber(1)
    if (key === 'total') {
      setStatus('all')
      setExpirationPreset('all')
      setExpirationFrom('')
      setExpirationTo('')
    } else if (key === 'expiringSoon') {
      setStatus('all')
      setExpirationPreset('within7days')
    } else {
      setExpirationPreset('all')
      const map: Record<string, string> = {
        active: 'Active',
        trialing: 'Trialing',
        expired: 'Expired',
        canceled: 'Canceled',
      }
      setStatus(map[key] ?? 'all')
    }
  }

  const handleResetFilters = () => {
    setSummaryKey('total')
    setStatus('all')
    setPlanId('all')
    setBillingCycle('all')
    setAutoRenew('all')
    setCancelAtPeriodEnd('all')
    setExpirationPreset('all')
    setExpirationFrom('')
    setExpirationTo('')
    setPageNumber(1)
  }

  const [sortBy, sortDirection] = sortKey.split('_') as [string, 'asc' | 'desc']

  const queryParams = React.useMemo(
    () => ({
      search: debouncedSearch.trim() || undefined,
      status: status !== 'all' ? (status as SubscriptionStatus) : undefined,
      planId: planId !== 'all' ? Number(planId) : undefined,
      billingCycle: billingCycle !== 'all' ? (billingCycle as BillingCycle) : undefined,
      autoRenew: autoRenew === 'all' ? undefined : autoRenew === 'true',
      cancelAtPeriodEnd:
        cancelAtPeriodEnd === 'all' ? undefined : cancelAtPeriodEnd === 'true',
      expiringSoon: summaryKey === 'expiringSoon' ? true : undefined,
      expirationPreset:
        expirationPreset !== 'all' && expirationPreset !== 'custom'
          ? expirationPreset
          : undefined,
      expirationFrom:
        expirationPreset === 'custom' && expirationFrom ? expirationFrom : undefined,
      expirationTo:
        expirationPreset === 'custom' && expirationTo ? expirationTo : undefined,
      sortBy,
      sortDirection,
      pageNumber,
      pageSize,
    }),
    [
      debouncedSearch,
      status,
      planId,
      billingCycle,
      autoRenew,
      cancelAtPeriodEnd,
      summaryKey,
      expirationPreset,
      expirationFrom,
      expirationTo,
      sortBy,
      sortDirection,
      pageNumber,
      pageSize,
    ],
  )

  const summaryQuery = useSubscriptionsSummary(canView)
  const metadataQuery = useSubscriptionFilterMetadata(canView)
  const listQuery = useSubscriptions(queryParams, canView)

  const activeFiltersCount = [
    status !== 'all',
    planId !== 'all',
    billingCycle !== 'all',
    autoRenew !== 'all',
    cancelAtPeriodEnd !== 'all',
    expirationPreset !== 'all',
  ].filter(Boolean).length

  if (!canView) {
    return (
      <div className="space-y-6">
        <PageHeader title={t('title')} description={t('description')} />
        <div className="flex flex-col items-center justify-center rounded-xl border border-border bg-card p-12 text-center">
          <ShieldAlertIcon className="size-10 text-muted-foreground" />
          <p className="mt-3 text-sm text-muted-foreground">
            {t('states.unauthorized')}
          </p>
        </div>
      </div>
    )
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title={t('title')}
        description={t('description')}
        actions={
          <div className="flex items-center gap-2">
            {canExport && (
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={() => setExportOpen(true)}
                className="gap-1.5"
              >
                <DownloadIcon className="size-4" />
                <span className="hidden sm:inline">{t('reports:actions.export')}</span>
              </Button>
            )}
            {canCreate && (
              <Button onClick={() => setCreateOpen(true)} size="sm" className="gap-1.5">
                <PlusIcon className="size-4" />
                <span>{t('actions.createSubscription')}</span>
              </Button>
            )}
          </div>
        }
      />

      <SubscriptionsSummaryCards
        summary={summaryQuery.data}
        selectedKey={summaryKey}
        onSelect={handleSummarySelect}
        isLoading={summaryQuery.isLoading}
        isError={summaryQuery.isError}
      />

      <SubscriptionsToolbar
        search={search}
        onSearchChange={(val) => {
          setSearch(val)
          setPageNumber(1)
        }}
        status={status}
        onStatusChange={(val) => {
          setStatus(val)
          setSummaryKey('total')
          setPageNumber(1)
        }}
        planId={planId}
        onPlanIdChange={(val) => {
          setPlanId(val)
          setPageNumber(1)
        }}
        billingCycle={billingCycle}
        onBillingCycleChange={(val) => {
          setBillingCycle(val)
          setPageNumber(1)
        }}
        autoRenew={autoRenew}
        onAutoRenewChange={(val) => {
          setAutoRenew(val)
          setPageNumber(1)
        }}
        cancelAtPeriodEnd={cancelAtPeriodEnd}
        onCancelAtPeriodEndChange={(val) => {
          setCancelAtPeriodEnd(val)
          setPageNumber(1)
        }}
        expirationPreset={expirationPreset}
        onExpirationPresetChange={(val) => {
          setExpirationPreset(val)
          setPageNumber(1)
        }}
        expirationFrom={expirationFrom}
        onExpirationFromChange={(val) => {
          setExpirationFrom(val)
          setPageNumber(1)
        }}
        expirationTo={expirationTo}
        onExpirationToChange={(val) => {
          setExpirationTo(val)
          setPageNumber(1)
        }}
        sortKey={sortKey}
        onSortKeyChange={(val) => {
          setSortKey(val)
          setPageNumber(1)
        }}
        plans={metadataQuery.data?.plans ?? []}
        activeFiltersCount={activeFiltersCount}
        onResetFilters={handleResetFilters}
      />

      <SubscriptionsTable
        items={listQuery.data?.items ?? []}
        isLoading={listQuery.isLoading}
        isError={listQuery.isError}
        pageNumber={pageNumber}
        pageSize={pageSize}
        totalCount={listQuery.data?.totalCount ?? 0}
        totalPages={listQuery.data?.totalPages ?? 1}
        onPageChange={setPageNumber}
        onPageSizeChange={(size) => {
          setPageSize(size)
          setPageNumber(1)
        }}
        canRenew={canRenew}
        canChangePlan={canChangePlan}
        canExtendTrial={canExtendTrial}
        canConvertTrial={canConvertTrial}
        canCancel={canCancel}
        canUndoCancellation={canUndoCancellation}
        onViewDetails={(item) => {
          setDetailId(item.id)
          setDetailOpen(true)
        }}
        onRenew={(item) => {
          setActiveTarget(toActionTarget(item))
          setActiveDialog('renew')
        }}
        onChangePlan={(item) => {
          setActiveTarget(toActionTarget(item))
          setActiveDialog('changePlan')
        }}
        onExtendTrial={(item) => {
          setActiveTarget(toActionTarget(item))
          setActiveDialog('extendTrial')
        }}
        onConvertTrial={(item) => {
          setActiveTarget(toActionTarget(item))
          setActiveDialog('convertTrial')
        }}
        onScheduleCancel={(item) => {
          setActiveTarget(toActionTarget(item))
          setActiveDialog('cancel')
        }}
        onUndoCancel={(item) => {
          setActiveTarget(toActionTarget(item))
          setActiveDialog('undoCancel')
        }}
      />

      <SubscriptionDetailDialog
        subscriptionId={detailId}
        open={detailOpen}
        onOpenChange={setDetailOpen}
        canViewUsage={canViewUsage}
        canViewHistory={canViewHistory}
        canViewActivity={canViewActivity}
      />

      <CreateSubscriptionDialog
        open={createOpen}
        onOpenChange={setCreateOpen}
      />

      <RenewSubscriptionDialog
        subscription={activeTarget}
        open={activeDialog === 'renew'}
        onOpenChange={(next) => {
          if (!next) setActiveDialog(null)
        }}
      />

      <ChangeSubscriptionPlanDialog
        subscription={activeTarget}
        open={activeDialog === 'changePlan'}
        onOpenChange={(next) => {
          if (!next) setActiveDialog(null)
        }}
      />

      <ExtendTrialDialog
        subscription={activeTarget}
        open={activeDialog === 'extendTrial'}
        onOpenChange={(next) => {
          if (!next) setActiveDialog(null)
        }}
      />

      <ConvertTrialDialog
        subscription={activeTarget}
        open={activeDialog === 'convertTrial'}
        onOpenChange={(next) => {
          if (!next) setActiveDialog(null)
        }}
      />

      <CancelSubscriptionDialog
        subscription={activeTarget}
        open={activeDialog === 'cancel'}
        onOpenChange={(next) => {
          if (!next) setActiveDialog(null)
        }}
      />

      <UndoCancellationDialog
        subscription={activeTarget}
        open={activeDialog === 'undoCancel'}
        onOpenChange={(next) => {
          if (!next) setActiveDialog(null)
        }}
      />

      <ExportDialog
        moduleKey="Subscriptions"
        open={exportOpen}
        onOpenChange={setExportOpen}
        parameters={{
          search: debouncedSearch || undefined,
          filters: {
            status: status !== 'all' ? status : undefined,
            billingCycle: billingCycle !== 'all' ? billingCycle : undefined,
          },
        }}
      />
    </div>
  )
}
