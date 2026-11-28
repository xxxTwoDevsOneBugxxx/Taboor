import { AlertTriangleIcon, ShieldAlertIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { useCurrentTenant } from '../use-current-tenant'

export function TenantStatusBanner() {
  const { activeTenant, isSuspended, isOperational, isLoading } =
    useCurrentTenant()
  const { t } = useTranslation('common')

  if (isLoading || !activeTenant || isOperational) {
    return null
  }

  const title = isSuspended
    ? t('workspace.statusBanner.suspendedTitle')
    : t('workspace.statusBanner.subscriptionTitle')

  const description = isSuspended
    ? t('workspace.statusBanner.suspendedDescription')
    : t('workspace.statusBanner.subscriptionDescription')

  const Icon = isSuspended ? ShieldAlertIcon : AlertTriangleIcon

  return (
    <div
      role="alert"
      className="mb-4 flex items-start gap-3 rounded-xl border border-destructive/30 bg-destructive/10 px-4 py-3 text-destructive"
    >
      <Icon className="mt-0.5 size-5 shrink-0" />
      <div className="min-w-0 flex-1">
        <div className="flex flex-wrap items-center gap-2">
          <p className="text-sm font-semibold">{title}</p>
          <span className="rounded-full border border-destructive/30 bg-background/70 px-2 py-0.5 text-[11px] font-medium">
            {t('workspace.statusBanner.readOnlyBadge')}
          </span>
        </div>
        <p className="mt-0.5 text-xs text-destructive/90">{description}</p>
      </div>
    </div>
  )
}
