import { LockIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Checkbox } from '#/components/ui/checkbox'
import {
  Tooltip,
  TooltipContent,
  TooltipTrigger,
} from '#/components/ui/tooltip'
import type { FeatureLifecycleStatus } from '../types/feature-types'

interface EntitlementControlProps {
  id?: string
  featureName: string
  planName?: string
  lifecycleStatus: FeatureLifecycleStatus
  supportsPlanEntitlement?: boolean
  checked: boolean
  originallyIncluded: boolean
  canManage: boolean
  isSaving?: boolean
  onCheckedChange: (checked: boolean) => void
  className?: string
}

export function EntitlementControl({
  id,
  featureName,
  planName,
  lifecycleStatus,
  supportsPlanEntitlement = true,
  checked,
  originallyIncluded,
  canManage,
  isSaving = false,
  onCheckedChange,
  className,
}: EntitlementControlProps) {
  const { t } = useTranslation('features')

  const ariaLabel = planName ? `${featureName} - ${planName}` : featureName

  const isLifecycleLocked =
    !supportsPlanEntitlement ||
    lifecycleStatus === 'Planned' ||
    lifecycleStatus === 'Retired'

  if (isLifecycleLocked) {
    const lockTooltip =
      lifecycleStatus === 'Retired'
        ? t('planEntitlements.lockedRetiredTooltip')
        : t('planEntitlements.lockedPlannedTooltip')

    return (
      <Tooltip>
        <TooltipTrigger
          render={
            <span
              role="img"
              tabIndex={0}
              aria-label={`${ariaLabel}: ${lockTooltip}`}
              className={`inline-flex size-6 cursor-not-allowed items-center justify-center rounded-md border border-border/60 bg-muted/50 text-muted-foreground/80 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring/45 ${className ?? ''}`}
            >
              <LockIcon className="size-3.5" aria-hidden="true" />
            </span>
          }
        />
        <TooltipContent>{lockTooltip}</TooltipContent>
      </Tooltip>
    )
  }

  const canEditByLifecycle =
    lifecycleStatus === 'Available' || originallyIncluded

  const canEdit = canManage && canEditByLifecycle

  const checkbox = (
    <Checkbox
      id={id}
      checked={checked}
      disabled={!canEdit || isSaving}
      aria-label={ariaLabel}
      onCheckedChange={(next) => onCheckedChange(Boolean(next))}
      className={className}
    />
  )

  if (!canEdit) {
    const disabledTooltip = !canManage
      ? t('planEntitlements.permissionReadOnlyTooltip')
      : t('planEntitlements.deprecatedLockedTooltip')

    return (
      <Tooltip>
        <TooltipTrigger
          render={
            <span className="inline-flex cursor-not-allowed items-center">
              {checkbox}
            </span>
          }
        />
        <TooltipContent>{disabledTooltip}</TooltipContent>
      </Tooltip>
    )
  }

  return checkbox
}
