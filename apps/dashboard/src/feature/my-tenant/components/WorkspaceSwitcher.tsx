import {
  CheckIcon,
  ChevronsUpDownIcon,
  CopyIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Avatar, AvatarFallback, AvatarImage } from '#/components/ui/avatar'
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuGroup,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '#/components/ui/dropdown-menu'
import {
  SidebarMenu,
  SidebarMenuButton,
  SidebarMenuItem,
  useSidebar,
} from '#/components/ui/sidebar'
import { toast } from '#/components/ui/toast'
import { useDirection } from '#/hooks/use-direction'
import { useCurrentTenant } from '../use-current-tenant'

function getInitials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return 'TB'
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase()
  return (parts[0][0] + parts[1][0]).toUpperCase()
}

export function WorkspaceSwitcher() {
  const { tenants, activeTenant, switchTenant, isLoading } = useCurrentTenant()
  const { t } = useTranslation('common')
  const direction = useDirection()
  const { isMobile } = useSidebar()

  if (isLoading) {
    return (
      <SidebarMenu>
        <SidebarMenuItem>
          <div className="h-11 w-full animate-pulse rounded-md bg-sidebar-accent/50 group-data-[collapsible=icon]:size-8 group-data-[collapsible=icon]:mx-auto" />
        </SidebarMenuItem>
      </SidebarMenu>
    )
  }

  if (!activeTenant) {
    return null
  }

  const handleCopyBookingLink = async () => {
    const bookingUrl = `${window.location.origin}/t/${activeTenant.slug}`
    try {
      await navigator.clipboard.writeText(bookingUrl)
      toast.add({
        title: t('workspace.bookingLinkCopied'),
        description: bookingUrl,
        type: 'success',
      })
    } catch {
      toast.add({
        title: bookingUrl,
        type: 'info',
      })
    }
  }

  const roleKey = activeTenant.role.toLowerCase() as 'owner' | 'admin' | 'staff'

  return (
    <SidebarMenu>
      <SidebarMenuItem>
        <DropdownMenu>
          <DropdownMenuTrigger
            render={
              <SidebarMenuButton
                size="lg"
                tooltip={activeTenant.name}
                className="h-12 group-data-[collapsible=icon]:justify-center"
              />
            }
          >
            <Avatar size="sm" className="rounded-md after:rounded-md">
              {activeTenant.logoUrl && (
                <AvatarImage
                  src={activeTenant.logoUrl}
                  alt={activeTenant.name}
                  className="rounded-md"
                />
              )}
              <AvatarFallback className="rounded-md bg-primary/15 text-primary font-semibold">
                {getInitials(activeTenant.name)}
              </AvatarFallback>
            </Avatar>

            <div className="grid flex-1 text-start text-sm leading-tight group-data-[collapsible=icon]:hidden">
              <span className="truncate font-semibold">
                {activeTenant.name}
              </span>
              <span className="truncate text-xs text-muted-foreground">
                {t(`tenantDetails.roles.${roleKey}`)} · /t/{activeTenant.slug}
              </span>
            </div>

            <ChevronsUpDownIcon className="ms-auto size-4 shrink-0 text-muted-foreground group-data-[collapsible=icon]:hidden" />
          </DropdownMenuTrigger>

          <DropdownMenuContent
            side={isMobile ? 'bottom' : direction === 'rtl' ? 'left' : 'right'}
            align="start"
            sideOffset={10}
            className="w-64"
          >
            {tenants.length > 1 && (
              <>
                <DropdownMenuGroup>
                  <DropdownMenuLabel className="text-xs text-muted-foreground">
                    {t('workspace.switchWorkspace')}
                  </DropdownMenuLabel>
                  {tenants.map((tenant) => {
                    const isSelected = tenant.id === activeTenant.id
                    return (
                      <DropdownMenuItem
                        key={tenant.id}
                        onClick={() => {
                          if (!isSelected) {
                            switchTenant(tenant.id)
                            toast.add({
                              title: t('workspace.switchedTo', {
                                name: tenant.name,
                              }),
                              type: 'info',
                            })
                          }
                        }}
                      >
                        <Avatar size="sm" className="rounded-md after:rounded-md">
                          {tenant.logoUrl && (
                            <AvatarImage
                              src={tenant.logoUrl}
                              alt={tenant.name}
                              className="rounded-md"
                            />
                          )}
                          <AvatarFallback className="rounded-md bg-primary/15 text-primary text-[10px] font-semibold">
                            {getInitials(tenant.name)}
                          </AvatarFallback>
                        </Avatar>
                        <div className="flex min-w-0 flex-1 flex-col">
                          <span className="truncate font-medium">
                            {tenant.name}
                          </span>
                          <span className="truncate text-[11px] text-muted-foreground">
                            /t/{tenant.slug}
                          </span>
                        </div>
                        {isSelected && (
                          <CheckIcon className="ms-auto size-4 text-primary" />
                        )}
                      </DropdownMenuItem>
                    )
                  })}
                </DropdownMenuGroup>
                <DropdownMenuSeparator />
              </>
            )}

            <DropdownMenuItem onClick={() => void handleCopyBookingLink()}>
              <CopyIcon />
              <span>{t('workspace.copyBookingLink')}</span>
            </DropdownMenuItem>
          </DropdownMenuContent>
        </DropdownMenu>
      </SidebarMenuItem>
    </SidebarMenu>
  )
}
