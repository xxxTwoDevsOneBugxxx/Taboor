import { createFileRoute } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import { Skeleton } from '#/components/ui/skeleton'
import { BusinessProfileCard } from '#/feature/my-tenant/components/BusinessProfileCard'
import { PlanQuotaCard } from '#/feature/my-tenant/components/PlanQuotaCard'
import { PublicBookingLinkCard } from '#/feature/my-tenant/components/PublicBookingLinkCard'
import { useCurrentTenant } from '#/feature/my-tenant/use-current-tenant'

export const Route = createFileRoute('/_authenticated/dashboard/settings')({
  component: RouteComponent,
})

function SettingsSkeleton() {
  return (
    <div className="grid gap-6 lg:grid-cols-3">
      <div className="lg:col-span-2">
        <Skeleton className="h-[360px] w-full rounded-xl" />
      </div>
      <div className="space-y-6">
        <Skeleton className="h-[200px] w-full rounded-xl" />
        <Skeleton className="h-[280px] w-full rounded-xl" />
      </div>
    </div>
  )
}

function RouteComponent() {
  const { t } = useTranslation('common')
  const { activeTenant, isOwner, isOperational, isLoading } = useCurrentTenant()

  const canEdit = isOwner && isOperational
  const readOnlyReason = !isOperational
    ? 'notOperational'
    : !isOwner
      ? 'notOwner'
      : null

  return (
    <>
      <PageHeader
        title={t('pages.settings.title')}
        description={t('pages.settings.description')}
      />

      {isLoading ? (
        <SettingsSkeleton />
      ) : !activeTenant ? (
        <div className="rounded-xl border bg-card p-6 text-sm text-muted-foreground">
          {t('workspace.settings.noWorkspaceFound')}
        </div>
      ) : (
        <div className="grid gap-6 lg:grid-cols-3">
          <div className="lg:col-span-2">
            <BusinessProfileCard
              tenant={activeTenant}
              canEdit={canEdit}
              readOnlyReason={readOnlyReason}
            />
          </div>

          <div className="space-y-6">
            <PublicBookingLinkCard slug={activeTenant.slug} />
            <PlanQuotaCard tenant={activeTenant} />
          </div>
        </div>
      )}
    </>
  )
}
