import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import {
  Tooltip,
  TooltipContent,
  TooltipTrigger,
} from '#/components/ui/tooltip'
import type {
  FeatureAccessMode,
  FeatureLifecycleStatus,
  FeatureOverrideState,
  FeatureRestrictionMode,
} from '../types/feature-types'

export function FeatureLifecycleBadge({
  status,
}: {
  status: FeatureLifecycleStatus
}) {
  const { t } = useTranslation('features')
  const variant =
    status === 'Available'
      ? 'success'
      : status === 'Planned'
        ? 'info'
        : status === 'Deprecated'
          ? 'warning'
          : 'destructive'

  const badge = <Badge variant={variant}>{t(`lifecycle.${status}`)}</Badge>

  if (status === 'Available') {
    return badge
  }

  return (
    <Tooltip>
      <TooltipTrigger
        render={
          <span
            tabIndex={0}
            className="inline-flex cursor-help items-center rounded-full focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring/45"
          >
            {badge}
          </span>
        }
      />
      <TooltipContent>{t('lifecycleTooltip')}</TooltipContent>
    </Tooltip>
  )
}

export function GlobalStatusBadge({
  lifecycleStatus,
  restrictionMode,
}: {
  lifecycleStatus: FeatureLifecycleStatus
  restrictionMode: FeatureRestrictionMode
}) {
  const { t } = useTranslation('features')
  if (lifecycleStatus === 'Planned') {
    return <Badge variant="muted">{t('globalStatus.planned')}</Badge>
  }
  if (lifecycleStatus === 'Retired') {
    return <Badge variant="destructive">{t('lifecycle.Retired')}</Badge>
  }
  if (restrictionMode === 'FullDisable') {
    return <Badge variant="destructive">{t('globalStatus.fullDisable')}</Badge>
  }
  if (restrictionMode === 'Restricted') {
    return <Badge variant="warning">{t('globalStatus.restricted')}</Badge>
  }
  return <Badge variant="success">{t('globalStatus.enabled')}</Badge>
}

export function FeatureAccessModeBadge({ mode }: { mode: FeatureAccessMode }) {
  const { t } = useTranslation('features')
  const variant =
    mode === 'Normal'
      ? 'success'
      : mode === 'Restricted'
        ? 'warning'
        : mode === 'FullDisable'
          ? 'destructive'
          : 'muted'
  return <Badge variant={variant}>{t(`accessMode.${mode}`)}</Badge>
}

export function FeatureOverrideStateBadge({
  state,
}: {
  state: FeatureOverrideState
}) {
  const { t } = useTranslation('features')
  const variant =
    state === 'Enabled'
      ? 'success'
      : state === 'Disabled'
        ? 'destructive'
        : 'muted'
  return <Badge variant={variant}>{t(`overrideState.${state}`)}</Badge>
}
