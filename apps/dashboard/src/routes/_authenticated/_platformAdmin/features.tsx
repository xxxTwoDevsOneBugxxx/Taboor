import * as React from 'react'
import { createFileRoute, useBlocker } from '@tanstack/react-router'
import { DownloadIcon, ShieldAlertIcon } from 'lucide-react'
import { ExportDialog } from '#/feature/exports/components/ExportDialog'
import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import { Button } from '#/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
import { SegmentedControl } from '#/components/ui/segmented-control'
import { useIntentionalViewTracking } from '#/feature/history/hooks/use-intentional-view-tracking'
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import { FeatureOverridesTab } from '#/feature/features/components/FeatureOverridesTab'
import {
  FeaturesSummaryCards,
} from '#/feature/features/components/FeaturesSummaryCards'
import type { FeatureSummaryCardKey } from '#/feature/features/components/FeaturesSummaryCards'
import { GlobalFlagsTab } from '#/feature/features/components/GlobalFlagsTab'
import { PlanEntitlementsTab } from '#/feature/features/components/PlanEntitlementsTab'
import { useFeaturesSummary } from '#/feature/features/hooks/use-features'
import type { FeatureLifecycleStatus } from '#/feature/features/types/feature-types'

export const Route = createFileRoute('/_authenticated/_platformAdmin/features')({
  component: FeaturesPage,
})

type FeaturesTab = 'globalFlags' | 'plans' | 'tenants' | 'branches'

export function FeaturesPage() {
  const { t } = useTranslation(['features', 'reports'])
  const canView = useHasPlatformPermission('Platform.Features.View')
  const canExport = useHasPlatformPermission('Platform.Features.Export')
  const [exportOpen, setExportOpen] = React.useState(false)

  const [tab, setTab] = React.useState<FeaturesTab>('globalFlags')
  const [hasUnsavedPlanChanges, setHasUnsavedPlanChanges] =
    React.useState(false)
  const [pendingTabSwitch, setPendingTabSwitch] =
    React.useState<FeaturesTab | null>(null)
  const [selectedSummary, setSelectedSummary] =
    React.useState<FeatureSummaryCardKey | null>(null)
  const [lifecycleFilter, setLifecycleFilter] = React.useState<
    FeatureLifecycleStatus | 'ALL'
  >('ALL')
  const [globalFilter, setGlobalFilter] = React.useState('ALL')

  const [blockerOpen, setBlockerOpen] = React.useState(false)
  const blockerActionsRef = React.useRef<{
    proceed?: () => void
    reset?: () => void
  }>({})

  const handleTabChange = (nextTab: FeaturesTab) => {
    if (nextTab === tab) return
    if (tab === 'plans' && hasUnsavedPlanChanges) {
      setPendingTabSwitch(nextTab)
      return
    }
    setTab(nextTab)
  }

  useIntentionalViewTracking(
    canView,
    {
      moduleKey: 'features',
      entityType: 'Feature',
      entityId: 'platform-features',
      resourceName: 'PlatformFeatures',
    },
    'features-page',
  )

  const {
    data: summary,
    isLoading: isSummaryLoading,
    isError: isSummaryError,
  } = useFeaturesSummary(canView)

  const handleSummarySelect = (key: FeatureSummaryCardKey) => {
    const next = selectedSummary === key ? null : key
    setSelectedSummary(next)

    const applySummary = () => {
      if (!next || next === 'total') {
        setTab('globalFlags')
        setLifecycleFilter('ALL')
        setGlobalFilter('ALL')
      } else if (next === 'available') {
        setTab('globalFlags')
        setLifecycleFilter('Available')
        setGlobalFilter('ALL')
      } else if (next === 'planned') {
        setTab('globalFlags')
        setLifecycleFilter('Planned')
        setGlobalFilter('ALL')
      } else if (next === 'globallyRestricted') {
        setTab('globalFlags')
        setLifecycleFilter('ALL')
        setGlobalFilter('restricted')
      } else if (next === 'tenantOverrides') {
        setTab('tenants')
      } else {
        setTab('branches')
      }
    }

    if (tab === 'plans' && hasUnsavedPlanChanges) {
      const targetTab: FeaturesTab =
        next === 'tenantOverrides'
          ? 'tenants'
          : next === 'branchOverrides'
            ? 'branches'
            : 'globalFlags'
      setPendingTabSwitch(targetTab)
      return
    }

    applySummary()
  }

  if (!canView) {
    return (
      <div className="space-y-6">
        <PageHeader
        title={t('title')}
        description={t('subtitle')}
        actions={
          canExport ? (
            <Button
              type="button"
              variant="outline"
              size="sm"
              onClick={() => setExportOpen(true)}
              className="gap-1.5"
            >
              <DownloadIcon className="size-4" />
              <span>{t('reports:actions.export')}</span>
            </Button>
          ) : undefined
        }
      />
        <div className="flex flex-col items-center justify-center gap-3 rounded-2xl border border-border/70 bg-card/85 p-10 text-center">
          <ShieldAlertIcon className="size-8 text-muted-foreground" />
          <p className="text-sm text-muted-foreground">
            {t('toasts.error')}
          </p>
        </div>
      </div>
    )
  }

  return (
    <div className="space-y-6">
      <PageHeader
        title={t('title')}
        description={t('subtitle')}
        actions={
          canExport ? (
            <Button
              type="button"
              variant="outline"
              size="sm"
              onClick={() => setExportOpen(true)}
              className="gap-1.5"
            >
              <DownloadIcon className="size-4" />
              <span>{t('reports:actions.export')}</span>
            </Button>
          ) : undefined
        }
      />

      <FeaturesSummaryCards
        summary={summary}
        isLoading={isSummaryLoading}
        isError={isSummaryError}
        selectedKey={selectedSummary}
        onSelect={handleSummarySelect}
      />

      <div className="flex flex-wrap items-center justify-between gap-3">
        <SegmentedControl
          asTabs
          ariaLabel={t('title')}
          value={tab}
          onValueChange={handleTabChange}
          options={[
            { value: 'globalFlags', label: t('tabs.globalFlags') },
            { value: 'plans', label: t('tabs.plans') },
            { value: 'tenants', label: t('tabs.tenants') },
            { value: 'branches', label: t('tabs.branches') },
          ]}
        />
      </div>

      {tab === 'globalFlags' && (
        <GlobalFlagsTab
          externalLifecycleFilter={lifecycleFilter}
          externalGlobalFilter={globalFilter}
        />
      )}
      {tab === 'plans' && (
        <PlanEntitlementsTab onDirtyChange={setHasUnsavedPlanChanges} />
      )}
      {tab === 'tenants' && <FeatureOverridesTab scope="Tenant" />}
      {tab === 'branches' && <FeatureOverridesTab scope="Branch" />}

      <RouterBlockerBoundary>
        <RouterUnsavedBlocker
          when={hasUnsavedPlanChanges}
          onBlockedChange={(blocked, proceed, reset) => {
            blockerActionsRef.current = { proceed, reset }
            setBlockerOpen(blocked)
          }}
        />
      </RouterBlockerBoundary>

      <Dialog
        open={Boolean(pendingTabSwitch) || blockerOpen}
        onOpenChange={(open) => {
          if (!open) {
            setPendingTabSwitch(null)
            if (blockerOpen) {
              blockerActionsRef.current.reset?.()
              setBlockerOpen(false)
            }
          }
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t('planEntitlements.unsavedDialog.title')}</DialogTitle>
            <DialogDescription>
              {t('planEntitlements.unsavedDialog.description')}
            </DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={() => {
                setPendingTabSwitch(null)
                if (blockerOpen) {
                  blockerActionsRef.current.reset?.()
                  setBlockerOpen(false)
                }
              }}
            >
              {t('planEntitlements.unsavedDialog.stay')}
            </Button>
            <Button
              type="button"
              variant="destructive"
              onClick={() => {
                setHasUnsavedPlanChanges(false)
                if (pendingTabSwitch) {
                  setTab(pendingTabSwitch)
                  setPendingTabSwitch(null)
                }
                if (blockerOpen) {
                  blockerActionsRef.current.proceed?.()
                  setBlockerOpen(false)
                }
              }}
            >
              {t('planEntitlements.unsavedDialog.leave')}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
      <ExportDialog
        moduleKey="Features"
        subTab={tab}
        open={exportOpen}
        onOpenChange={setExportOpen}
      />
    </div>
  )
}

function RouterUnsavedBlocker({
  when,
  onBlockedChange,
}: {
  when: boolean
  onBlockedChange: (
    blocked: boolean,
    proceed?: () => void,
    reset?: () => void,
  ) => void
}) {
  const blocker = useBlocker({
    shouldBlockFn: () => when,
    withResolver: true,
  })

  React.useEffect(() => {
    onBlockedChange(
      blocker.status === 'blocked',
      blocker.proceed,
      blocker.reset,
    )
  }, [blocker.status, blocker.proceed, blocker.reset, onBlockedChange])

  return null
}

class RouterBlockerBoundary extends React.Component<
  { children: React.ReactNode },
  { hasError: boolean }
> {
  state = { hasError: false }

  static getDerivedStateFromError() {
    return { hasError: true }
  }

  render() {
    if (this.state.hasError) return null
    return this.props.children
  }
}
