import { afterAll, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { UserFormDialog } from '#/feature/users/components/UserFormDialog'
import { BlockUserDialog } from '#/feature/users/components/BlockUserDialog'
import { ChangeUserEmailDialog } from '#/feature/users/components/ChangeUserEmailDialog'
import { ManageUserMembershipsDialog } from '#/feature/users/components/ManageUserMembershipsDialog'
import { ManageUserRolesDialog } from '#/feature/users/components/ManageUserRolesDialog'
import { UserDetailDialog } from '#/feature/users/components/UserDetailDialog'
import { RoleMultiSelect } from '#/feature/users/components/RoleMultiSelect'
import { UserLifecycleDialogs } from '#/feature/users/components/UserLifecycleDialogs'
import type { UserListItem } from '#/feature/users/users-types'
import { HttpResponse, http } from 'msw'
import { rolesServer, setMockMyPermissions } from '#/test/msw/roles-handlers'
import { resetMockUsersStore } from '#/test/msw/users-handlers'
import { renderWithProviders } from '#/test/render-with-providers'

let originalGetAnimations: typeof Element.prototype.getAnimations | undefined

beforeAll(() => {
  originalGetAnimations = Element.prototype.getAnimations
  if (typeof Element.prototype.getAnimations !== 'function') {
    Element.prototype.getAnimations = () => []
  }
  if (typeof Element.prototype.scrollIntoView !== 'function') {
    Element.prototype.scrollIntoView = () => {}
  }
})

afterAll(() => {
  if (originalGetAnimations) {
    Element.prototype.getAnimations = originalGetAnimations
  } else {
    delete (Element.prototype as { getAnimations?: unknown }).getAnimations
  }
})

const sampleUser: UserListItem = {
  id: 'user-1',
  fullName: 'Sara Mohamed',
  email: 'sara@taboor.com',
  phoneNumber: '+201001234567',
  status: 'Active',
  emailConfirmed: true,
  isActivated: true,
  isBlocked: false,
  blockedUntil: null,
  isDeleted: false,
  deletedAt: null,
  deletedByUserId: null,
  deletedByName: null,
  roles: [{ id: 'r-admin', name: 'PlatformAdmin', isActive: true, isSystemRole: true }],
  membershipsCount: 1,
  lastLoginAt: '2026-12-07T10:00:00Z',
  createdAt: '2026-11-01T10:00:00Z',
}

describe('Users Dialogs & Details', () => {
  beforeEach(() => {
    resetMockUsersStore()
    setMockMyPermissions([
      'Platform.Users.View',
      'Platform.Users.Create',
      'Platform.Users.Edit',
      'Platform.Users.Block',
      'Platform.Users.PermanentDelete',
      'Platform.Users.ViewSessions',
      'Platform.Users.ViewActivity',
      'Platform.Users.ManageSessions',
      'Platform.Users.RevokeSessions',
      'Platform.Roles.View',
    ])
  })

  it('validates and submits Create User form with searchable RoleMultiSelect', async () => {
    const user = userEvent.setup()
    const onOpenChange = vi.fn()
    renderWithProviders(
      <UserFormDialog open onOpenChange={onOpenChange} user={null} />,
    )

    expect(await screen.findByText('Create & Invite User')).toBeInTheDocument()

    // Submit empty shows validation error
    await user.click(screen.getByRole('button', { name: 'Create & Send Invitation' }))
    expect(await screen.findAllByText('This field is required.')).not.toHaveLength(0)

    await user.type(screen.getByLabelText(/Full Name/i), 'New Platform User')
    await user.type(screen.getByLabelText(/Email Address/i), 'newuser@taboor.com')
    await user.click(screen.getByRole('button', { name: 'Create & Send Invitation' }))

    await waitFor(() => {
      expect(onOpenChange).toHaveBeenCalledWith(false)
    })
  })

  it('prefills existing blockReason when updating block duration for a blocked user', async () => {
    const blockedUser: UserListItem = {
      ...sampleUser,
      id: 'user-3',
      fullName: 'Nadia Blocked',
      email: 'nadia@taboor.com',
      status: 'Blocked',
      isBlocked: true,
      blockedUntil: '2026-12-20T10:00:00Z',
    }
    renderWithProviders(
      <BlockUserDialog open onOpenChange={vi.fn()} user={blockedUser} />,
    )

    const reasonInput = await screen.findByLabelText(/Block Reason/i)
    await waitFor(() => {
      expect(reasonInput).toHaveValue('Security review')
    })
  })

  it('requires block reason in BlockUserDialog and submits block', async () => {
    const user = userEvent.setup()
    const onOpenChange = vi.fn()
    renderWithProviders(
      <BlockUserDialog open onOpenChange={onOpenChange} user={sampleUser} />,
    )

    await user.click(screen.getByRole('button', { name: 'Block User' }))
    expect(await screen.findByText('A block reason is required.')).toBeInTheDocument()

    await user.type(screen.getByLabelText(/Block Reason/i), 'Abuse detected')
    await user.click(screen.getByRole('button', { name: 'Block User' }))

    await waitFor(() => {
      expect(onOpenChange).toHaveBeenCalledWith(false)
    })
  })

  it('prefills existing blockReason when updating block duration for a blocked user', async () => {
    const blockedUser: UserListItem = {
      ...sampleUser,
      id: 'user-3',
      fullName: 'Nadia Blocked',
      email: 'nadia@taboor.com',
      status: 'Blocked',
      isBlocked: true,
      blockedUntil: '2026-12-20T10:00:00Z',
    }
    renderWithProviders(
      <BlockUserDialog open onOpenChange={vi.fn()} user={blockedUser} />,
    )

    const reasonInput = await screen.findByLabelText(/Block Reason/i)
    await waitFor(() => {
      expect(reasonInput).toHaveValue('Security review')
    })
  })

  it('discloses removable memberships and requires exact email confirmation for Permanent Delete', async () => {
    const user = userEvent.setup()
    const onClose = vi.fn()
    renderWithProviders(
      <UserLifecycleDialogs
        user={sampleUser}
        action="permanentDelete"
        onClose={onClose}
      />,
    )

    expect(
      await screen.findByText(/Al-Amal Clinic — Owner/i),
    ).toBeInTheDocument()

    const confirmBtn = screen.getByRole('button', { name: 'Delete Permanently' })
    expect(confirmBtn).toBeDisabled()

    await user.type(
      screen.getByLabelText(/Type the user's email address to confirm/i),
      'sara@taboor.com',
    )
    expect(confirmBtn).toBeEnabled()
  })

  it('shows inline blocking reasons and keeps Delete Permanently disabled when blocked', async () => {
    rolesServer.use(
      http.get(/\/platform\/users\/[^/]+\/permanent-delete-eligibility(\?|$)/, () =>
        HttpResponse.json({
          success: true,
          data: {
            canPermanentlyDelete: false,
            blockingReasons: [
              {
                code: 'LastTenantOwner',
                messageEn: 'User is the last active owner of "Al-Amal Clinic".',
                messageAr: 'المستخدم هو المالك النشط الوحيد.',
                resourceName: 'Al-Amal Clinic',
              },
            ],
            removableMemberships: [],
            rolesCount: 1,
            sessionsCount: 0,
            invitationsCount: 0,
            pendingEmailChangesCount: 0,
          },
        }),
      ),
    )

    renderWithProviders(
      <UserLifecycleDialogs
        user={sampleUser}
        action="permanentDelete"
        onClose={vi.fn()}
      />,
    )

    expect(
      await screen.findByText(/User is the last active owner of "Al-Amal Clinic"\./i),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: 'Delete Permanently' }),
    ).toBeDisabled()
  })

  it('renders UserDetailDialog with Roles & collapsible Permissions in Overview, plus Memberships, Security, and Activity tabs', async () => {
    const user = userEvent.setup()
    renderWithProviders(
      <UserDetailDialog user={sampleUser} open onOpenChange={vi.fn()} />,
    )

    expect(await screen.findByText('Sara Mohamed')).toBeInTheDocument()
    expect(screen.queryByRole('tab', { name: /Roles/i })).not.toBeInTheDocument()

    // Assigned role visible in Overview; effective permissions collapsed by default
    expect(await screen.findByText(/PlatformAdmin/)).toBeInTheDocument()
    expect(screen.queryByText('Platform.Users.View')).not.toBeInTheDocument()

    await user.click(
      screen.getByRole('button', { name: /Effective Permissions/i }),
    )
    expect(await screen.findByText('Platform.Users.View')).toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: /Memberships/i }))
    expect(await screen.findByText('Al-Amal Clinic')).toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: /Security/i }))
    expect(await screen.findByText('Chrome on Windows')).toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: /Activity/i }))
    expect(await screen.findByText('UserCreated')).toBeInTheDocument()
  })

  it('renders ChangeUserEmailDialog, ManageUserRolesDialog, and ManageUserMembershipsDialog', async () => {
    const user = userEvent.setup()
    const onEmailClose = vi.fn()
    renderWithProviders(
      <ChangeUserEmailDialog open onOpenChange={onEmailClose} user={sampleUser} />,
    )
    expect(await screen.findByText('Change User Email')).toBeInTheDocument()
    await user.type(screen.getByLabelText(/New Email Address/i), 'next@taboor.com')
    await user.click(screen.getByRole('button', { name: 'Update Email' }))
    await waitFor(() => {
      expect(onEmailClose).toHaveBeenCalledWith(false)
    })

    const onRolesClose = vi.fn()
    renderWithProviders(
      <ManageUserRolesDialog open onOpenChange={onRolesClose} user={sampleUser} />,
    )
    expect(await screen.findByText('Manage User Roles')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Save Roles' }))
    await waitFor(() => {
      expect(onRolesClose).toHaveBeenCalledWith(false)
    })

    renderWithProviders(
      <ManageUserMembershipsDialog open onOpenChange={vi.fn()} user={sampleUser} />,
    )
    expect(await screen.findByText('Tenant Memberships')).toBeInTheDocument()
    expect(await screen.findByText('Al-Amal Clinic')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Remove' }))
    expect(
      await screen.findByText('Remove Tenant Membership'),
    ).toBeInTheDocument()
    const removeButtons = screen.getAllByRole('button', { name: 'Remove' })
    await user.click(removeButtons[removeButtons.length - 1])

    // Add membership via tenant picker
    await user.click(screen.getByRole('button', { name: /Select a business/i }))
    const businessItem = await screen.findByText('Al-Amal Clinic')
    await user.click(businessItem)
    await user.click(screen.getByRole('button', { name: /Add Membership/i }))
  })

  it('supports RoleMultiSelect toggling and chip removal', async () => {
    const user = userEvent.setup()
    const onChange = vi.fn()
    renderWithProviders(
      <RoleMultiSelect
        selectedRoleIds={['role-admin']}
        onChange={onChange}
        existingAssignedRoles={[
          { id: 'role-admin', name: 'PlatformAdmin', isActive: true, isSystemRole: true },
        ]}
      />,
    )

    expect(await screen.findByText('PlatformAdmin')).toBeInTheDocument()
    // Open role dropdown and toggle another role
    await user.click(screen.getByRole('combobox'))
    const supportOption = await screen.findByText('Support Reviewer')
    await user.click(supportOption)
    expect(onChange).toHaveBeenCalled()

    // Remove existing chip
    const removeChipBtn = screen.getByRole('button', { name: /Remove PlatformAdmin/i })
    await user.click(removeChipBtn)
    expect(onChange).toHaveBeenCalledWith([])
  })

  it('handles session revocation and error paths in UserDetailDialog Security tab', async () => {
    const user = userEvent.setup()
    rolesServer.use(
      http.delete(/\/platform\/users\/[^/]+\/sessions\/[^/]+(\?|$)/, () =>
        HttpResponse.json({ success: false, message: 'Cannot revoke session' }, { status: 500 }),
      ),
      http.delete(/\/platform\/users\/[^/]+\/sessions(\?|$)/, () =>
        HttpResponse.json({ success: true, data: null }),
      ),
    )

    renderWithProviders(
      <UserDetailDialog user={sampleUser} open onOpenChange={vi.fn()} />,
    )

    const secTab = await screen.findByRole('tab', { name: /Security/i })
    await user.click(secTab)
    expect(await screen.findByText('Chrome on Windows')).toBeInTheDocument()

    // Trigger single session revoke (error path)
    await user.click(screen.getByRole('button', { name: /Revoke Session/i }))
    const confirmSingle = await screen.findAllByRole('button', { name: /Revoke Session/i })
    await user.click(confirmSingle[confirmSingle.length - 1])

    // Trigger revoke all sessions (success path)
    await user.click(screen.getByRole('button', { name: /Revoke All Sessions/i }))
    const confirmAll = await screen.findAllByRole('button', { name: /Revoke All Sessions/i })
    await user.click(confirmAll[confirmAll.length - 1])
  })

  it('triggers lifecycle confirmations for resend, cancel, unblock, resetPassword, and revokeAllSessions', async () => {
    const user = userEvent.setup()
    rolesServer.use(
      http.post(/\/platform\/users\/[^/]+\/invitation\/resend(\?|$)/, () =>
        HttpResponse.json({ success: true, data: { emailDelivered: true } }),
      ),
      http.post(/\/platform\/users\/[^/]+\/invitation\/cancel(\?|$)/, () =>
        HttpResponse.json({ success: true, data: null }),
      ),
      http.post(/\/platform\/users\/[^/]+\/unblock(\?|$)/, () =>
        HttpResponse.json({ success: true, data: null }),
      ),
      http.post(/\/platform\/users\/[^/]+\/reset-password(\?|$)/, () =>
        HttpResponse.json({ success: true, data: null }),
      ),
      http.delete(/\/platform\/users\/[^/]+\/sessions(\?|$)/, () =>
        HttpResponse.json({ success: true, data: null }),
      ),
    )

    for (const [action, btnName] of [
      ['resendInvitation', 'Resend Invitation'],
      ['cancelInvitation', 'Cancel Invitation'],
      ['unblock', 'Unblock User'],
      ['resetPassword', 'Send Reset Email'],
      ['revokeAllSessions', 'Revoke All Sessions'],
    ] as const) {
      const onClose = vi.fn()
      renderWithProviders(
        <UserLifecycleDialogs user={sampleUser} action={action} onClose={onClose} />,
      )
      await user.click(screen.getByRole('button', { name: btnName }))
      await waitFor(() => {
        expect(onClose).toHaveBeenCalled()
      })
    }
  })
})
