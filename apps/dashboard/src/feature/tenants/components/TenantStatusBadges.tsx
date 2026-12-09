import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import type {
  SubscriptionStatus,
  TenantQuotaStatus,
  TenantStatus,
} from '../types/tenant-types'

export function TenantStatusBadge({
  status,
  isDeleted = false,
}: {
  status: TenantStatus
  isDeleted?: boolean
}) {
  const { t } = useTranslation('tenants')

  if (isDeleted) {
    return <Badge variant="muted">{t('statuses.Deleted')}</Badge>
  }

  switch (status) {
    case 'Active':
      return <Badge variant="success">{t('statuses.Active')}</Badge>
    case 'Pending':
      return <Badge variant="warning">{t('statuses.Pending')}</Badge>
    case 'Suspended':
      return <Badge variant="destructive">{t('statuses.Suspended')}</Badge>
    default:
      return <Badge variant="muted">{status}</Badge>
  }
}

export function SubscriptionStatusBadge({
  status,
}: {
  status?: SubscriptionStatus | null
}) {
  const { t } = useTranslation('tenants')

  if (!status) {
    return <Badge variant="muted">{t('subStatuses.None')}</Badge>
  }

  switch (status) {
    case 'Active':
      return <Badge variant="success">{t('subStatuses.Active')}</Badge>
    case 'Trialing':
      return <Badge variant="info">{t('subStatuses.Trialing')}</Badge>
    case 'PastDue':
      return <Badge variant="warning">{t('subStatuses.PastDue')}</Badge>
    case 'Canceled':
    case 'Expired':
      return <Badge variant="destructive">{t(`subStatuses.${status}`)}</Badge>
    default:
      return <Badge variant="muted">{status}</Badge>
  }
}

export function QuotaStatusBadge({ status }: { status: TenantQuotaStatus }) {
  const { t } = useTranslation('tenants')

  switch (status) {
    case 'Unlimited':
      return <Badge variant="info">{t('details.quota.statuses.Unlimited')}</Badge>
    case 'Normal':
      return <Badge variant="success">{t('details.quota.statuses.Normal')}</Badge>
    case 'NearLimit':
      return <Badge variant="warning">{t('details.quota.statuses.NearLimit')}</Badge>
    case 'AtLimit':
    case 'OverLimit':
      return (
        <Badge variant="destructive">
          {t(`details.quota.statuses.${status}`)}
        </Badge>
      )
    default:
      return <Badge variant="muted">{t('details.quota.statuses.Unavailable')}</Badge>
  }
}
