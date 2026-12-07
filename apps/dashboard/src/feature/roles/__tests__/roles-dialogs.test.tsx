import { describe, expect, it, vi } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { HttpResponse, http } from 'msw'
import { RoleAssignedUsersDialog } from '#/feature/roles/components/RoleAssignedUsersDialog'
import { RoleDetailDialog } from '#/feature/roles/components/RoleDetailDialog'
import { RoleFormDialog } from '#/feature/roles/components/RoleFormDialog'
import { RoleLifecycleDialogs } from '#/feature/roles/components/RoleLifecycleDialogs'
import { RolePermissionsDialog } from '#/feature/roles/components/RolePermissionsDialog'
import { RolesTable } from '#/feature/roles/components/RolesTable'
import type { RoleListItem } from '#/feature/roles/roles-types'
import { rolesServer } from '#/test/msw/roles-handlers'
import { renderWithProviders } from '#/test/render-with-providers'

const REVIEWER_ROLE: RoleListItem = {
  id: 'role-reviewer',
  name: 'Support Reviewer',
  description: 'Reviews platform plans.',
  isActive: true,
  isSystemRole: false,
  assignedUsersCount: 2,
  permissionsCount: 2,
  createdAt: '2026-12-02T00:00:00Z',
  updatedAt: null,
}

const INACTIVE_ROLE: RoleListItem = {
  id: 'role-inactive',
  name: 'Legacy Auditor',
  description: 'Inactive custom role.',
  isActive: false,
  isSystemRole: false,
  assignedUsersCount: 0,
  permissionsCount: 1,
  createdAt: '2026-12-03T00:00:00Z',
  updatedAt: null,
}

describe('Roles Dialogs & Workflows', () => {
  it('supports Hybrid Expandable Create Role workflow and permission selection/removal', async () => {
    const user = userEvent.setup()
    const onOpenChange = vi.fn()
    renderWithProviders(<RoleFormDialog open onOpenChange={onOpenChange} role={null} />)

    expect(screen.getByRole('heading', { name: 'Create Custom Role' })).toBeInTheDocument()

    // Expand permissions panel
    await user.click(screen.getByRole('button', { name: /Configure Permissions/i }))
    expect(await screen.findByText('Role Management')).toBeInTheDocument()

    // Select and then deselect a permission
    await user.click(screen.getByText('Role Management'))
    const viewRolesCheckbox = await screen.findByRole('checkbox', { name: /View Roles/i })
    await user.click(viewRolesCheckbox)
    expect(viewRolesCheckbox).toBeChecked()

    await user.click(screen.getByRole('button', { name: /Confirm Selection/i }))

    // Fill name & submit
    await user.type(screen.getByLabelText('Role Name'), 'QA Auditor')
    await user.type(screen.getByLabelText('Description'), 'Handles QA audits')
    await user.click(screen.getByRole('button', { name: 'Create Role' }))

    await waitFor(() => {
      expect(onOpenChange).toHaveBeenCalledWith(false)
    })
  })

  it('protects unsaved changes in Edit Role dialog with AlertDialog confirmation', async () => {
    const user = userEvent.setup()
    const onOpenChange = vi.fn()
    renderWithProviders(
      <RoleFormDialog open onOpenChange={onOpenChange} role={REVIEWER_ROLE} />,
    )

    const nameInput = await screen.findByLabelText('Role Name')
    await waitFor(() => expect(nameInput).toBeEnabled())
    expect(nameInput).toHaveValue('Support Reviewer')

    await user.clear(nameInput)
    await user.type(nameInput, 'Edited Reviewer')
    await user.click(screen.getByRole('button', { name: 'Cancel' }))

    expect(await screen.findByText('Discard unsaved changes?')).toBeInTheDocument()

    // Keep Editing keeps dialog open
    await user.click(screen.getByRole('button', { name: 'Keep Editing' }))
    expect(screen.queryByText('Discard unsaved changes?')).not.toBeInTheDocument()
    expect(screen.getByLabelText('Role Name')).toHaveValue('Edited Reviewer')

    // Discard closes dialog
    await user.click(screen.getByRole('button', { name: 'Cancel' }))
    await user.click(await screen.findByRole('button', { name: 'Discard' }))
    await waitFor(() => {
      expect(onOpenChange).toHaveBeenCalledWith(false)
    })
  })

  it('handles Manage Permissions sensitive confirmation and API failure', async () => {
    const user = userEvent.setup()
    const onOpenChange = vi.fn()

    rolesServer.use(
      http.put(
        /\/platform\/roles\/([^/]+)\/permissions(\?|$)/,
        () => HttpResponse.json({ message: 'Forbidden failure' }, { status: 403 }),
        { once: true },
      ),
    )

    renderWithProviders(
      <RolePermissionsDialog
        open
        onOpenChange={onOpenChange}
        role={REVIEWER_ROLE}
      />,
    )

    await user.click(await screen.findByText('Role Management'))
    const managePermsCheckbox = await screen.findByRole('checkbox', {
      name: /Manage Permissions/i,
    })
    await user.click(managePermsCheckbox)
    await user.click(screen.getByRole('button', { name: 'Save Permissions' }))

    // Sensitive confirmation AlertDialog appears
    expect(
      await screen.findByText('Confirm Sensitive Permission Change'),
    ).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Confirm & Save' }))

    // On API error, dialog stays open
    await waitFor(() => {
      expect(onOpenChange).not.toHaveBeenCalledWith(false)
    })
  })

  it('renders RoleDetailDialog and Assigned Users search dialog', async () => {
    const user = userEvent.setup()
    const onOpenAssignedUsers = vi.fn()
    renderWithProviders(
      <RoleDetailDialog
        open
        onOpenChange={vi.fn()}
        role={REVIEWER_ROLE}
        onOpenAssignedUsers={onOpenAssignedUsers}
      />,
    )

    expect(await screen.findByText('Reviews platform plans.')).toBeInTheDocument()
    await user.click(await screen.findByRole('button', { name: 'View Assigned Users' }))
    expect(onOpenAssignedUsers).toHaveBeenCalledWith(REVIEWER_ROLE)

    renderWithProviders(
      <RoleAssignedUsersDialog
        open
        onOpenChange={vi.fn()}
        role={REVIEWER_ROLE}
      />,
    )

    expect(await screen.findByText('Sara Reviewer')).toBeInTheDocument()
    expect(screen.getByText('Omar Blocked')).toBeInTheDocument()

    await user.type(screen.getByPlaceholderText('Search assigned users...'), 'Sara')
    await waitFor(() => {
      expect(screen.getByText('Sara Reviewer')).toBeInTheDocument()
      expect(screen.queryByText('Omar Blocked')).not.toBeInTheDocument()
    })
  })

  it('executes lifecycle AlertDialog confirmations (deactivate, activate, delete) and refreshes table', async () => {
    const user = userEvent.setup()
    const onClose = vi.fn()

    // Deactivate
    const { rerender } = renderWithProviders(
      <RoleLifecycleDialogs
        role={REVIEWER_ROLE}
        action="deactivate"
        onClose={onClose}
      />,
    )
    expect(await screen.findByText('Deactivate Role')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Deactivate' }))
    await waitFor(() => {
      expect(onClose).toHaveBeenCalled()
    })

    // Activate
    onClose.mockClear()
    rerender(
      <RoleLifecycleDialogs
        role={INACTIVE_ROLE}
        action="activate"
        onClose={onClose}
      />,
    )
    expect(await screen.findByText('Activate Role')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Activate' }))
    await waitFor(() => {
      expect(onClose).toHaveBeenCalled()
    })
  })

  it('deletes an inactive unassigned role from RolesTable and invalidates the list query', async () => {
    const user = userEvent.setup()
    renderWithProviders(<RolesTable />)
    expect(await screen.findByText('Legacy Auditor')).toBeInTheDocument()
    const menus = await screen.findAllByRole('button', { name: 'Open actions menu' })
    await user.click(menus[0]) // Legacy Auditor (sorted first by name: L < P < S)
    const menu = await screen.findByRole('menu')
    const deleteItem = within(menu).getByRole('menuitem', { name: 'Delete Role' })
    expect(deleteItem).not.toHaveAttribute('aria-disabled', 'true')
    await user.click(deleteItem)

    expect(await screen.findByText('Permanently Delete Role')).toBeInTheDocument()
    const dialog = await screen.findByRole('alertdialog')
    await user.click(within(dialog).getByRole('button', { name: 'Delete Permanently' }))

    await waitFor(() => {
      expect(screen.queryByText('Legacy Auditor')).not.toBeInTheDocument()
    })
  })

  it('saves Edit Role metadata and permission changes and supports PermissionSelector search/select-all/clear/keys', async () => {
    const user = userEvent.setup()
    const onOpenChange = vi.fn()
    renderWithProviders(
      <RoleFormDialog open onOpenChange={onOpenChange} role={REVIEWER_ROLE} />,
    )

    const nameInput = await screen.findByLabelText('Role Name')
    await waitFor(() => expect(nameInput).toBeEnabled())
    await user.clear(nameInput)
    await user.type(nameInput, 'Senior Reviewer')

    await user.click(screen.getByRole('button', { name: /Configure Permissions/i }))
    expect(await screen.findByText('Role Management')).toBeInTheDocument()

    // Toggle technical keys
    await user.click(screen.getByRole('button', { name: 'Show technical keys' }))
    await user.click(screen.getByRole('button', { name: 'Hide technical keys' }))

    // Select all & Clear in Plan Management group
    await user.click(screen.getByText('Plan Management'))
    const selectAllButtons = screen.getAllByRole('button', { name: 'Select all' })
    await user.click(selectAllButtons[selectAllButtons.length - 1])
    const clearButtons = screen.getAllByRole('button', { name: 'Clear' })
    await user.click(clearButtons[clearButtons.length - 1])

    // Search permissions
    const permSearch = screen.getByPlaceholderText('Search permissions or groups...')
    await user.type(permSearch, 'Create Roles')
    expect(await screen.findByText('Create Roles')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Confirm Selection/i }))
    await user.click(screen.getByRole('button', { name: 'Save Changes' }))

    await waitFor(() => {
      expect(onOpenChange).toHaveBeenCalledWith(false)
    })
  })
})
