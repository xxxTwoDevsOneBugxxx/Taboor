import * as React from 'react'
import { createFileRoute } from '@tanstack/react-router'
import { PlusIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import { Button } from '#/components/ui/button'
import { TenantFormSheet } from '#/feature/tenants/components/TenantFormSheet'
import { TenantsTable } from '#/feature/tenants/components/TenantsTable'

export const Route = createFileRoute('/_authenticated/_platformAdmin/tenants')({
  component: RouteComponent,
})

function RouteComponent() {
  const { t } = useTranslation('common')
  const [isCreateOpen, setIsCreateOpen] = React.useState(false)

  return (
    <>
      <PageHeader
        title={t('pages.tenants.title')}
        description={t('pages.tenants.description')}
        actions={
          <Button
            size="sm"
            onClick={() => setIsCreateOpen(true)}
            className="gap-1.5 cursor-pointer"
          >
            <PlusIcon className="size-4" />
            <span>{t('tenantsTable.actions.addTenant')}</span>
          </Button>
        }
      />
      <div className="mt-4">
        <TenantsTable />
      </div>

      <TenantFormSheet
        open={isCreateOpen}
        onOpenChange={setIsCreateOpen}
        tenant={null}
      />
    </>
  )
}
