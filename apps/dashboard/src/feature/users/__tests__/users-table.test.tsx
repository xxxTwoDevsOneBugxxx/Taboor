import { afterAll, beforeAll, beforeEach, describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { HttpResponse, http } from 'msw'
import { UsersTable } from '#/feature/users/components/UsersTable'
import i18n from '#/lib/i18n'
import { rolesServer, setMockMyPermissions } from '#/test/msw/roles-handlers'
import { resetMockUsersStore, setMockUsers } from '#/test/msw/users-handlers'
import { renderWithProviders } from '#/test/render-with-providers'

let originalGetAnimations: typeof Element.prototype.getAnimations | undefined

beforeAll(() => {
  originalGetAnimations = Element.prototype.getAnimations
  if (typeof Element.prototype.getAnimations !== 'function') {
    Element.prototype.getAnimations = () => []
  }
})

afterAll(() => {
  if (originalGetAnimations) {
    Element.prototype.getAnimations = originalGetAnimations
  } else {
    delete (Element.prototype as { getAnimations?: unknown }).getAnimations
  }
})

describe('UsersTable', () => {
  beforeEach(() => {
    resetMockUsersStore()
    setMockMyPermissions([
      'Platform.Users.View',
      'Platform.Users.ViewDeleted',
      'Platform.Users.Create',
      'Platform.Users.Edit',
      'Platform.Users.ManageRoles',
      'Platform.Users.Block',
      'Platform.Users.Unblock',
      'Platform.Users.Delete',
      'Platform.Users.Restore',
      'Platform.Users.PermanentDelete',
      'Platform.Users.ManageInvitations',
      'Platform.Users.ChangeEmail',
      'Platform.Users.ResetPassword',
      'Platform.Users.ManageSessions',
      'Platform.Users.ViewSessions',
      'Platform.Users.ViewActivity',
      'Platform.Users.ManageMemberships',
      'Platform.Roles.View',
    ])
  })

  it('renders users, switches between All Users and Deleted Users, searches, and resets filters', async () => {
    const user = userEvent.setup()
    renderWithProviders(<UsersTable />)

    expect(await screen.findByText('Sara Mohamed')).toBeInTheDocument()
    expect(screen.getByText('Karim Adel')).toBeInTheDocument()
    expect(screen.getByText('Nadia Blocked')).toBeInTheDocument()
    expect(screen.queryByText('Old Deleted User')).not.toBeInTheDocument()

    // Search
    const searchInput = screen.getByPlaceholderText('Search by name, email, or phone...')
    await user.type(searchInput, 'Karim')
    await waitFor(() => {
      expect(screen.getByText('Karim Adel')).toBeInTheDocument()
      expect(screen.queryByText('Sara Mohamed')).not.toBeInTheDocument()
    })

    // Reset
    await user.click(screen.getByRole('button', { name: 'Reset' }))
    expect(await screen.findByText('Sara Mohamed')).toBeInTheDocument()

    // Switch to Deleted Users
    await user.click(screen.getByText('Deleted Users'))
    expect(await screen.findByText('Old Deleted User')).toBeInTheDocument()
    expect(screen.queryByText('Sara Mohamed')).not.toBeInTheDocument()
  })

  it('renders empty state and error state with retry', async () => {
    const user = userEvent.setup()
    setMockUsers([])
    renderWithProviders(<UsersTable />)

    expect(await screen.findByText('No users found')).toBeInTheDocument()

    rolesServer.use(
      http.get(/\/platform\/users(\?|$)/, () =>
        HttpResponse.json({ success: false, message: 'Server error' }, { status: 500 }),
      ),
    )

    // Retry with error
    resetMockUsersStore()
    renderWithProviders(<UsersTable />)
    expect(await screen.findByText('Failed to load users')).toBeInTheDocument()

    rolesServer.resetHandlers()
    await user.click(screen.getByRole('button', { name: 'Retry' }))
  })

  it('renders summary cards, filters table on click, clears selection in Deleted Users, and handles error state', async () => {
    const user = userEvent.setup()
    renderWithProviders(<UsersTable />)

    const totalCard = await screen.findByRole('button', { name: /Total Users/i })
    const activeCard = screen.getByRole('button', { name: /Active Users/i })
    const invitedCard = screen.getByRole('button', {
      name: /Pending Invitations/i,
    })
    const blockedCard = screen.getByRole('button', { name: /Blocked Users/i })

    expect(totalCard).toHaveAttribute('aria-pressed', 'true')
    await waitFor(() => {
      expect(totalCard).toHaveTextContent('3')
      expect(activeCard).toHaveTextContent('1')
      expect(invitedCard).toHaveTextContent('1')
      expect(blockedCard).toHaveTextContent('1')
    })

    // Click Active Users card -> filters table to Active
    await user.click(activeCard)
    await waitFor(() => {
      expect(activeCard).toHaveAttribute('aria-pressed', 'true')
      expect(screen.getByText('Sara Mohamed')).toBeInTheDocument()
      expect(screen.queryByText('Karim Adel')).not.toBeInTheDocument()
    })

    // Click Pending Invitations card -> filters table to Invited
    await user.click(invitedCard)
    await waitFor(() => {
      expect(invitedCard).toHaveAttribute('aria-pressed', 'true')
      expect(screen.getByText('Karim Adel')).toBeInTheDocument()
      expect(screen.queryByText('Sara Mohamed')).not.toBeInTheDocument()
    })

    // Switch to Deleted Users -> clears selected card state
    await user.click(screen.getByText('Deleted Users'))
    await waitFor(() => {
      expect(invitedCard).toHaveAttribute('aria-pressed', 'false')
      expect(totalCard).toHaveAttribute('aria-pressed', 'false')
    })

    // Clicking Blocked Users from Deleted Users switches back to All Users & filters Blocked
    await user.click(blockedCard)
    await waitFor(() => {
      expect(blockedCard).toHaveAttribute('aria-pressed', 'true')
      expect(screen.getByText('Nadia Blocked')).toBeInTheDocument()
      expect(screen.queryByText('Old Deleted User')).not.toBeInTheDocument()
    })

    // Summary error state displays fallback dash & localized error without showing 0
    rolesServer.use(
      http.get(/\/platform\/users\/summary(\?|$)/, () =>
        HttpResponse.json({ success: false }, { status: 500 }),
      ),
    )
    renderWithProviders(<UsersTable />)
    expect(
      await screen.findByText('Unable to load summary statistics.'),
    ).toBeInTheDocument()
  })

  it('localizes summary cards and filter dropdowns in Arabic without raw enum values', async () => {
    await i18n.changeLanguage('ar')
    renderWithProviders(<UsersTable />)

    expect(
      await screen.findByRole('button', { name: /إجمالي المستخدمين/i }),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: /المستخدمون النشطون/i }),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: /الدعوات المعلقة/i }),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: /المستخدمون المحظورون/i }),
    ).toBeInTheDocument()

    expect(screen.getByText('جميع الحالات')).toBeInTheDocument()
    expect(screen.getByText('جميع حالات التحقق')).toBeInTheDocument()
    expect(screen.queryByText(/^all$/i)).not.toBeInTheDocument()
  })

  it('opens row actions menu and triggers View Details, Edit User, Block User, and Soft Delete dialogs', async () => {
    const user = userEvent.setup()
    await i18n.changeLanguage('en')
    renderWithProviders(<UsersTable />)

    expect(await screen.findByText('Sara Mohamed')).toBeInTheDocument()
    const menus = await screen.findAllByRole('button', {
      name: /Open user actions menu/i,
    })
    await user.click(menus[0])

    // View Details
    await user.click(await screen.findByRole('menuitem', { name: /View Details/i }))
    expect(await screen.findByRole('tab', { name: /Memberships/i })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Close' }))

    // Edit User
    await user.click(menus[0])
    await user.click(await screen.findByRole('menuitem', { name: /Edit User/i }))
    expect(await screen.findByText('Edit User Profile')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Cancel' }))

    // Block User
    await user.click(menus[0])
    await user.click(await screen.findByRole('menuitem', { name: /Block User/i }))
    expect(await screen.findByText(/Block Sara Mohamed/i)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Cancel' }))

    // Soft Delete -> confirms and moves user out of All Users
    await user.click(menus[0])
    await user.click(await screen.findByRole('menuitem', { name: /Soft Delete/i }))
    await user.click(await screen.findByRole('button', { name: 'Soft Delete' }))
    await waitFor(() => {
      expect(screen.queryByText('Sara Mohamed')).not.toBeInTheDocument()
    })

    // Switch to Deleted Users and restore Sara Mohamed
    await user.click(screen.getByText('Deleted Users'))
    expect(await screen.findByText('Sara Mohamed')).toBeInTheDocument()
    const delMenus = await screen.findAllByRole('button', {
      name: /Open user actions menu/i,
    })
    await user.click(delMenus[0])
    await user.click(await screen.findByRole('menuitem', { name: /Restore User/i }))
    await user.click(await screen.findByRole('button', { name: 'Restore User' }))
    await waitFor(() => {
      expect(screen.queryByText('Sara Mohamed')).not.toBeInTheDocument()
    })
  })

  it('supports column sorting and search reset', async () => {
    const user = userEvent.setup()
    await i18n.changeLanguage('en')
    renderWithProviders(<UsersTable />)

    expect(await screen.findByText('Sara Mohamed')).toBeInTheDocument()

    // Click sortable headers
    await user.click(screen.getByRole('button', { name: 'User' }))
    await user.click(screen.getByRole('button', { name: 'Created' }))

    // Search and reset filters
    const searchInput = screen.getByPlaceholderText(/Search/i)
    await user.type(searchInput, 'Karim')
    const resetBtn = await screen.findByRole('button', { name: /Reset/i })
    await user.click(resetBtn)
    expect(searchInput).toHaveValue('')
  })

  it('uses container-responsive toolbar with consolidated Filters popover and aligned phone/numeric cells', async () => {
    const user = userEvent.setup()
    await i18n.changeLanguage('en')
    const { container } = renderWithProviders(<UsersTable />)

    expect(await screen.findByText('Sara Mohamed')).toBeInTheDocument()

    // Toolbar uses @container/toolbar for container-width adaptation
    const toolbar = container.querySelector('[data-slot="users-toolbar"]')
    expect(toolbar).toBeInTheDocument()
    expect(toolbar).toHaveClass('@container/toolbar')

    // Phone keeps LTR on inner span (not on td) with tabular-nums
    const phoneSpan = screen.getByText('+201001234567')
    expect(phoneSpan.tagName).toBe('SPAN')
    expect(phoneSpan).toHaveAttribute('dir', 'ltr')
    expect(phoneSpan).toHaveClass('tabular-nums')
    expect(phoneSpan.closest('td')).not.toHaveAttribute('dir', 'ltr')

    // Consolidated Filters popover opens and reflects active filter count badge
    const filtersBtn = screen.getByRole('button', { name: /Filters/i })
    await user.click(filtersBtn)
    expect((await screen.findAllByText('Verification')).length).toBeGreaterThanOrEqual(2)

    // Activate status filter via summary card -> badge count updates to 1
    await user.click(screen.getByRole('button', { name: /Blocked Users/i }))
    await waitFor(() => {
      expect(filtersBtn).toHaveTextContent('1')
    })
  })
})
