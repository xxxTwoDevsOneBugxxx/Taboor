import * as React from 'react'
import { createFileRoute } from '@tanstack/react-router'
import { DownloadIcon, PlusIcon, ShieldAlertIcon } from 'lucide-react'
import { ExportDialog } from '#/feature/exports/components/ExportDialog'
import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import { Button } from '#/components/ui/button'
import { Skeleton } from '#/components/ui/skeleton'
import {
  useHasPlatformPermission,
  useMyPlatformPermissions,
} from '#/feature/roles/hooks/use-roles'
import { UserFormDialog } from '#/feature/users/components/UserFormDialog'
import { UsersTable } from '#/feature/users/components/UsersTable'

export const Route = createFileRoute('/_authenticated/_platformAdmin/users')({
  component: UsersPage,
})

function UsersPage() {
  const { t } = useTranslation(['users', 'reports'])
  const [isCreateOpen, setIsCreateOpen] = React.useState(false)
  const [isExportOpen, setIsExportOpen] = React.useState(false)

  const { isLoading: isPermissionsLoading } = useMyPlatformPermissions()
  const canView = useHasPlatformPermission('Platform.Users.View')
  const canCreate = useHasPlatformPermission('Platform.Users.Create')
  const canExport = useHasPlatformPermission('Platform.Users.Export')

  return (
    <>
      <PageHeader
        title={t('title')}
        description={t('description')}
        actions={
          canView ? (
            <div className="flex items-center gap-2">
              {canExport && (
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={() => setIsExportOpen(true)}
                  className="gap-1.5"
                >
                  <DownloadIcon className="size-4" />
                  <span className="hidden sm:inline">{t('reports:actions.export')}</span>
                </Button>
              )}
              {canCreate && (
                <Button
                  type="button"
                  size="sm"
                  onClick={() => setIsCreateOpen(true)}
                  className="gap-1.5"
                >
                  <PlusIcon className="size-4" />
                  <span>{t('createUser')}</span>
                </Button>
              )}
            </div>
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
          <UsersTable />
        )}
      </div>

      <UserFormDialog
        open={isCreateOpen}
        onOpenChange={setIsCreateOpen}
        user={null}
      />

      <ExportDialog
        moduleKey="Users"
        open={isExportOpen}
        onOpenChange={setIsExportOpen}
      />
    </>
  )
}
