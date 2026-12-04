import { Button } from '#/components/ui/button'
import {
  AlertTriangle,
  CalendarDays,
  ChevronDown,
  Clock,
  Edit2,
  ExternalLink,
  Layers,
  MapPin,
  Phone,
  Power,
  PowerOff,
  Trash2,
} from 'lucide-react'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { DAYS_OF_WEEK } from '../branches-types'
import type { Branch, BranchWorkingHour, DayOfWeek } from '../branches-types'

const JS_DAY_TO_ENUM: DayOfWeek[] = [
  'Sunday',
  'Monday',
  'Tuesday',
  'Wednesday',
  'Thursday',
  'Friday',
  'Saturday',
]

function getTodayScheduleInfo(workingHours: BranchWorkingHour[]) {
  const now = new Date()
  const todayEnum = JS_DAY_TO_ENUM[now.getDay()]
  const todayHour = workingHours.find((h) => h.dayOfWeek === todayEnum)

  if (!todayHour || !todayHour.isOpen || !todayHour.openTime || !todayHour.closeTime) {
    return { todayEnum, todayHour, isOpenNow: false }
  }

  const currentMinutes = now.getHours() * 60 + now.getMinutes()
  const [openH, openM] = todayHour.openTime.split(':').map(Number)
  const [closeH, closeM] = todayHour.closeTime.split(':').map(Number)
  const openMinutes = openH * 60 + openM
  const closeMinutes = closeH * 60 + closeM

  return {
    todayEnum,
    todayHour,
    isOpenNow: currentMinutes >= openMinutes && currentMinutes < closeMinutes,
  }
}

function getDirectionsUrl(branch: Branch): string | null {
  if (branch.googleMapsUrl) return branch.googleMapsUrl
  if (typeof branch.latitude === 'number' && typeof branch.longitude === 'number') {
    return `https://www.google.com/maps/search/?api=1&query=${branch.latitude},${branch.longitude}`
  }
  return null
}

interface BranchCardProps {
  branch: Branch
  canManage: boolean
  canDelete: boolean
  isOperational: boolean
  isQuotaReached: boolean
  maxBranches: number
  isToggling: boolean
  isDeleting: boolean
  onEdit: (branch: Branch) => void
  onRequestToggle: (branch: Branch) => void
  onRequestDelete: (branch: Branch) => void
}

export function BranchCard({
  branch,
  canManage,
  canDelete,
  isOperational,
  isQuotaReached,
  maxBranches,
  isToggling,
  isDeleting,
  onEdit,
  onRequestToggle,
  onRequestDelete,
}: BranchCardProps) {
  const { t } = useTranslation('branches')
  const [showSchedule, setShowSchedule] = useState(false)

  const { todayEnum, todayHour, isOpenNow } = getTodayScheduleInfo(
    branch.workingHours,
  )
  const directionsUrl = getDirectionsUrl(branch)
  const byDay = new Map(branch.workingHours.map((h) => [h.dayOfWeek, h]))

  const canModify = canManage && isOperational
  const activateBlocked = !branch.isActive && isQuotaReached

  return (
    <div
      className={`group flex flex-col justify-between rounded-2xl border bg-card p-5 shadow-xs transition-all duration-200 hover:shadow-md ${
        branch.isActive
          ? 'border-border hover:border-primary/40'
          : 'border-border/60 bg-card/60 opacity-90'
      }`}
    >
      <div className="space-y-3.5">
        {/* Header: Name + Status Badges */}
        <div className="flex items-start justify-between gap-2">
          <div className="min-w-0 flex-1">
            <h3
              dir="auto"
              className="font-heading truncate text-lg font-bold tracking-tight text-foreground"
            >
              {branch.name}
            </h3>
            {branch.isActive && (
              <div className="mt-1 flex flex-wrap items-center gap-2">
                <span
                  className={`inline-flex items-center gap-1.5 text-[11px] font-medium ${
                    isOpenNow
                      ? 'text-emerald-600 dark:text-emerald-400'
                      : 'text-muted-foreground'
                  }`}
                >
                  <span
                    className={`size-1.5 rounded-full ${
                      isOpenNow ? 'bg-emerald-500' : 'bg-muted-foreground/60'
                    }`}
                  />
                  {isOpenNow ? t('status.openNow') : t('status.closedNow')}
                </span>

                {branch.activeServicesCount === 0 ? (
                  <span className="inline-flex items-center gap-1 rounded-full border border-amber-500/40 bg-amber-500/10 px-2 py-0.5 text-[10px] font-medium text-amber-700 dark:text-amber-400">
                    <AlertTriangle className="size-3" />
                    {t('status.noActiveServices')}
                  </span>
                ) : (
                  <span className="inline-flex items-center gap-1 rounded-full bg-muted px-2 py-0.5 text-[10px] font-medium text-muted-foreground">
                    <Layers className="size-3" />
                    {t('status.activeServicesCount', {
                      count: branch.activeServicesCount,
                    })}
                  </span>
                )}
              </div>
            )}
          </div>

          <span
            className={`inline-flex shrink-0 items-center gap-1.5 rounded-full px-2.5 py-0.5 text-xs font-semibold ${
              branch.isActive
                ? 'bg-soft-teal text-deep-teal dark:bg-teal/20 dark:text-teal'
                : 'bg-muted text-muted-foreground'
            }`}
          >
            <span
              className={`size-1.5 rounded-full ${
                branch.isActive ? 'bg-teal' : 'bg-muted-foreground'
              }`}
            />
            {branch.isActive ? t('status.active') : t('status.inactive')}
          </span>
        </div>

        {/* Contact & Address */}
        <div className="space-y-2 text-xs text-muted-foreground">
          <div className="flex items-start gap-2">
            <MapPin className="mt-0.5 size-3.5 shrink-0 text-primary" />
            <span dir="auto" className="line-clamp-2 text-foreground/90">
              {branch.city ? `${branch.address}, ${branch.city}` : branch.address}
            </span>
          </div>

          <div className="flex items-center gap-2">
            <Phone className="size-3.5 shrink-0 text-primary" />
            <span dir="ltr" className="font-mono text-foreground/90">
              {branch.phone}
            </span>
          </div>

          <div className="flex items-center justify-between gap-2">
            <div className="flex items-center gap-2">
              <Clock className="size-3.5 shrink-0 text-primary" />
              <span>{t(`days.${todayEnum}`)}:</span>
              <span dir="ltr" className="font-medium text-foreground">
                {todayHour?.isOpen && todayHour.openTime && todayHour.closeTime
                  ? `${todayHour.openTime} – ${todayHour.closeTime}`
                  : t('status.closed')}
              </span>
            </div>
          </div>
        </div>

        {/* Expandable 7-Day Schedule Accordion */}
        <div>
          <button
            type="button"
            aria-expanded={showSchedule}
            onClick={() => setShowSchedule((prev) => !prev)}
            className="flex w-full items-center justify-between rounded-lg border border-border/70 bg-muted/30 px-3 py-2 text-xs font-medium text-foreground transition-colors hover:bg-muted/60"
          >
            <span className="inline-flex items-center gap-1.5">
              <CalendarDays className="size-3.5 text-primary" />
              {showSchedule
                ? t('actions.hideSchedule')
                : t('actions.viewSchedule')}
            </span>
            <ChevronDown
              className={`size-4 text-muted-foreground transition-transform duration-200 ${
                showSchedule ? 'rotate-180' : ''
              }`}
            />
          </button>

          <div
            className={`grid transition-[grid-template-rows,opacity,margin] duration-200 ease-out ${
              showSchedule
                ? 'mt-2 grid-rows-[1fr] opacity-100'
                : 'mt-0 grid-rows-[0fr] opacity-0'
            }`}
          >
            <div className="overflow-hidden">
              <div className="space-y-1 rounded-lg border bg-background/70 p-2.5 text-[11px]">
                <div className="mb-1.5 flex items-center justify-between border-b pb-1.5 text-[10px] font-semibold uppercase tracking-wide text-muted-foreground">
                  <span>{t('form.dayLabel')}</span>
                  <span dir="ltr">
                    {t('form.openTimeLabel')} – {t('form.closeTimeLabel')}
                  </span>
                </div>
                {DAYS_OF_WEEK.map((day) => {
                  const entry = byDay.get(day)
                  const isToday = day === todayEnum
                  return (
                    <div
                      key={day}
                      className={`flex items-center justify-between ${
                        isToday
                          ? 'font-semibold text-foreground'
                          : 'text-muted-foreground'
                      }`}
                    >
                      <span>{t(`days.${day}`)}</span>
                      <span dir="ltr">
                        {entry?.isOpen && entry.openTime && entry.closeTime
                          ? `${entry.openTime} – ${entry.closeTime}`
                          : t('status.closed')}
                      </span>
                    </div>
                  )
                })}
              </div>
            </div>
          </div>
        </div>
      </div>

      {/* Footer Actions */}
      <div className="mt-4 flex flex-wrap items-center justify-between gap-2 border-t pt-3.5">
        {directionsUrl ? (
          <a
            href={directionsUrl}
            target="_blank"
            rel="noopener noreferrer"
            className="inline-flex items-center gap-1.5 text-xs font-medium text-primary hover:underline"
          >
            <ExternalLink className="size-3.5" />
            {t('actions.directions')}
          </a>
        ) : (
          <span />
        )}

        {canModify && (
          <div className="flex items-center gap-1.5">
            <Button
              type="button"
              variant="outline"
              size="sm"
              onClick={() => onEdit(branch)}
              className="h-8 gap-1.5 text-xs"
            >
              <Edit2 className="size-3.5" />
              {t('actions.edit')}
            </Button>

            <Button
              type="button"
              variant="outline"
              size="sm"
              disabled={isToggling || isDeleting || activateBlocked}
              title={
                activateBlocked
                  ? t('quotaReached', { limit: maxBranches })
                  : undefined
              }
              onClick={() => onRequestToggle(branch)}
              className={`h-8 gap-1.5 text-xs ${
                branch.isActive
                  ? ''
                  : 'border-primary/30 bg-primary/10 text-primary hover:bg-primary/15 hover:text-primary'
              }`}
            >
              {branch.isActive ? (
                <>
                  <PowerOff className="size-3.5" />
                  {t('actions.deactivate')}
                </>
              ) : (
                <>
                  <Power className="size-3.5" />
                  {t('actions.activate')}
                </>
              )}
            </Button>

            {!branch.isActive && canDelete && (
              <Button
                type="button"
                variant="ghost"
                size="sm"
                disabled={isDeleting || isToggling}
                onClick={() => onRequestDelete(branch)}
                title={t('actions.delete')}
                aria-label={t('actions.delete')}
                className="h-8 px-2 text-destructive hover:bg-destructive/10 hover:text-destructive"
              >
                <Trash2 className="size-3.5" />
              </Button>
            )}
          </div>
        )}
      </div>
    </div>
  )
}
