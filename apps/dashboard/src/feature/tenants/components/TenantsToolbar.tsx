import { FilterIcon, RotateCcwIcon, SearchIcon, XIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from '#/components/ui/popover'
import { SegmentedControl } from '#/components/ui/segmented-control'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import type {
  BusinessCategory,
  SubscriptionStatus,
  TenantCreationSource,
  TenantStatus,
} from '../types/tenant-types'

export type TenantViewMode = 'active' | 'deleted'
export type TenantSortOption =
  | 'createdAt_desc'
  | 'createdAt_asc'
  | 'name_asc'
  | 'name_desc'
  | 'planName_asc'

export interface TenantPlanOption {
  id: number
  name: string
}

interface TenantsToolbarProps {
  search: string
  onSearchChange: (val: string) => void
  viewMode: TenantViewMode
  onViewModeChange: (mode: TenantViewMode) => void
  statusFilter: TenantStatus | 'all'
  onStatusFilterChange: (val: TenantStatus | 'all') => void
  subStatusFilter: SubscriptionStatus | 'none' | 'all'
  onSubStatusFilterChange: (val: SubscriptionStatus | 'none' | 'all') => void
  planFilter: string
  onPlanFilterChange: (val: string) => void
  categoryFilter: BusinessCategory | 'all'
  onCategoryFilterChange: (val: BusinessCategory | 'all') => void
  sourceFilter: TenantCreationSource | 'all'
  onSourceFilterChange: (val: TenantCreationSource | 'all') => void
  sortOption: TenantSortOption
  onSortOptionChange: (val: TenantSortOption) => void
  plans: TenantPlanOption[]
  deletedCount?: number
  onReset: () => void
}

const CATEGORIES: BusinessCategory[] = [
  'Healthcare',
  'Banking',
  'Telecommunications',
  'Government',
  'Retail',
  'Restaurants',
  'Other',
  'Unspecified',
]

export function TenantsToolbar({
  search,
  onSearchChange,
  viewMode,
  onViewModeChange,
  statusFilter,
  onStatusFilterChange,
  subStatusFilter,
  onSubStatusFilterChange,
  planFilter,
  onPlanFilterChange,
  categoryFilter,
  onCategoryFilterChange,
  sourceFilter,
  onSourceFilterChange,
  sortOption,
  onSortOptionChange,
  plans,
  deletedCount,
  onReset,
}: TenantsToolbarProps) {
  const { t } = useTranslation('tenants')

  const activeFiltersCount =
    (statusFilter !== 'all' ? 1 : 0) +
    (subStatusFilter !== 'all' ? 1 : 0) +
    (planFilter !== 'all' ? 1 : 0) +
    (categoryFilter !== 'all' ? 1 : 0) +
    (sourceFilter !== 'all' ? 1 : 0)

  const hasAnyActiveFilter =
    Boolean(search.trim()) ||
    activeFiltersCount > 0 ||
    sortOption !== 'createdAt_desc'

  const renderFilterSelects = (vertical = false) => (
    <div
      className={
        vertical
          ? 'grid grid-cols-1 gap-3'
          : 'hidden flex-wrap items-center gap-2 @[1480px]/toolbar:flex'
      }
    >
      {viewMode === 'active' && (
        <Select
          value={statusFilter}
          onValueChange={(v) =>
            onStatusFilterChange((v ?? 'all'))
          }
        >
          <SelectTrigger
            className={vertical ? 'h-8 w-full' : 'h-8 w-[140px]'}
            aria-label={t('toolbar.status')}
          >
            <SelectValue placeholder={t('toolbar.status')}>
              {statusFilter === 'all'
                ? t('toolbar.allStatuses')
                : t(`statuses.${statusFilter}`)}
            </SelectValue>
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="all">{t('toolbar.allStatuses')}</SelectItem>
            <SelectItem value="Active">{t('statuses.Active')}</SelectItem>
            <SelectItem value="Pending">{t('statuses.Pending')}</SelectItem>
            <SelectItem value="Suspended">{t('statuses.Suspended')}</SelectItem>
          </SelectContent>
        </Select>
      )}

      <Select
        value={subStatusFilter}
        onValueChange={(v) =>
          onSubStatusFilterChange(
            (v ?? 'all'),
          )
        }
      >
        <SelectTrigger
          className={vertical ? 'h-8 w-full' : 'h-8 w-auto min-w-[170px] whitespace-nowrap'}
          aria-label={t('toolbar.subStatus')}
        >
          <SelectValue placeholder={t('toolbar.subStatus')}>
            {subStatusFilter === 'all'
              ? t('toolbar.allSubStatuses')
              : subStatusFilter === 'none'
                ? t('toolbar.noSubscription')
                : t(`subStatuses.${subStatusFilter}`)}
          </SelectValue>
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="all">{t('toolbar.allSubStatuses')}</SelectItem>
          <SelectItem value="Active">{t('subStatuses.Active')}</SelectItem>
          <SelectItem value="Trialing">{t('subStatuses.Trialing')}</SelectItem>
          <SelectItem value="PastDue">{t('subStatuses.PastDue')}</SelectItem>
          <SelectItem value="Expired">{t('subStatuses.Expired')}</SelectItem>
          <SelectItem value="Canceled">{t('subStatuses.Canceled')}</SelectItem>
          <SelectItem value="none">{t('toolbar.noSubscription')}</SelectItem>
        </SelectContent>
      </Select>

      <Select
        value={planFilter}
        onValueChange={(v) => onPlanFilterChange(v ?? 'all')}
      >
        <SelectTrigger
          className={vertical ? 'h-8 w-full' : 'h-8 w-[140px]'}
          aria-label={t('toolbar.plan')}
        >
          <SelectValue placeholder={t('toolbar.plan')}>
            {planFilter === 'all'
              ? t('toolbar.allPlans')
              : (plans.find((p) => String(p.id) === planFilter)?.name ?? planFilter)}
          </SelectValue>
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="all">{t('toolbar.allPlans')}</SelectItem>
          {plans.map((plan) => (
            <SelectItem key={plan.id} value={String(plan.id)}>
              {plan.name}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>

      <Select
        value={categoryFilter}
        onValueChange={(v) =>
          onCategoryFilterChange((v ?? 'all'))
        }
      >
        <SelectTrigger
          className={vertical ? 'h-8 w-full' : 'h-8 w-[150px]'}
          aria-label={t('toolbar.category')}
        >
          <SelectValue placeholder={t('toolbar.category')}>
            {categoryFilter === 'all'
              ? t('toolbar.allCategories')
              : t(`categories.${categoryFilter}`)}
          </SelectValue>
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="all">{t('toolbar.allCategories')}</SelectItem>
          {CATEGORIES.map((cat) => (
            <SelectItem key={cat} value={cat}>
              {t(`categories.${cat}`)}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>

      <Select
        value={sourceFilter}
        onValueChange={(v) =>
          onSourceFilterChange((v ?? 'all'))
        }
      >
        <SelectTrigger
          className={vertical ? 'h-8 w-full' : 'h-8 w-[145px]'}
          aria-label={t('toolbar.creationSource')}
        >
          <SelectValue placeholder={t('toolbar.creationSource')}>
            {sourceFilter === 'all'
              ? t('toolbar.allSources')
              : t(`sources.${sourceFilter}`)}
          </SelectValue>
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="all">{t('toolbar.allSources')}</SelectItem>
          <SelectItem value="PlatformAdmin">
            {t('sources.PlatformAdmin')}
          </SelectItem>
          <SelectItem value="SelfService">
            {t('sources.SelfService')}
          </SelectItem>
          <SelectItem value="Unknown">{t('sources.Unknown')}</SelectItem>
        </SelectContent>
      </Select>

      <Select
        value={sortOption}
        onValueChange={(v) =>
          onSortOptionChange((v ?? 'createdAt_desc'))
        }
      >
        <SelectTrigger
          className={vertical ? 'h-8 w-full' : 'h-8 w-[145px]'}
          aria-label={t('toolbar.sortBy')}
        >
          <SelectValue placeholder={t('toolbar.sortBy')}>
            {sortOption === 'createdAt_desc'
              ? t('toolbar.sortCreatedDesc')
              : sortOption === 'createdAt_asc'
                ? t('toolbar.sortCreatedAsc')
                : sortOption === 'name_asc'
                  ? t('toolbar.sortNameAsc')
                  : sortOption === 'name_desc'
                    ? t('toolbar.sortNameDesc')
                    : t('toolbar.sortPlanAsc')}
          </SelectValue>
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="createdAt_desc">
            {t('toolbar.sortCreatedDesc')}
          </SelectItem>
          <SelectItem value="createdAt_asc">
            {t('toolbar.sortCreatedAsc')}
          </SelectItem>
          <SelectItem value="name_asc">{t('toolbar.sortNameAsc')}</SelectItem>
          <SelectItem value="name_desc">{t('toolbar.sortNameDesc')}</SelectItem>
          <SelectItem value="planName_asc">
            {t('toolbar.sortPlanAsc')}
          </SelectItem>
        </SelectContent>
      </Select>
    </div>
  )

  return (
    <div className="@container/toolbar rounded-xl border border-border bg-card p-3 shadow-2xs">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex min-w-0 flex-1 flex-wrap items-center gap-2.5">
          <SegmentedControl
            ariaLabel={t('toolbar.viewActive')}
            value={viewMode}
            onValueChange={(v) => onViewModeChange(v)}
            options={[
              { value: 'active', label: t('toolbar.viewActive') },
              {
                value: 'deleted',
                label:
                  typeof deletedCount === 'number' && deletedCount > 0
                    ? `${t('toolbar.viewDeleted')} (${deletedCount})`
                    : t('toolbar.viewDeleted'),
              },
            ]}
          />

          <div className="relative min-w-[220px] flex-1 max-w-sm">
            <SearchIcon className="pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
            <Input
              value={search}
              onChange={(e) => onSearchChange(e.target.value)}
              placeholder={t('toolbar.searchPlaceholder')}
              className="h-9 ps-9 pe-8"
              aria-label={t('toolbar.searchPlaceholder')}
            />
            {search && (
              <button
                type="button"
                onClick={() => onSearchChange('')}
                className="absolute end-2 top-1/2 -translate-y-1/2 rounded-sm p-0.5 text-muted-foreground hover:text-foreground"
                aria-label={t('toolbar.clearSearch')}
              >
                <XIcon className="size-3.5" />
              </button>
            )}
          </div>
        </div>

        <div className="flex items-center gap-2">
          {renderFilterSelects(false)}

          <Popover>
            <PopoverTrigger
              render={
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  className="@[1480px]/toolbar:hidden"
                >
                  <FilterIcon className="me-1.5 size-3.5" />
                  {t('toolbar.filters')}
                  {activeFiltersCount > 0 && (
                    <Badge
                      variant="secondary"
                      className="ms-1.5 px-1.5 py-0 text-[10px]"
                    >
                      {activeFiltersCount}
                    </Badge>
                  )}
                </Button>
              }
            />
            <PopoverContent align="end" className="w-72 p-3">
              {renderFilterSelects(true)}
            </PopoverContent>
          </Popover>

          {hasAnyActiveFilter && (
            <Button
              type="button"
              variant="ghost"
              size="sm"
              onClick={onReset}
              className="text-muted-foreground hover:text-foreground"
            >
              <RotateCcwIcon className="me-1.5 size-3.5" />
              {t('toolbar.resetFilters')}
            </Button>
          )}
        </div>
      </div>
    </div>
  )
}
