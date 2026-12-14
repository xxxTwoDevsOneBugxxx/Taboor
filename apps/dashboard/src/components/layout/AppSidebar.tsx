import * as React from 'react'
import { Link, useLocation } from '@tanstack/react-router'
import { Collapsible } from '@base-ui/react/collapsible'
import { ChevronDownIcon, ChevronRightIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'

import { Logo } from '#/components/brand/logo'
import { useDirection } from '#/hooks/use-direction'
import { useMyPlatformPermissions } from '#/feature/roles/hooks/use-roles'
import {
  Sidebar,
  SidebarContent,
  SidebarFooter,
  SidebarGroup,
  SidebarGroupContent,
  SidebarGroupLabel,
  SidebarHeader,
  SidebarMenu,
  SidebarMenuBadge,
  SidebarMenuButton,
  SidebarMenuItem,
  SidebarMenuSub,
  SidebarMenuSubButton,
  SidebarMenuSubItem,
  SidebarSeparator,
  useSidebar,
} from '#/components/ui/sidebar'
import type { SidebarConfig } from './sidebarConfig'
import { WorkspaceSwitcher } from '#/feature/my-tenant/components/WorkspaceSwitcher'
import NavUser from './NavUser'

type AppSidebarProps = {
  config: SidebarConfig
  isTenantLayout?: boolean
}

const SIDEBAR_GROUPS_STORAGE_KEY = 'taboor.sidebar.platformGroups'

function readStoredGroupPrefs(): Record<string, boolean> {
  if (typeof window === 'undefined') return {}
  try {
    const raw = window.localStorage.getItem(SIDEBAR_GROUPS_STORAGE_KEY)
    if (!raw) return {}
    const parsed = JSON.parse(raw) as unknown
    if (parsed && typeof parsed === 'object') {
      return parsed as Record<string, boolean>
    }
    return {}
  } catch {
    return {}
  }
}

export function AppSidebar({ config, isTenantLayout = false }: AppSidebarProps) {
  const { state, isMobile, setOpenMobile } = useSidebar()
  const { pathname } = useLocation()
  const direction = useDirection()
  const { t } = useTranslation('navbar')
  const { data: myPermissions } = useMyPlatformPermissions()
  const [groupPrefs, setGroupPrefs] = React.useState<Record<string, boolean>>(
    readStoredGroupPrefs,
  )

  const permissionSet = React.useMemo(
    () => new Set(myPermissions ?? []),
    [myPermissions],
  )

  const isItemVisible = React.useCallback(
    (item: {
      requiredPermission?: string
      requiredAnyPermissions?: string[]
      isFuture?: boolean
    }) => {
      if (item.isFuture) return false
      if (isTenantLayout) return true
      if (item.requiredAnyPermissions?.length) {
        if (!myPermissions) return true
        return item.requiredAnyPermissions.some((p) => permissionSet.has(p))
      }
      if (!item.requiredPermission) return true
      if (!myPermissions) return true // Before permissions load, preserve layout; routes remain guarded
      return permissionSet.has(item.requiredPermission)
    },
    [isTenantLayout, myPermissions, permissionSet],
  )

  const handleNavClick = React.useCallback(() => {
    if (isMobile) {
      setOpenMobile(false)
    }
  }, [isMobile, setOpenMobile])

  // Automatically close mobile sidebar on any route transition
  React.useEffect(() => {
    if (isMobile) {
      setOpenMobile(false)
    }
  }, [pathname, isMobile, setOpenMobile])

  const allNavUrls = React.useMemo(
    () =>
      config.flatMap((section) =>
        section.items.filter((i) => !i.isFuture).map((i) => i.url),
      ),
    [config],
  )

  const isActive = React.useCallback(
    (url: string) => {
      if (pathname === url) return true
      if (!pathname.startsWith(`${url}/`)) return false
      const hasMoreSpecificMatch = allNavUrls.some(
        (other) =>
          other !== url &&
          other.startsWith(`${url}/`) &&
          (pathname === other || pathname.startsWith(`${other}/`)),
      )
      return !hasMoreSpecificMatch
    },
    [pathname, allNavUrls],
  )

  const itemLabel = (key: string) => t(`items.${key}`)
  const isIconCollapsed = state === 'collapsed' && !isMobile

  // Auto-expand any collapsible group whose child route is active
  React.useEffect(() => {
    for (const section of config) {
      if (section.type === 'flat' && section.collapsibleGroup) {
        const groupId = section.id ?? section.labelKey
        const hasActiveChild = section.items.some(
          (item) => !item.isFuture && isActive(item.url),
        )
        if (hasActiveChild && groupPrefs[groupId] === false) {
          setGroupPrefs((prev) => {
            const next = { ...prev, [groupId]: true }
            try {
              window.localStorage.setItem(
                SIDEBAR_GROUPS_STORAGE_KEY,
                JSON.stringify(next),
              )
            } catch {
              // ignore storage quota errors
            }
            return next
          })
        }
      }
    }
  }, [config, groupPrefs, isActive])

  const toggleGroup = (groupId: string) => {
    setGroupPrefs((prev) => {
      const current = prev[groupId] ?? true
      const next = { ...prev, [groupId]: !current }
      try {
        window.localStorage.setItem(
          SIDEBAR_GROUPS_STORAGE_KEY,
          JSON.stringify(next),
        )
      } catch {
        // ignore storage quota errors
      }
      return next
    })
  }

  return (
    <Sidebar collapsible="icon" side={direction === 'rtl' ? 'right' : 'left'}>
      <SidebarHeader className="h-14 justify-center px-2 group-data-[collapsible=icon]:px-0">
        <div
          className="flex items-center group-data-[collapsible=icon]:justify-center"
          onClick={handleNavClick}
        >
          <Logo
            size="xs"
            scale={1.3}
            hideWordmark={state === 'collapsed' && !isMobile}
          />
        </div>
      </SidebarHeader>
      <SidebarSeparator className="mx-0" />

      <SidebarContent>
        {isTenantLayout && (
          <SidebarGroup className="pb-0">
            <SidebarGroupContent>
              <WorkspaceSwitcher />
            </SidebarGroupContent>
          </SidebarGroup>
        )}
        {config.map((section, sectionIdx) => {
          const visibleItems = section.items.filter(isItemVisible)
          if (visibleItems.length === 0) {
            return null
          }

          if (section.type === 'collapsible') {
            return (
              <SidebarGroup key={section.labelKey}>
                <SidebarGroupLabel>{t(section.labelKey)}</SidebarGroupLabel>
                <SidebarGroupContent>
                  <SidebarMenu>
                    <Collapsible.Root defaultOpen className="group/collapsible">
                      <SidebarMenuItem>
                        <Collapsible.Trigger
                          render={
                            <SidebarMenuButton
                              tooltip={t(section.triggerKey)}
                            />
                          }
                        >
                          <section.icon />
                          <span>{t(section.triggerKey)}</span>
                          <ChevronRightIcon className="icon-flip ms-auto transition-transform duration-200 motion-reduce:transition-none group-data-open/collapsible:rotate-90" />
                        </Collapsible.Trigger>
                        <Collapsible.Panel>
                          <SidebarMenuSub>
                            {visibleItems.map((item) => (
                              <SidebarMenuSubItem key={item.key}>
                                <SidebarMenuSubButton
                                  render={
                                    <Link
                                      to={item.url}
                                      onClick={handleNavClick}
                                    />
                                  }
                                  isActive={isActive(item.url)}
                                >
                                  <item.icon />
                                  <span>{itemLabel(item.key)}</span>
                                </SidebarMenuSubButton>
                              </SidebarMenuSubItem>
                            ))}
                          </SidebarMenuSub>
                        </Collapsible.Panel>
                      </SidebarMenuItem>
                    </Collapsible.Root>
                  </SidebarMenu>
                </SidebarGroupContent>
              </SidebarGroup>
            )
          }

          const groupId = section.id ?? section.labelKey
          const isGroupOpen = isIconCollapsed ? true : (groupPrefs[groupId] ?? true)

          return (
            <React.Fragment key={section.labelKey}>
              {isIconCollapsed && sectionIdx > 0 && (
                <SidebarSeparator className="mx-2 my-1" />
              )}
              <SidebarGroup className="py-1.5">
                {section.collapsibleGroup && !isIconCollapsed ? (
                  <button
                    type="button"
                    aria-expanded={isGroupOpen}
                    onClick={() => toggleGroup(groupId)}
                    className="flex h-7 w-full items-center justify-between rounded-md px-2 text-xs font-medium text-sidebar-foreground/70 transition-colors hover:bg-sidebar-accent/50 hover:text-sidebar-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-sidebar-ring"
                  >
                    <span className="truncate">{t(section.labelKey)}</span>
                    <ChevronDownIcon
                      className={`size-3.5 shrink-0 transition-transform duration-200 motion-reduce:transition-none ${
                        isGroupOpen ? 'rotate-0' : '-rotate-90 rtl:rotate-90'
                      }`}
                    />
                  </button>
                ) : (
                  <SidebarGroupLabel>{t(section.labelKey)}</SidebarGroupLabel>
                )}
                {isGroupOpen && (
                  <SidebarGroupContent>
                    <SidebarMenu className="gap-1">
                      {visibleItems.map((item) => (
                        <SidebarMenuItem key={item.key}>
                          <SidebarMenuButton
                            render={
                              <Link to={item.url} onClick={handleNavClick} />
                            }
                            isActive={isActive(item.url)}
                            tooltip={itemLabel(item.key)}
                          >
                            <item.icon />
                            <span>{itemLabel(item.key)}</span>
                            {item.badge && (
                              <SidebarMenuBadge>{item.badge}</SidebarMenuBadge>
                            )}
                          </SidebarMenuButton>
                        </SidebarMenuItem>
                      ))}
                    </SidebarMenu>
                  </SidebarGroupContent>
                )}
              </SidebarGroup>
            </React.Fragment>
          )
        })}
      </SidebarContent>

      <SidebarFooter>
        <NavUser />
      </SidebarFooter>
    </Sidebar>
  )
}

export default AppSidebar
