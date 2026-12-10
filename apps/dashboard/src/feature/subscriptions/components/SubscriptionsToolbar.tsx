import { FilterIcon, SearchIcon, XIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from '#/components/ui/popover'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import type { SubscriptionPlanOption } from '../types/subscription-types'

export type SubscriptionSortKey =
  | 'createdAt_desc'
  | 'endDate_asc'
  | 'endDate_desc'
  | 'startDate_desc'
  | 'agreedPrice_desc'
  | 'agreedPrice_asc'
  | 'companyName_asc'
  | 'companyName_desc'

interface SubscriptionsToolbarProps {
  search: string
  onSearchChange: (val: string) => void
  status: string
  onStatusChange: (val: string) => void
  planId: string
  onPlanIdChange: (val: string) => void
  billingCycle: string
  onBillingCycleChange: (val: string) => void
  autoRenew: string
  onAutoRenewChange: (val: string) => void
  cancelAtPeriodEnd: string
  onCancelAtPeriodEndChange: (val: string) => void
  expirationPreset: string
  onExpirationPresetChange: (val: string) => void
  expirationFrom: string
  onExpirationFromChange: (val: string) => void
  expirationTo: string
  onExpirationToChange: (val: string) => void
  sortKey: SubscriptionSortKey
  onSortKeyChange: (val: SubscriptionSortKey) => void
  plans: SubscriptionPlanOption[]
  activeFiltersCount: number
  onResetFilters: () => void
}

export function SubscriptionsToolbar({
  search,
  onSearchChange,
  status,
  onStatusChange,
  planId,
  onPlanIdChange,
  billingCycle,
  onBillingCycleChange,
  autoRenew,
  onAutoRenewChange,
  cancelAtPeriodEnd,
  onCancelAtPeriodEndChange,
  expirationPreset,
  onExpirationPresetChange,
  expirationFrom,
  onExpirationFromChange,
  expirationTo,
  onExpirationToChange,
  sortKey,
  onSortKeyChange,
  plans,
  activeFiltersCount,
  onResetFilters,
}: SubscriptionsToolbarProps) {
  const { t } = useTranslation('subscriptions')

  const selectedPlanName =
    planId === 'all'
      ? t('toolbar.allPlans')
      : (plans.find((p) => String(p.id) === planId)?.name ?? t('toolbar.allPlans'))

  return (
    <div className="@container/toolbar rounded-xl border border-border bg-card p-3">
      <div className="flex flex-wrap items-center gap-2.5">
        <div className="relative min-w-[220px] flex-1">
          <SearchIcon className="pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
          <Input
            type="search"
            value={search}
            onChange={(e) => onSearchChange(e.target.value)}
            placeholder={t('toolbar.searchPlaceholder')}
            className="h-9 ps-9 pe-8 [&::-webkit-search-cancel-button]:hidden"
          />
          {search ? (
            <button
              type="button"
              onClick={() => onSearchChange('')}
              aria-label={t('toolbar.clearSearch')}
              className="absolute end-2.5 top-1/2 -translate-y-1/2 rounded-sm p-0.5 text-muted-foreground hover:text-foreground"
            >
              <XIcon className="size-3.5" />
            </button>
          ) : null}
        </div>

        <div className="hidden items-center gap-2 @[920px]/toolbar:flex">
          <Select value={status} onValueChange={(v) => v && onStatusChange(v)}>
            <SelectTrigger className="h-9 w-[150px]">
              <SelectValue>
                {status === 'all'
                  ? t('toolbar.allStatuses')
                  : t(`statuses.${status}`)}
              </SelectValue>
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="all">{t('toolbar.allStatuses')}</SelectItem>
              <SelectItem value="Active">{t('statuses.Active')}</SelectItem>
              <SelectItem value="Trialing">{t('statuses.Trialing')}</SelectItem>
              <SelectItem value="PastDue">{t('statuses.PastDue')}</SelectItem>
              <SelectItem value="Expired">{t('statuses.Expired')}</SelectItem>
              <SelectItem value="Canceled">{t('statuses.Canceled')}</SelectItem>
            </SelectContent>
          </Select>

          <Select value={planId} onValueChange={(v) => v && onPlanIdChange(v)}>
            <SelectTrigger className="h-9 w-[160px]">
              <SelectValue>{selectedPlanName}</SelectValue>
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="all">{t('toolbar.allPlans')}</SelectItem>
              {plans.map((p) => (
                <SelectItem key={p.id} value={String(p.id)}>
                  {p.name}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>

          <Select value={billingCycle} onValueChange={(v) => v && onBillingCycleChange(v)}>
            <SelectTrigger className="h-9 w-[130px]">
              <SelectValue>
                {billingCycle === 'all'
                  ? t('toolbar.allCycles')
                  : t(`cycles.${billingCycle}`)}
              </SelectValue>
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="all">{t('toolbar.allCycles')}</SelectItem>
              <SelectItem value="Monthly">{t('cycles.Monthly')}</SelectItem>
              <SelectItem value="Yearly">{t('cycles.Yearly')}</SelectItem>
            </SelectContent>
          </Select>
        </div>

        <Popover>
          <PopoverTrigger
            render={
              <Button variant="outline" size="sm" className="h-9 gap-1.5" />
            }
          >
            <FilterIcon className="size-3.5" />
            <span>{t('toolbar.filters')}</span>
            {activeFiltersCount > 0 ? (
              <Badge variant="secondary" className="px-1.5 py-0 text-[11px]">
                {activeFiltersCount}
              </Badge>
            ) : null}
          </PopoverTrigger>
          <PopoverContent align="end" className="w-80 space-y-3 p-4">
            <div className="space-y-1.5 @[920px]/toolbar:hidden">
              <Label>{t('toolbar.statusLabel')}</Label>
              <Select value={status} onValueChange={(v) => v && onStatusChange(v)}>
                <SelectTrigger className="h-8 w-full">
                  <SelectValue>
                    {status === 'all'
                      ? t('toolbar.allStatuses')
                      : t(`statuses.${status}`)}
                  </SelectValue>
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="all">{t('toolbar.allStatuses')}</SelectItem>
                  <SelectItem value="Active">{t('statuses.Active')}</SelectItem>
                  <SelectItem value="Trialing">{t('statuses.Trialing')}</SelectItem>
                  <SelectItem value="PastDue">{t('statuses.PastDue')}</SelectItem>
                  <SelectItem value="Expired">{t('statuses.Expired')}</SelectItem>
                  <SelectItem value="Canceled">{t('statuses.Canceled')}</SelectItem>
                </SelectContent>
              </Select>
            </div>

            <div className="space-y-1.5 @[920px]/toolbar:hidden">
              <Label>{t('toolbar.planLabel')}</Label>
              <Select value={planId} onValueChange={(v) => v && onPlanIdChange(v)}>
                <SelectTrigger className="h-8 w-full">
                  <SelectValue>{selectedPlanName}</SelectValue>
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="all">{t('toolbar.allPlans')}</SelectItem>
                  {plans.map((p) => (
                    <SelectItem key={p.id} value={String(p.id)}>
                      {p.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>

            <div className="space-y-1.5 @[920px]/toolbar:hidden">
              <Label>{t('toolbar.cycleLabel')}</Label>
              <Select value={billingCycle} onValueChange={(v) => v && onBillingCycleChange(v)}>
                <SelectTrigger className="h-8 w-full">
                  <SelectValue>
                    {billingCycle === 'all'
                      ? t('toolbar.allCycles')
                      : t(`cycles.${billingCycle}`)}
                  </SelectValue>
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="all">{t('toolbar.allCycles')}</SelectItem>
                  <SelectItem value="Monthly">{t('cycles.Monthly')}</SelectItem>
                  <SelectItem value="Yearly">{t('cycles.Yearly')}</SelectItem>
                </SelectContent>
              </Select>
            </div>

            <div className="space-y-1.5">
              <Label>{t('toolbar.autoRenewLabel')}</Label>
              <Select value={autoRenew} onValueChange={(v) => v && onAutoRenewChange(v)}>
                <SelectTrigger className="h-8 w-full">
                  <SelectValue>
                    {autoRenew === 'all'
                      ? t('toolbar.allAutoRenew')
                      : autoRenew === 'true'
                        ? t('toolbar.autoRenewEnabled')
                        : t('toolbar.autoRenewDisabled')}
                  </SelectValue>
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="all">{t('toolbar.allAutoRenew')}</SelectItem>
                  <SelectItem value="true">{t('toolbar.autoRenewEnabled')}</SelectItem>
                  <SelectItem value="false">{t('toolbar.autoRenewDisabled')}</SelectItem>
                </SelectContent>
              </Select>
            </div>

            <div className="space-y-1.5">
              <Label>{t('toolbar.scheduledCancelLabel')}</Label>
              <Select
                value={cancelAtPeriodEnd}
                onValueChange={(v) => v && onCancelAtPeriodEndChange(v)}
              >
                <SelectTrigger className="h-8 w-full">
                  <SelectValue>
                    {cancelAtPeriodEnd === 'all'
                      ? t('toolbar.allScheduledCancel')
                      : cancelAtPeriodEnd === 'true'
                        ? t('toolbar.scheduledCancelOnly')
                        : t('toolbar.notScheduledOnly')}
                  </SelectValue>
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="all">
                    {t('toolbar.allScheduledCancel')}
                  </SelectItem>
                  <SelectItem value="true">
                    {t('toolbar.scheduledCancelOnly')}
                  </SelectItem>
                  <SelectItem value="false">
                    {t('toolbar.notScheduledOnly')}
                  </SelectItem>
                </SelectContent>
              </Select>
            </div>

            <div className="space-y-1.5">
              <Label>{t('toolbar.expirationLabel')}</Label>
              <Select
                value={expirationPreset}
                onValueChange={(v) => v && onExpirationPresetChange(v)}
              >
                <SelectTrigger className="h-8 w-full">
                  <SelectValue>
                    {expirationPreset === 'all'
                      ? t('toolbar.allExpirations')
                      : t(`toolbar.presets.${expirationPreset}`)}
                  </SelectValue>
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="all">
                    {t('toolbar.allExpirations')}
                  </SelectItem>
                  <SelectItem value="today">
                    {t('toolbar.presets.today')}
                  </SelectItem>
                  <SelectItem value="within7days">
                    {t('toolbar.presets.within7days')}
                  </SelectItem>
                  <SelectItem value="within14days">
                    {t('toolbar.presets.within14days')}
                  </SelectItem>
                  <SelectItem value="within30days">
                    {t('toolbar.presets.within30days')}
                  </SelectItem>
                  <SelectItem value="custom">
                    {t('toolbar.presets.custom')}
                  </SelectItem>
                </SelectContent>
              </Select>
            </div>

            {expirationPreset === 'custom' ? (
              <div className="grid grid-cols-2 gap-2">
                <div className="space-y-1">
                  <Label className="text-xs">{t('toolbar.fromDate')}</Label>
                  <Input
                    type="date"
                    className="h-8 text-xs"
                    value={expirationFrom}
                    onChange={(e) => onExpirationFromChange(e.target.value)}
                  />
                </div>
                <div className="space-y-1">
                  <Label className="text-xs">{t('toolbar.toDate')}</Label>
                  <Input
                    type="date"
                    className="h-8 text-xs"
                    value={expirationTo}
                    onChange={(e) => onExpirationToChange(e.target.value)}
                  />
                </div>
              </div>
            ) : null}

            {activeFiltersCount > 0 ? (
              <Button
                type="button"
                variant="ghost"
                size="sm"
                className="w-full"
                onClick={onResetFilters}
              >
                {t('toolbar.resetFilters')}
              </Button>
            ) : null}
          </PopoverContent>
        </Popover>

        <Select
          value={sortKey}
          onValueChange={(v) => v && onSortKeyChange(v)}
        >
          <SelectTrigger className="h-9 w-[175px]">
            <SelectValue>{t(`toolbar.sortOptions.${sortKey}`)}</SelectValue>
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="createdAt_desc">
              {t('toolbar.sortOptions.createdAt_desc')}
            </SelectItem>
            <SelectItem value="endDate_asc">
              {t('toolbar.sortOptions.endDate_asc')}
            </SelectItem>
            <SelectItem value="endDate_desc">
              {t('toolbar.sortOptions.endDate_desc')}
            </SelectItem>
            <SelectItem value="startDate_desc">
              {t('toolbar.sortOptions.startDate_desc')}
            </SelectItem>
            <SelectItem value="agreedPrice_desc">
              {t('toolbar.sortOptions.agreedPrice_desc')}
            </SelectItem>
            <SelectItem value="agreedPrice_asc">
              {t('toolbar.sortOptions.agreedPrice_asc')}
            </SelectItem>
            <SelectItem value="companyName_asc">
              {t('toolbar.sortOptions.companyName_asc')}
            </SelectItem>
            <SelectItem value="companyName_desc">
              {t('toolbar.sortOptions.companyName_desc')}
            </SelectItem>
          </SelectContent>
        </Select>
      </div>
    </div>
  )
}
