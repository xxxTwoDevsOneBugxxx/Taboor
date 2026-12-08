import { cn } from '@/lib/utils'
import {
  AlertTriangleIcon,
  CalendarDaysIcon,
  ChevronDownIcon,
  ExternalLinkIcon,
  LayersIcon,
  MapPinIcon,
  PhoneIcon,
  StoreIcon,
} from 'lucide-react'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { DAYS_OF_WEEK } from '#/feature/branches/branches-types'
import type { Branch } from '#/feature/branches/branches-types'
import type { Service } from '#/feature/services/services-types'
import { TenantBranchesMap } from './TenantBranchesMap'

interface TenantBranchesCardProps {
  branches?: Branch[]
  services?: Service[]
  maxBranches?: number | null
  maxServices?: number | null
  maxServicesPerBranch?: number | null
}

function getDirectionsUrl(branch: Branch): string | null {
  if (branch.googleMapsUrl) return branch.googleMapsUrl
  if (
    typeof branch.latitude === 'number' &&
    typeof branch.longitude === 'number'
  ) {
    return `https://www.google.com/maps/search/?api=1&query=${branch.latitude},${branch.longitude}`
  }
  return null
}

function ServiceSummaryRow({ service }: { service: Service }) {
  const { t: tService } = useTranslation('services')

  return (
    <div
      className={cn(
        'flex items-center justify-between gap-2 rounded-md border px-2 py-1.5 text-[11px]',
        service.isActive
          ? 'border-border/60 bg-background/80'
          : 'border-border/40 bg-muted/40 opacity-75',
      )}
    >
      <div className="flex min-w-0 items-center gap-2">
        <span
          dir="ltr"
          className="inline-flex h-5 min-w-7 shrink-0 items-center justify-center rounded border border-primary/25 bg-primary/10 px-1.5 font-mono text-[10px] font-bold text-primary"
        >
          {service.ticketPrefix}
        </span>
        <span dir="auto" className="truncate font-medium text-foreground">
          {service.name}
        </span>
        {!service.isActive && (
          <span className="shrink-0 rounded bg-muted px-1.5 py-0.5 text-[9px] font-medium text-muted-foreground">
            {tService('status.inactive')}
          </span>
        )}
      </div>

      <div className="flex shrink-0 items-center gap-2 text-[10px] text-muted-foreground tabular-nums">
        <span>
          {tService('durationMinutes', {
            minutes: service.estimatedDurationMinutes,
          })}
        </span>
        {typeof service.price === 'number' && (
          <span className="font-medium text-foreground/85">
            {service.price === 0
              ? tService('priceFree')
              : tService('priceEgp', { price: service.price.toLocaleString() })}
          </span>
        )}
      </div>
    </div>
  )
}

export function TenantBranchesCard({
  branches = [],
  services = [],
  maxBranches,
  maxServices,
  maxServicesPerBranch,
}: TenantBranchesCardProps) {
  const { t } = useTranslation('common')
  const { t: tBranch } = useTranslation('branches')

  const [selectedBranchId, setSelectedBranchId] = useState<string | null>(null)
  const [expandedScheduleIds, setExpandedScheduleIds] = useState<Set<string>>(
    () => new Set(),
  )

  const activeBranchesCount = branches.filter((b) => b.isActive).length
  const activeServicesCount = services.filter((s) => s.isActive).length
  const unassignedServices = services.filter(
    (s) => !s.branches.some((bs) => bs.isActive),
  )

  const toggleSchedule = (id: string) => {
    setExpandedScheduleIds((prev) => {
      const next = new Set(prev)
      if (next.has(id)) {
        next.delete(id)
      } else {
        next.add(id)
      }
      return next
    })
  }

  return (
    <div className="rounded-xl border bg-background/60 p-4 space-y-3 shadow-2xs">
      <div className="flex flex-wrap items-center justify-between gap-2 border-b pb-2">
        <div className="flex items-center gap-2 font-medium text-xs text-foreground">
          <StoreIcon className="size-4 text-primary" />
          <span>{t('tenantDetails.sections.branches')}</span>
        </div>

        <div className="flex flex-wrap items-center gap-1.5">
          <span className="text-[11px] rounded-full bg-secondary text-secondary-foreground font-semibold px-2 py-0.5 tabular-nums">
            {typeof maxBranches === 'number' && maxBranches > 0
              ? t('tenantDetails.fields.branchesQuota', {
                  active: activeBranchesCount,
                  max: maxBranches,
                })
              : branches.length}
          </span>

          <span className="inline-flex items-center gap-1 text-[11px] rounded-full bg-primary/10 text-primary font-semibold px-2 py-0.5 tabular-nums">
            <LayersIcon className="size-3" />
            {typeof maxServices === 'number' && maxServices > 0
              ? t('tenantDetails.fields.servicesQuota', {
                  active: activeServicesCount,
                  max: maxServices,
                })
              : t('tenantDetails.fields.servicesCount', {
                  count: services.length,
                })}
          </span>
        </div>
      </div>

      {branches.length > 0 ? (
        <div className="space-y-3">
          <TenantBranchesMap
            branches={branches}
            selectedBranchId={selectedBranchId}
            onSelectBranch={setSelectedBranchId}
          />

          <div className="space-y-2.5">
            {branches.map((branch) => {
              const isSelected = selectedBranchId === branch.id
              const isScheduleOpen = expandedScheduleIds.has(branch.id)
              const hasCoords =
                typeof branch.latitude === 'number' &&
                typeof branch.longitude === 'number'
              const directionsUrl = getDirectionsUrl(branch)
              const byDay = new Map(
                branch.workingHours.map((h) => [h.dayOfWeek, h]),
              )
              const branchServices = services.filter((s) =>
                s.branches.some((bs) => bs.branchId === branch.id && bs.isActive),
              )

              return (
                <div
                  key={branch.id}
                  onClick={() => {
                    if (hasCoords) setSelectedBranchId(branch.id)
                  }}
                  className={cn(
                    'rounded-lg border p-3 space-y-2.5 transition-colors',
                    hasCoords && 'cursor-pointer',
                    isSelected
                      ? 'border-primary/40 bg-primary/5'
                      : 'border-border/70 bg-card/60 hover:border-border',
                  )}
                >
                  {/* Header: Name + Status */}
                  <div className="flex items-start justify-between gap-2">
                    <span
                      dir="auto"
                      className="font-semibold text-xs text-foreground truncate"
                    >
                      {branch.name}
                    </span>
                    <span
                      className={cn(
                        'inline-flex shrink-0 items-center gap-1 rounded-full px-2 py-0.5 text-[10px] font-semibold',
                        branch.isActive
                          ? 'bg-soft-teal text-deep-teal dark:bg-teal/20 dark:text-teal'
                          : 'bg-muted text-muted-foreground',
                      )}
                    >
                      <span
                        className={cn(
                          'size-1.5 rounded-full',
                          branch.isActive ? 'bg-teal' : 'bg-muted-foreground',
                        )}
                      />
                      {branch.isActive
                        ? tBranch('status.active')
                        : tBranch('status.inactive')}
                    </span>
                  </div>

                  {/* Address & Phone */}
                  <div className="space-y-1 text-[11px] text-muted-foreground">
                    <div className="flex items-start gap-1.5">
                      <MapPinIcon className="mt-0.5 size-3 shrink-0 text-primary" />
                      <span dir="auto" className="text-foreground/90">
                        {branch.city
                          ? `${branch.address}, ${branch.city}`
                          : branch.address}
                      </span>
                    </div>

                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <div className="flex items-center gap-1.5">
                        <PhoneIcon className="size-3 shrink-0 text-primary" />
                        <span dir="ltr" className="font-mono text-foreground/90">
                          {branch.phone}
                        </span>
                      </div>

                      <div className="flex items-center gap-2">
                        {hasCoords ? (
                          <span
                            dir="ltr"
                            className="rounded bg-muted px-1.5 py-0.5 font-mono text-[10px] text-muted-foreground"
                          >
                            {branch.latitude!.toFixed(5)},{' '}
                            {branch.longitude!.toFixed(5)}
                          </span>
                        ) : (
                          <span className="text-[10px] text-muted-foreground">
                            {t('tenantDetails.fields.noCoordinates')}
                          </span>
                        )}

                        {directionsUrl && (
                          <a
                            href={directionsUrl}
                            target="_blank"
                            rel="noopener noreferrer"
                            onClick={(e) => e.stopPropagation()}
                            className="inline-flex items-center gap-1 text-[11px] font-medium text-primary hover:underline"
                          >
                            <ExternalLinkIcon className="size-3" />
                            {tBranch('actions.directions')}
                          </a>
                        )}
                      </div>
                    </div>
                  </div>

                  {/* Services Provided by This Branch */}
                  <div
                    onClick={(e) => e.stopPropagation()}
                    className="space-y-1.5 border-t pt-2"
                  >
                    <div className="flex items-center justify-between gap-2">
                      <span className="inline-flex items-center gap-1.5 text-[11px] font-medium text-foreground">
                        <LayersIcon className="size-3 text-primary" />
                        {t('tenantDetails.fields.branchServicesTitle')}
                      </span>

                      {branch.isActive && branch.activeServicesCount === 0 ? (
                        <span className="inline-flex items-center gap-1 rounded-full border border-amber-500/40 bg-amber-500/10 px-2 py-0.5 text-[10px] font-medium text-amber-700 dark:text-amber-400">
                          <AlertTriangleIcon className="size-2.5" />
                          {tBranch('status.noActiveServices')}
                        </span>
                      ) : (
                        typeof maxServicesPerBranch === 'number' &&
                        maxServicesPerBranch > 0 && (
                          <span className="rounded-full bg-muted px-2 py-0.5 font-mono text-[10px] font-medium text-muted-foreground tabular-nums">
                            {t('tenantDetails.fields.branchServicesQuota', {
                              active: branch.activeServicesCount,
                              max: maxServicesPerBranch,
                            })}
                          </span>
                        )
                      )}
                    </div>

                    {branchServices.length > 0 ? (
                      <div className="space-y-1">
                        {branchServices.map((service) => (
                          <ServiceSummaryRow key={service.id} service={service} />
                        ))}
                      </div>
                    ) : (
                      <p className="text-[11px] text-muted-foreground">
                        {t('tenantDetails.fields.noBranchServices')}
                      </p>
                    )}
                  </div>

                  {/* Animated Weekly Hours Accordion */}
                  <div>
                    <button
                      type="button"
                      aria-expanded={isScheduleOpen}
                      onClick={(e) => {
                        e.stopPropagation()
                        toggleSchedule(branch.id)
                      }}
                      className="flex w-full items-center justify-between rounded-md border border-border/60 bg-muted/30 px-2.5 py-1.5 text-[11px] font-medium text-foreground transition-colors hover:bg-muted/60"
                    >
                      <span className="inline-flex items-center gap-1.5">
                        <CalendarDaysIcon className="size-3 text-primary" />
                        {isScheduleOpen
                          ? tBranch('actions.hideSchedule')
                          : tBranch('actions.viewSchedule')}
                      </span>
                      <ChevronDownIcon
                        className={cn(
                          'size-3.5 text-muted-foreground transition-transform duration-200',
                          isScheduleOpen && 'rotate-180',
                        )}
                      />
                    </button>

                    <div
                      className={cn(
                        'grid transition-[grid-template-rows,opacity,margin] duration-200 ease-out',
                        isScheduleOpen
                          ? 'mt-1.5 grid-rows-[1fr] opacity-100'
                          : 'mt-0 grid-rows-[0fr] opacity-0',
                      )}
                    >
                      <div className="overflow-hidden">
                        <div className="space-y-1 rounded-md border bg-background/80 p-2 text-[10px]">
                          <div className="mb-1 flex items-center justify-between border-b pb-1 font-semibold uppercase tracking-wide text-muted-foreground">
                            <span>{tBranch('form.dayLabel')}</span>
                            <span dir="ltr">
                              {tBranch('form.openTimeLabel')} –{' '}
                              {tBranch('form.closeTimeLabel')}
                            </span>
                          </div>
                          {DAYS_OF_WEEK.map((day) => {
                            const entry = byDay.get(day)
                            return (
                              <div
                                key={day}
                                className="flex items-center justify-between text-muted-foreground"
                              >
                                <span>{tBranch(`days.${day}`)}</span>
                                <span dir="ltr" className="tabular-nums">
                                  {entry?.isOpen &&
                                  entry.openTime &&
                                  entry.closeTime
                                    ? `${entry.openTime} – ${entry.closeTime}`
                                    : tBranch('status.closed')}
                                </span>
                              </div>
                            )
                          })}
                        </div>
                      </div>
                    </div>
                  </div>
                </div>
              )
            })}
          </div>
        </div>
      ) : (
        <p className="text-xs text-muted-foreground py-2">
          {t('tenantDetails.fields.noBranches')}
        </p>
      )}

      {/* Unassigned Catalog Services (still inside the same card) */}
      {unassignedServices.length > 0 && (
        <div className="space-y-2 border-t pt-3">
          <div className="flex items-center justify-between gap-2">
            <span className="inline-flex items-center gap-1.5 text-[11px] font-medium text-foreground">
              <LayersIcon className="size-3.5 text-primary" />
              {t('tenantDetails.fields.unassignedServicesTitle')}
            </span>
            <span className="rounded-full bg-muted px-2 py-0.5 text-[10px] font-semibold text-muted-foreground tabular-nums">
              {unassignedServices.length}
            </span>
          </div>
          <div className="space-y-1.5">
            {unassignedServices.map((service) => (
              <ServiceSummaryRow key={service.id} service={service} />
            ))}
          </div>
        </div>
      )}
    </div>
  )
}
