import { Button } from '#/components/ui/button'
import { Spinner } from '#/components/ui/spinner'
import type { Branch } from '#/feature/branches/branches-types'
import {
  Banknote,
  Check,
  Clock,
  Edit2,
  MapPin,
  Plus,
  Power,
  PowerOff,
  Trash2,
} from 'lucide-react'
import { Link } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import type { Service } from '../services-types'

interface ServiceCardProps {
  service: Service
  branches: Branch[]
  maxServicesPerBranch: number
  canManage: boolean
  canDelete: boolean
  isOperational: boolean
  isQuotaReached: boolean
  maxServices: number
  isToggling: boolean
  isDeleting: boolean
  togglingBranchKey: string | null
  onEdit: (service: Service) => void
  onRequestToggle: (service: Service) => void
  onRequestDelete: (service: Service) => void
  onToggleBranch: (serviceId: string, branchId: string, nextActive: boolean) => void
}

export function ServiceCard({
  service,
  branches,
  maxServicesPerBranch,
  canManage,
  canDelete,
  isOperational,
  isQuotaReached,
  maxServices,
  isToggling,
  isDeleting,
  togglingBranchKey,
  onEdit,
  onRequestToggle,
  onRequestDelete,
  onToggleBranch,
}: ServiceCardProps) {
  const { t } = useTranslation('services')

  const assignedBranchIds = new Set(
    service.branches.filter((b) => b.isActive).map((b) => b.branchId),
  )

  const canModify = canManage && isOperational
  const activateBlocked = !service.isActive && isQuotaReached

  return (
    <div
      className={`group flex flex-col justify-between rounded-2xl border bg-card p-5 shadow-xs transition-all duration-200 hover:shadow-md ${
        service.isActive
          ? 'border-border hover:border-primary/40'
          : 'border-border/60 bg-card/60 opacity-90'
      }`}
    >
      <div className="space-y-3.5">
        {/* Header: Ticket Prefix + Name + Status Pill */}
        <div className="flex items-start justify-between gap-2.5">
          <div className="flex min-w-0 flex-1 items-center gap-2.5">
            <span
              dir="ltr"
              className="inline-flex h-9 min-w-11 shrink-0 items-center justify-center rounded-lg border border-primary/25 bg-primary/10 px-2 font-mono text-sm font-bold tracking-wider text-primary"
            >
              {service.ticketPrefix}
            </span>
            <h3
              dir="auto"
              className="font-heading truncate text-lg font-bold tracking-tight text-foreground"
            >
              {service.name}
            </h3>
          </div>

          <span
            className={`inline-flex shrink-0 items-center gap-1.5 rounded-full px-2.5 py-0.5 text-xs font-semibold ${
              service.isActive
                ? 'bg-soft-teal text-deep-teal dark:bg-teal/20 dark:text-teal'
                : 'bg-muted text-muted-foreground'
            }`}
          >
            <span
              className={`size-1.5 rounded-full ${
                service.isActive ? 'bg-teal' : 'bg-muted-foreground'
              }`}
            />
            {service.isActive ? t('status.active') : t('status.inactive')}
          </span>
        </div>

        {/* Optional Description */}
        {service.description && (
          <p
            dir="auto"
            className="line-clamp-2 text-xs leading-relaxed text-muted-foreground"
          >
            {service.description}
          </p>
        )}

        {/* Duration & Price */}
        <div className="flex flex-wrap items-center gap-x-4 gap-y-1.5 text-xs text-muted-foreground">
          <span className="inline-flex items-center gap-1.5 font-medium text-foreground/90">
            <Clock className="size-3.5 text-primary" />
            {t('durationMinutes', { minutes: service.estimatedDurationMinutes })}
          </span>

          {typeof service.price === 'number' && (
            <span className="inline-flex items-center gap-1.5 font-medium text-foreground/90">
              <Banknote className="size-3.5 text-primary" />
              {service.price === 0
                ? t('priceFree')
                : t('priceEgp', { price: service.price.toLocaleString() })}
            </span>
          )}
        </div>

        {/* 1-Click Branch Assignment Toggles */}
        <div className="space-y-2 border-t pt-3">
          <div className="flex items-center gap-1.5 text-[11px] font-semibold uppercase tracking-wide text-muted-foreground">
            <MapPin className="size-3 text-primary" />
            <span>{t('branches.title')}</span>
          </div>

          {branches.length === 0 ? (
            <p className="text-xs text-muted-foreground">
              {t('branches.noBranches')}{' '}
              <Link
                to="/dashboard/businesses"
                className="font-medium text-primary hover:underline"
              >
                {t('branches.addBranchLink')}
              </Link>
            </p>
          ) : (
            <div className="flex flex-wrap gap-1.5">
              {branches.map((branch) => {
                const isAssigned = assignedBranchIds.has(branch.id)
                const key = `${service.id}:${branch.id}`
                const isBranchBusy = togglingBranchKey === key
                const isBranchFull =
                  !isAssigned &&
                  service.isActive &&
                  maxServicesPerBranch > 0 &&
                  branch.activeServicesCount >= maxServicesPerBranch
                const disabled = !canModify || isBranchBusy || isBranchFull

                return (
                  <button
                    key={branch.id}
                    type="button"
                    disabled={disabled}
                    onClick={() =>
                      onToggleBranch(service.id, branch.id, !isAssigned)
                    }
                    title={
                      isBranchFull
                        ? t('branches.branchQuotaFull', {
                            name: branch.name,
                            limit: maxServicesPerBranch,
                          })
                        : undefined
                    }
                    className={`inline-flex items-center gap-1.5 rounded-full border px-2.5 py-1 text-[11px] font-medium transition-colors ${
                      isAssigned
                        ? 'border-primary/40 bg-primary/10 text-primary hover:bg-primary/15'
                        : 'border-border bg-background/70 text-muted-foreground hover:border-primary/30 hover:text-foreground'
                    } ${disabled && !isBranchBusy ? 'cursor-not-allowed opacity-60' : ''}`}
                  >
                    {isBranchBusy ? (
                      <Spinner className="size-3" />
                    ) : isAssigned ? (
                      <Check className="size-3" />
                    ) : (
                      <Plus className="size-3" />
                    )}
                    <span dir="auto" className="max-w-32 truncate">
                      {branch.name}
                    </span>
                    {!branch.isActive && (
                      <span className="rounded bg-muted px-1 py-0.2 text-[9px] text-muted-foreground">
                        {t('branches.branchInactiveTag')}
                      </span>
                    )}
                  </button>
                )
              })}
            </div>
          )}
        </div>
      </div>

      {/* Footer Actions */}
      {canModify && (
        <div className="mt-4 flex flex-wrap items-center justify-end gap-1.5 border-t pt-3.5">
          <Button
            type="button"
            variant="outline"
            size="sm"
            onClick={() => onEdit(service)}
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
                ? t('quotaReached', { limit: maxServices })
                : undefined
            }
            onClick={() => onRequestToggle(service)}
            className={`h-8 gap-1.5 text-xs ${
              service.isActive
                ? ''
                : 'border-primary/30 bg-primary/10 text-primary hover:bg-primary/15 hover:text-primary'
            }`}
          >
            {service.isActive ? (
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

          {!service.isActive && canDelete && (
            <Button
              type="button"
              variant="ghost"
              size="sm"
              disabled={isDeleting || isToggling}
              onClick={() => onRequestDelete(service)}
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
  )
}
