import * as React from 'react'
import { HistoryIcon, SearchIcon, SlidersHorizontalIcon, XIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Input } from '#/components/ui/input'
import { ResponsiveRowActions } from '#/components/ui/responsive-row-actions'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '#/components/ui/table'
import { formatLocalDateTime } from '#/lib/date-format'
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import { useFeaturesRegistry } from '../hooks/use-features'
import type {
  FeatureLifecycleStatus,
  FeatureRegistryItem,
} from '../types/feature-types'
import {
  FeatureLifecycleBadge,
  GlobalStatusBadge,
} from './FeatureStatusBadges'
import { GlobalFeatureFlagDialog } from './GlobalFeatureFlagDialog'
import { FeatureActivityDialog } from './FeatureActivityDialog'
import { TablePaginationBar } from './TablePaginationBar'

interface GlobalFlagsTabProps {
  externalLifecycleFilter?: FeatureLifecycleStatus | 'ALL'
  externalGlobalFilter?: string
}

export function GlobalFlagsTab({
  externalLifecycleFilter = 'ALL',
  externalGlobalFilter = 'ALL',
}: GlobalFlagsTabProps) {
  const { t, i18n } = useTranslation('features')
  const canManageGlobal = useHasPlatformPermission(
    'Platform.Features.ManageGlobalFlags',
  )
  const canViewAffected = useHasPlatformPermission(
    'Platform.Features.ViewAffectedTenants',
  )
  const canViewActivity = useHasPlatformPermission(
    'Platform.Features.ViewActivity',
  )

  const [search, setSearch] = React.useState('')
  const [category, setCategory] = React.useState('ALL')
  const [lifecycle, setLifecycle] = React.useState<
    FeatureLifecycleStatus | 'ALL'
  >(externalLifecycleFilter)
  const [globalStatus, setGlobalStatus] = React.useState(externalGlobalFilter)
  const [pageNumber, setPageNumber] = React.useState(1)
  const pageSize = 10

  React.useEffect(() => {
    setLifecycle(externalLifecycleFilter)
    setPageNumber(1)
  }, [externalLifecycleFilter])

  React.useEffect(() => {
    setGlobalStatus(externalGlobalFilter)
    setPageNumber(1)
  }, [externalGlobalFilter])

  const { data: features = [], isLoading, isError } = useFeaturesRegistry({
    search: search.trim() || undefined,
    category: category === 'ALL' ? undefined : category,
    lifecycleStatus: lifecycle === 'ALL' ? undefined : lifecycle,
    globalStatus: globalStatus === 'ALL' ? undefined : globalStatus,
  })

  const totalCount = features.length
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize))
  const safePageNumber = Math.min(pageNumber, totalPages)
  const paginatedFeatures = features.slice(
    (safePageNumber - 1) * pageSize,
    safePageNumber * pageSize,
  )

  const [editingFeature, setEditingFeature] =
    React.useState<FeatureRegistryItem | null>(null)
  const [activityFeature, setActivityFeature] =
    React.useState<FeatureRegistryItem | null>(null)

  const categories = [
    'Operations',
    'Scheduling',
    'Communications',
    'Branding',
    'Analytics',
    'Integrations',
  ]

  return (
    <div className="space-y-4">
      <div className="flex flex-col gap-3 rounded-xl border border-border bg-card p-3 shadow-2xs lg:flex-row lg:flex-nowrap lg:items-center lg:justify-between">
        <div className="relative min-w-[200px] flex-1">
          <SearchIcon className="pointer-events-none absolute top-1/2 start-3 size-4 -translate-y-1/2 text-muted-foreground" />
          <Input
            value={search}
            onChange={(e) => {
              setSearch(e.target.value)
              setPageNumber(1)
            }}
            placeholder={t('filters.searchFeatures')}
            className="ps-9 pe-9"
          />
          {search && (
            <button
              type="button"
              onClick={() => {
                setSearch('')
                setPageNumber(1)
              }}
              aria-label={t('filters.clearSearch')}
              className="absolute top-1/2 end-2.5 -translate-y-1/2 text-muted-foreground hover:text-foreground"
            >
              <XIcon className="size-4" />
            </button>
          )}
        </div>

        <div className="flex flex-wrap items-center gap-2 lg:flex-nowrap lg:shrink-0">
          <Select
            value={category}
            onValueChange={(v) => {
              setCategory(v ?? 'ALL')
              setPageNumber(1)
            }}
          >
            <SelectTrigger className="w-[155px]">
              <SelectValue>
                {category === 'ALL'
                  ? t('filters.allCategories')
                  : (features.find((f) => f.category === category)?.categoryLabel ??
                    category)}
              </SelectValue>
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="ALL">{t('filters.allCategories')}</SelectItem>
              {categories.map((c) => {
                const localized =
                  features.find((f) => f.category === c)?.categoryLabel ?? c
                return (
                  <SelectItem key={c} value={c}>
                    {localized}
                  </SelectItem>
                )
              })}
            </SelectContent>
          </Select>

          <Select
            value={lifecycle}
            onValueChange={(v) => {
              setLifecycle(v ?? 'ALL')
              setPageNumber(1)
            }}
          >
            <SelectTrigger className="w-[155px]">
              <SelectValue>
                {lifecycle === 'ALL'
                  ? t('filters.allLifecycles')
                  : t(`lifecycle.${lifecycle}`)}
              </SelectValue>
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="ALL">{t('filters.allLifecycles')}</SelectItem>
              <SelectItem value="Available">{t('lifecycle.Available')}</SelectItem>
              <SelectItem value="Planned">{t('lifecycle.Planned')}</SelectItem>
              <SelectItem value="Deprecated">
                {t('lifecycle.Deprecated')}
              </SelectItem>
              <SelectItem value="Retired">{t('lifecycle.Retired')}</SelectItem>
            </SelectContent>
          </Select>

          <Select
            value={globalStatus}
            onValueChange={(v) => {
              setGlobalStatus(v ?? 'ALL')
              setPageNumber(1)
            }}
          >
            <SelectTrigger className="w-[155px]">
              <SelectValue>
                {globalStatus === 'ALL'
                  ? t('filters.allGlobalStatuses')
                  : t(`globalStatus.${globalStatus}`)}
              </SelectValue>
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="ALL">
                {t('filters.allGlobalStatuses')}
              </SelectItem>
              <SelectItem value="enabled">
                {t('globalStatus.enabled')}
              </SelectItem>
              <SelectItem value="restricted">
                {t('globalStatus.restricted')}
              </SelectItem>
              <SelectItem value="fullDisable">
                {t('globalStatus.fullDisable')}
              </SelectItem>
              <SelectItem value="planned">
                {t('globalStatus.planned')}
              </SelectItem>
            </SelectContent>
          </Select>
        </div>
      </div>

      <div className="overflow-hidden rounded-xl border border-border bg-card shadow-2xs">
        <Table>
          <TableHeader>
            <TableRow>
              <TableHead>{t('table.feature')}</TableHead>
              <TableHead>{t('table.category')}</TableHead>
              <TableHead>{t('table.lifecycle')}</TableHead>
              <TableHead>{t('table.globalStatus')}</TableHead>
              <TableHead>{t('table.expiration')}</TableHead>
              {canViewAffected && (
                <TableHead>{t('table.affectedTenants')}</TableHead>
              )}
              <TableHead className="text-end">{t('table.actions')}</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {isLoading ? (
              <TableRow>
                <TableCell
                  colSpan={canViewAffected ? 7 : 6}
                  className="py-10 text-center text-muted-foreground"
                >
                  ...
                </TableCell>
              </TableRow>
            ) : isError ? (
              <TableRow>
                <TableCell
                  colSpan={canViewAffected ? 7 : 6}
                  className="py-10 text-center text-destructive"
                >
                  {t('toasts.error')}
                </TableCell>
              </TableRow>
            ) : features.length === 0 ? (
              <TableRow>
                <TableCell
                  colSpan={canViewAffected ? 7 : 6}
                  className="py-10 text-center text-muted-foreground"
                >
                  {t('empty.features')}
                </TableCell>
              </TableRow>
            ) : (
              paginatedFeatures.map((f) => {
                const isUsable =
                  f.lifecycleStatus === 'Available' ||
                  f.lifecycleStatus === 'Deprecated'

                return (
                  <TableRow key={f.key}>
                    <TableCell className="max-w-[260px] whitespace-normal">
                      <div className="font-medium text-foreground">
                        {f.name}
                      </div>
                      <div className="text-xs text-muted-foreground">
                        {f.description}
                      </div>
                      <div className="mt-0.5 font-mono text-[11px] text-muted-foreground/80">
                        {f.key}
                      </div>
                    </TableCell>
                    <TableCell>{f.categoryLabel}</TableCell>
                    <TableCell>
                      <FeatureLifecycleBadge status={f.lifecycleStatus} />
                    </TableCell>
                    <TableCell>
                      <GlobalStatusBadge
                        lifecycleStatus={f.lifecycleStatus}
                        restrictionMode={f.globalRestrictionMode}
                      />
                    </TableCell>
                    <TableCell className="text-xs text-muted-foreground">
                      {f.globalExpiresAt
                        ? formatLocalDateTime(f.globalExpiresAt, i18n.language)
                        : f.globalRestrictionMode !== 'None'
                          ? t('table.noExpiration')
                          : t('table.none')}
                    </TableCell>
                    {canViewAffected && (
                      <TableCell className="font-medium">
                        {f.affectedTenantCount ?? 0}
                      </TableCell>
                    )}
                    <TableCell className="text-end">
                      <ResponsiveRowActions
                        menuLabel={t('table.actions')}
                        actions={[
                          {
                            id: 'configure',
                            label: t('actions.configureGlobal'),
                            icon: SlidersHorizontalIcon,
                            visible: canManageGlobal && isUsable,
                            onSelect: () => setEditingFeature(f),
                          },
                          {
                            id: 'activity',
                            label: t('actions.viewActivity'),
                            icon: HistoryIcon,
                            visible: canViewActivity,
                            onSelect: () => setActivityFeature(f),
                          },
                        ]}
                      />
                    </TableCell>
                  </TableRow>
                )
              })
            )}
          </TableBody>
        </Table>
        <TablePaginationBar
          pageNumber={safePageNumber}
          pageSize={pageSize}
          totalCount={totalCount}
          totalPages={totalPages}
          onPageChange={setPageNumber}
        />
      </div>

      <GlobalFeatureFlagDialog
        feature={editingFeature}
        open={Boolean(editingFeature)}
        onOpenChange={(next) => {
          if (!next) setEditingFeature(null)
        }}
      />

      <FeatureActivityDialog
        featureKey={activityFeature?.key ?? null}
        featureName={activityFeature?.name}
        open={Boolean(activityFeature)}
        onOpenChange={(next) => {
          if (!next) setActivityFeature(null)
        }}
      />
    </div>
  )
}
