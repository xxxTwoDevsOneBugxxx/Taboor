import * as React from 'react'
import { createFileRoute } from '@tanstack/react-router'
import { PlusIcon, ShieldAlertIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import { Button } from '#/components/ui/button'
import { Skeleton } from '#/components/ui/skeleton'
import { RoleFormDialog } from '#/feature/roles/components/RoleFormDialog'
import { RolesTable } from '#/feature/roles/components/RolesTable'
import {
  useHasPlatformPermission,
  useMyPlatformPermissions,
} from '#/feature/roles/hooks/use-roles'

export const Route = createFileRoute('/_authenticated/_platformAdmin/roles')({
  component: RolesPage,
})

function RolesPage() {
  const { t } = useTranslation('roles')
  const [isCreateOpen, setIsCreateOpen] = React.useState(false)

  const { isLoading: isPermissionsLoading } = useMyPlatformPermissions()
  const canView = useHasPlatformPermission('Platform.Roles.View')
  const canCreate = useHasPlatformPermission('Platform.Roles.Create')

  return (
    <>
      <PageHeader
        title={t('title')}
        description={t('description')}
        actions={
          canView && canCreate ? (
            <Button
              type="button"
              size="sm"
              onClick={() => setIsCreateOpen(true)}
              className="gap-1.5"
            >
              <PlusIcon className="size-4" />
              <span>{t('createRole')}</span>
            </Button>
          ) : undefined
        }
      />

      <div className="mt-4">
        {isPermissionsLoading ? (
          <div className="space-y-3">
            <Skeleton className="h-10 w-full" />
            <Skeleton className="h-40 w-full" />
          </div>
        ) : !canView ? (
          <div className="rounded-lg border border-border bg-card p-10 text-center">
            <ShieldAlertIcon className="mx-auto size-10 text-muted-foreground" />
            <p className="mt-3 font-semibold text-foreground">
              {t('unauthorized.title')}
            </p>
            <p className="mt-1 text-sm text-muted-foreground">
              {t('unauthorized.description')}
            </p>
          </div>
        ) : (
          <RolesTable />
        )}
      </div>

      <RoleFormDialog
        open={isCreateOpen}
        onOpenChange={setIsCreateOpen}
        role={null}
      />
    </>
  )
}
