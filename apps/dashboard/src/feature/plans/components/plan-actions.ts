import {
  EyeIcon,
  PencilIcon,
  PowerIcon,
  PowerOffIcon,
  Trash2Icon,
} from 'lucide-react'
import type { TFunction } from 'i18next'
import type { RowActionItem } from '#/components/ui/responsive-row-actions'
import type { Plan } from '../plans-types'

export interface PlanActionPermissions {
  canView: boolean
  canEdit: boolean
  canActivate: boolean
  canDeactivate: boolean
  canDelete: boolean
}

export interface PlanActionHandlers {
  onViewDetails: (plan: Plan) => void
  onEdit: (plan: Plan) => void
  onActivate: (plan: Plan) => void
  onDeactivate: (plan: Plan) => void
  onDelete: (plan: Plan) => void
}

export interface PlanActionItem extends RowActionItem {
  tooltip?: string
}

export function buildPlanActions(
  plan: Plan,
  perms: PlanActionPermissions,
  handlers: PlanActionHandlers,
  t: TFunction<'plans'>,
): PlanActionItem[] {
  const hasActivePrice = plan.prices.some((p) => p.isActive)
  const hasSubscriptions =
    typeof plan.totalSubscriptionsCount === 'number' &&
    plan.totalSubscriptionsCount > 0

  const deleteDisabledReason = plan.isActive
    ? t('tooltips.deleteActiveBlocked')
    : hasSubscriptions
      ? t('tooltips.deleteReferencedBlocked')
      : undefined

  const actions: PlanActionItem[] = [
    {
      id: 'view-details',
      label: t('actions.viewDetails'),
      icon: EyeIcon,
      priority: 1,
      visible: perms.canView,
      tooltip: t('tooltips.viewDetails'),
      onSelect: () => handlers.onViewDetails(plan),
    },
    {
      id: 'edit',
      label: t('edit'),
      icon: PencilIcon,
      priority: 2,
      visible: perms.canEdit,
      tooltip: t('tooltips.edit'),
      onSelect: () => handlers.onEdit(plan),
    },
  ]

  if (plan.isActive) {
    actions.push({
      id: 'deactivate',
      label: t('deactivate'),
      icon: PowerOffIcon,
      priority: 3,
      visible: perms.canDeactivate,
      tooltip: t('tooltips.deactivate'),
      separatorBefore: true,
      onSelect: () => handlers.onDeactivate(plan),
    })
  } else {
    actions.push({
      id: 'activate',
      label: t('activate'),
      icon: PowerIcon,
      priority: 3,
      visible: perms.canActivate,
      disabled: !hasActivePrice,
      disabledReason: !hasActivePrice
        ? t('tooltips.activateRequiresPrice')
        : undefined,
      tooltip: hasActivePrice
        ? t('tooltips.activate')
        : t('tooltips.activateRequiresPrice'),
      separatorBefore: true,
      onSelect: () => handlers.onActivate(plan),
    })
  }

  actions.push({
    id: 'delete',
    label: t('delete'),
    icon: Trash2Icon,
    priority: 4,
    visible: perms.canDelete,
    disabled: Boolean(deleteDisabledReason),
    disabledReason: deleteDisabledReason,
    tooltip: deleteDisabledReason ?? t('tooltips.deleteEligible'),
    variant: 'destructive',
    separatorBefore: true,
    onSelect: () => handlers.onDelete(plan),
  })

  return actions
}
