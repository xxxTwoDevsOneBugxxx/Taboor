import { Outlet } from '@tanstack/react-router'

import { PageHeaderSlotProvider } from '#/components/layout/PageHeaderSlot'
import { SidebarInset, SidebarProvider } from '#/components/ui/sidebar'
import ShellHeader from '#/components/ShellHeader'
import { TenantStatusBanner } from '#/feature/my-tenant/components/TenantStatusBanner'
import AppSidebar from './AppSidebar'
import type { SidebarConfig } from './sidebarConfig'

type DashboardShellProps = {
  navConfig: SidebarConfig
  isTenantLayout?: boolean
}

export function DashboardShell({
  navConfig,
  isTenantLayout = false,
}: DashboardShellProps) {
  return (
    <SidebarProvider>
      <AppSidebar config={navConfig} isTenantLayout={isTenantLayout} />
      <SidebarInset className="h-svh overflow-y-auto">
        <PageHeaderSlotProvider>
          <ShellHeader />
          <div className="w-full flex-1 p-4 sm:p-6 lg:p-8">
            {isTenantLayout && <TenantStatusBanner />}
            <Outlet />
          </div>
        </PageHeaderSlotProvider>
      </SidebarInset>
    </SidebarProvider>
  )
}

export default DashboardShell
