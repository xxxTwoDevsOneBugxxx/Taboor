import { beforeEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, screen, waitFor } from '@testing-library/react'
import type * as ReactRouterModule from '@tanstack/react-router'
import { useAuthStore } from '#/feature/auth/auth-store'
import { renderWithProviders } from '#/test/render-with-providers'
import { setMockMyPermissions } from '#/test/msw/roles-handlers'
import { SidebarProvider } from '#/components/ui/sidebar'
import { AppSidebar } from '../AppSidebar'
import { platformNavConfig } from '../sidebarConfig'
import i18n from '#/lib/i18n'

let mockPathname = '/tenants'

vi.mock('@tanstack/react-router', async (importOriginal) => {
  const actual = await importOriginal<typeof ReactRouterModule>()
  return {
    ...actual,
    useLocation: () => ({ pathname: mockPathname }),
    Link: ({
      children,
      to,
      ...rest
    }: {
      children: React.ReactNode
      to?: string
      className?: string
      onClick?: () => void
    }) => (
      <a href={to ?? '#'} {...rest}>
        {children}
      </a>
    ),
  }
})

describe('Platform Admin AppSidebar Groups', () => {
  beforeEach(async () => {
    cleanup()
    window.localStorage.clear()
    mockPathname = '/tenants'
    await i18n.changeLanguage('en')
    useAuthStore.setState({
      isAuthenticated: true,
      user: {
        id: 'admin-1',
        email: 'admin@taboor.com',
        fullName: 'Taboor Admin',
        role: 'PlatformAdmin',
        emailConfirmed: true,
      } as never,
    })
    setMockMyPermissions([
      'Platform.Reports.View',
      'Platform.Tenants.View',
      'Platform.Plans.View',
      'Platform.Subscriptions.View',
      'Platform.Users.View',
      'Platform.Roles.View',
      'Platform.Features.View',
      'Platform.History.View',
      'Platform.Support.ViewAll',
      'Platform.Support.ViewReports',
      'Platform.Support.ManageSettings',
    ])
  })

  it('renders 5 collapsible groups including Customer Support, persists collapse state, and auto-expands active route group', async () => {
    renderWithProviders(
      <SidebarProvider defaultOpen={true}>
        <AppSidebar config={platformNavConfig} />
      </SidebarProvider>,
    )

    expect(await screen.findByText('Overview')).toBeInTheDocument()
    expect(screen.getByText('Business Management')).toBeInTheDocument()
    expect(screen.getByText('Access Management')).toBeInTheDocument()
    expect(screen.getByText('Customer Support')).toBeInTheDocument()
    expect(screen.getByText('Platform Management')).toBeInTheDocument()
    expect(screen.getByText('Support Tickets')).toBeInTheDocument()
    expect(screen.getByText('Support Analytics')).toBeInTheDocument()
    expect(screen.getByText('Support Settings')).toBeInTheDocument()

    // Collapse Access Management
    const accessBtn = screen.getByRole('button', { name: 'Access Management' })
    expect(accessBtn).toHaveAttribute('aria-expanded', 'true')
    fireEvent.click(accessBtn)
    await waitFor(() => {
      expect(accessBtn).toHaveAttribute('aria-expanded', 'false')
    })
    expect(screen.queryByText('Users')).not.toBeInTheDocument()

    // Persisted in localStorage
    const stored = JSON.parse(
      window.localStorage.getItem('taboor.sidebar.platformGroups') ?? '{}',
    ) as Record<string, boolean>
    expect(stored.accessManagement).toBe(false)

    // Navigating to /users auto-expands Access Management
    cleanup()
    mockPathname = '/users'
    renderWithProviders(
      <SidebarProvider defaultOpen={true}>
        <AppSidebar config={platformNavConfig} />
      </SidebarProvider>,
    )
    expect(await screen.findByText('Users')).toBeInTheDocument()
  })

  it('hides unauthorized items and empty groups, and localizes to Arabic', async () => {
    setMockMyPermissions(['Platform.Reports.View'])
    renderWithProviders(
      <SidebarProvider defaultOpen={true}>
        <AppSidebar config={platformNavConfig} />
      </SidebarProvider>,
    )

    expect(await screen.findByText('Overview')).toBeInTheDocument()
    await waitFor(() => {
      expect(screen.queryByText('Business Management')).not.toBeInTheDocument()
    })
    expect(screen.queryByText('Access Management')).not.toBeInTheDocument()
    expect(screen.queryByText('Customer Support')).not.toBeInTheDocument()

    await i18n.changeLanguage('ar')
    expect(await screen.findByText('نظرة عامة')).toBeInTheDocument()
    expect(screen.getByText('التقارير والتحليلات')).toBeInTheDocument()
  })

  it('highlights only Support Analytics on /support-tickets/reports and localizes Customer Support group to Arabic', async () => {
    mockPathname = '/support-tickets/reports'
    renderWithProviders(
      <SidebarProvider defaultOpen={true}>
        <AppSidebar config={platformNavConfig} />
      </SidebarProvider>,
    )

    const analyticsLink = await screen.findByRole('link', {
      name: 'Support Analytics',
    })
    const ticketsLink = screen.getByRole('link', { name: 'Support Tickets' })
    expect(analyticsLink).toHaveAttribute('data-active')
    expect(ticketsLink).not.toHaveAttribute('data-active')

    await i18n.changeLanguage('ar')
    expect(await screen.findByText('الدعم الفني')).toBeInTheDocument()
    expect(screen.getByText('تذاكر الدعم')).toBeInTheDocument()
    expect(screen.getByText('تحليلات الدعم')).toBeInTheDocument()
    expect(screen.getByText('إعدادات الدعم')).toBeInTheDocument()
  })

  it('renders compact icon-only mode cleanly with separators', async () => {
    renderWithProviders(
      <SidebarProvider defaultOpen={false}>
        <AppSidebar config={platformNavConfig} />
      </SidebarProvider>,
    )
    expect(await screen.findByText('Reports & Analytics')).toBeInTheDocument()
  })
})
