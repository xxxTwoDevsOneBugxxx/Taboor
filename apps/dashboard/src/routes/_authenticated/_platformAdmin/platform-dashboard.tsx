import { Navigate, createFileRoute } from '@tanstack/react-router'
import { ShieldAlertIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import { Card, CardContent, CardHeader, CardTitle } from '#/components/ui/card'
import { Spinner } from '#/components/ui/spinner'
import { PlatformDashboardPage } from '#/feature/platform-dashboard/components/PlatformDashboardPage'
import { useMyPlatformPermissions } from '#/feature/roles/hooks/use-roles'
import {
  DASHBOARD_VIEW_PERMISSION,
  getFirstAccessiblePlatformRoute,
} from '#/lib/auth-routing'

export const Route = createFileRoute(
  '/_authenticated/_platformAdmin/platform-dashboard',
)({
  component: PlatformDashboardRouteComponent,
})

function PlatformDashboardRouteComponent() {
  const { t } = useTranslation('platformDashboard')
  const { data: permissions, isLoading, isError } = useMyPlatformPermissions()

  if (isLoading) {
    return (
      <div className="flex min-h-[240px] items-center justify-center">
        <Spinner className="size-6" />
      </div>
    )
  }

  const hasAccess =
    !isError && Boolean(permissions?.includes(DASHBOARD_VIEW_PERMISSION))

  if (!hasAccess) {
    const fallbackRoute = permissions
      ? getFirstAccessiblePlatformRoute(permissions)
      : null

    if (fallbackRoute && fallbackRoute !== '/platform-dashboard') {
      return <Navigate to={fallbackRoute} replace />
    }

    return (
      <div className="space-y-6">
        <PageHeader title={t('title')} />
        <Card className="border-destructive/30">
          <CardHeader className="flex flex-row items-center gap-3 space-y-0">
            <ShieldAlertIcon className="size-5 shrink-0 text-destructive" />
            <CardTitle className="text-base">{t('accessDeniedTitle')}</CardTitle>
          </CardHeader>
          <CardContent className="text-sm text-muted-foreground">
            {t('accessDeniedDescription')}
          </CardContent>
        </Card>
      </div>
    )
  }

  return <PlatformDashboardPage />
}
