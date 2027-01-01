import { describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { HttpResponse, http } from 'msw'
import { RolesTable } from '#/feature/roles/components/RolesTable'
import type { RoleDetail } from '#/feature/roles/roles-types'
import i18n from '#/lib/i18n'
import {
  rolesServer,
  setMockMyPermissions,
  setMockRoles,
} from '#/test/msw/roles-handlers'
import { renderWithProviders } from '#/test/render-with-providers'

describe('RolesTable', () => {
  it('renders roles list, supports search, status/type filters, sorting, and reset', async () => {
    const user = userEvent.setup()
    renderWithProviders(<RolesTable />)

    expect(await screen.findByText('PlatformAdmin')).toBeInTheDocument()
    expect(screen.getByText('Support Reviewer')).toBeInTheDocument()
    expect(screen.getByText('Legacy Auditor')).toBeInTheDocument()

    // Filter by System type
    await user.click(screen.getByRole('button', { name: 'System' }))
    await waitFor(() => {
      expect(screen.getByText('PlatformAdmin')).toBeInTheDocument()
      expect(screen.queryByText('Support Reviewer')).not.toBeInTheDocument()
    })

    // Reset filters
    await user.click(screen.getByRole('button', { name: 'Reset' }))
    expect(await screen.findByText('Support Reviewer')).toBeInTheDocument()

    // Filter by Inactive status
    await user.click(screen.getByRole('button', { name: 'Inactive' }))
    await waitFor(() => {
      expect(screen.getByText('Legacy Auditor')).toBeInTheDocument()
      expect(screen.queryByText('PlatformAdmin')).not.toBeInTheDocument()
    })

    // Search
    await user.click(screen.getByRole('button', { name: 'All Statuses' }))
    const searchInput = screen.getByPlaceholderText('Search roles by name or description...')
    await user.type(searchInput, 'Reviewer')
    await waitFor(() => {
      expect(screen.getByText('Support Reviewer')).toBeInTheDocument()
      expect(screen.queryByText('PlatformAdmin')).not.toBeInTheDocument()
    })

    // Sort by Role column
    await user.clear(searchInput)
    await user.click(screen.getByRole('button', { name: 'Role' }))
    expect(await screen.findByText('PlatformAdmin')).toBeInTheDocument()
  })

  it('renders empty state and error state with retry', async () => {
    const user = userEvent.setup()
    rolesServer.use(
      http.get(
        /\/platform\/roles(\?|$)/,
        () => HttpResponse.json({ message: 'Server error' }, { status: 500 }),
        { once: true },
      ),
    )

    renderWithProviders(<RolesTable />)
    expect(await screen.findByText('Failed to load roles')).toBeInTheDocument()

    // Retry succeeds
    await user.click(screen.getByRole('button', { name: 'Retry' }))
    expect(await screen.findByText('PlatformAdmin')).toBeInTheDocument()

    // Empty state
    setMockRoles([])
    await user.click(screen.getByRole('button', { name: 'Active' }))
    expect(await screen.findByText('No roles found')).toBeInTheDocument()
  })

  it('paginates when more than 10 roles exist', async () => {
    const user = userEvent.setup()
    const manyRoles: RoleDetail[] = Array.from({ length: 12 }, (_, idx) => ({
      id: `r-${idx + 1}`,
      name: `Custom Role ${String(idx + 1).padStart(2, '0')}`,
      description: 'Paged role',
      isActive: true,
      isSystemRole: false,
      assignedUsersCount: 0,
      permissions: ['Platform.Roles.View'],
      createdAt: '2026-12-01T00:00:00Z',
      updatedAt: null,
    }))
    setMockRoles(manyRoles)

    renderWithProviders(<RolesTable />)
    expect(await screen.findByText('Custom Role 01')).toBeInTheDocument()
    expect(screen.queryByText('Custom Role 11')).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Next' }))
    expect(await screen.findByText('Custom Role 11')).toBeInTheDocument()
  })

  it('enforces permission-based action visibility and system role restrictions', async () => {
    const user = userEvent.setup()
    setMockMyPermissions(['Platform.Roles.View'])

    renderWithProviders(<RolesTable />)
    expect(await screen.findByText('Support Reviewer')).toBeInTheDocument()

    const menus = await screen.findAllByRole('button', { name: 'Open actions menu' })
    await user.click(menus[1]) // Support Reviewer

    const menu = await screen.findByRole('menu')
    expect(within(menu).getByText('View Details')).toBeInTheDocument()
    expect(within(menu).queryByText('Edit Role')).not.toBeInTheDocument()
    expect(within(menu).queryByText('Manage Permissions')).not.toBeInTheDocument()
    expect(within(menu).queryByText('Delete Role')).not.toBeInTheDocument()
  })

  it('supports Arabic localization', async () => {
    await i18n.changeLanguage('ar')
    renderWithProviders(<RolesTable />)

    expect(await screen.findByText('PlatformAdmin')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'كل الحالات' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'كل الأنواع' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /إجمالي الأدوار/i })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /الأدوار النشطة/i })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /الأدوار غير النشطة/i })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: /أدوار النظام/i })).toBeInTheDocument()

    await i18n.changeLanguage('en')
  })

  it('renders Roles summary cards, filters table on click, and clears selection on custom filter combo', async () => {
    const user = userEvent.setup()
    renderWithProviders(<RolesTable />)

    const totalCard = await screen.findByRole('button', { name: /^Total Roles/i })
    const activeCard = screen.getByRole('button', { name: /^Active Roles/i })
    const inactiveCard = screen.getByRole('button', { name: /^Inactive Roles/i })
    const systemCard = screen.getByRole('button', { name: /^System Roles/i })

    expect(totalCard).toHaveAttribute('aria-pressed', 'true')
    await waitFor(() => {
      expect(totalCard).toHaveTextContent('3')
      expect(activeCard).toHaveTextContent('2')
      expect(inactiveCard).toHaveTextContent('1')
      expect(systemCard).toHaveTextContent('1')
    })

    // Click System Roles -> filters to system roles (subset of Total Roles)
    await user.click(systemCard)
    await waitFor(() => {
      expect(systemCard).toHaveAttribute('aria-pressed', 'true')
      expect(screen.getByText('PlatformAdmin')).toBeInTheDocument()
      expect(screen.queryByText('Support Reviewer')).not.toBeInTheDocument()
    })

    // Combine System + Active manually -> no card matches, so none selected
    await user.click(screen.getByRole('button', { name: 'Active' }))
    await waitFor(() => {
      expect(systemCard).toHaveAttribute('aria-pressed', 'false')
      expect(totalCard).toHaveAttribute('aria-pressed', 'false')
      expect(activeCard).toHaveAttribute('aria-pressed', 'false')
    })

    // Click Inactive Roles -> resets type filter and shows inactive roles
    await user.click(inactiveCard)
    await waitFor(() => {
      expect(inactiveCard).toHaveAttribute('aria-pressed', 'true')
      expect(screen.getByText('Legacy Auditor')).toBeInTheDocument()
      expect(screen.queryByText('PlatformAdmin')).not.toBeInTheDocument()
    })
  })

  it('uses container-responsive toolbar with consolidated Filters popover and centered tabular numeric cells', async () => {
    const user = userEvent.setup()
    await i18n.changeLanguage('en')
    const { container } = renderWithProviders(<RolesTable />)

    expect(await screen.findByText('PlatformAdmin')).toBeInTheDocument()

    const toolbar = container.querySelector('[data-slot="roles-toolbar"]')
    expect(toolbar).toBeInTheDocument()
    expect(toolbar).toHaveClass('@container/toolbar')

    // Consolidated Filters popover opens and shows active filter count badge when filtered
    const filtersBtn = screen.getByRole('button', { name: /Filters/i })
    await user.click(filtersBtn)
    expect(screen.getAllByLabelText('Status').length).toBeGreaterThanOrEqual(1)
    expect(screen.getAllByLabelText('Role Type').length).toBeGreaterThanOrEqual(1)

    await user.click(screen.getByRole('button', { name: /System Roles/i }))
    await waitFor(() => {
      expect(filtersBtn).toHaveTextContent('1')
    })
  })
})
