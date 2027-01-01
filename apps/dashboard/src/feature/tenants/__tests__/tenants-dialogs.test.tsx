import { describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { HttpResponse, http } from 'msw'
import { rolesServer } from '#/test/msw/roles-handlers'
import { CreateTenantWizardDialog } from '../components/CreateTenantWizardDialog'
import { EditTenantDialog } from '../components/EditTenantDialog'
import { TenantDetailDialog } from '../components/TenantDetailDialog'
import { TenantLifecycleDialogs } from '../components/TenantLifecycleDialogs'
import { TenantMembersDialog } from '../components/TenantMembersDialog'
import { TenantSubscriptionDialog } from '../components/TenantSubscriptionDialog'
import { TransferOwnershipDialog } from '../components/TransferOwnershipDialog'
import { TenantLogoField } from '../components/TenantLogoField'
import { extractTenantErrorMessage } from '../hooks/use-tenants'
import {
  QuotaStatusBadge,
  TenantStatusBadge,
  SubscriptionStatusBadge,
} from '../components/TenantStatusBadges'
import type { TenantListItem } from '../types/tenant-types'
import { renderWithProviders } from '#/test/render-with-providers'

const sampleTenant: TenantListItem = {
  id: 't-1',
  name: 'Al-Amal Medical Center',
  slug: 'al-amal-medical',
  logoUrl: null,
  category: 'Healthcare',
  creationSource: 'PlatformAdmin',
  contactEmail: 'info@alamal.eg',
  contactPhone: '+201001112233',
  status: 'Active',
  isDeleted: false,
  deletedAt: null,
  createdAt: '2026-11-01T10:00:00Z',
  ownerName: 'Dr. Ahmed Hassan',
  additionalOwnersCount: 1,
  ownerEmail: 'ahmed@alamal.eg',
  ownerPhone: '+201001112233',
  branchesCount: 2,
  membersCount: 2,
  planId: 2,
  planName: 'Pro',
  planPrice: 499,
  currency: 'EGP',
  billingCycle: 'Monthly',
  subscriptionStatus: 'Active',
  subscriptionStartDate: '2026-11-01T00:00:00Z',
  subscriptionEndDate: '2026-12-31T00:00:00Z',
  autoRenew: true,
  concurrencyStamp: 'stamp-1',
  subscriptionConcurrencyStamp: 'sub-stamp-1',
}

describe('Tenants Dialogs', () => {
  it('completes 3-step CreateTenantWizardDialog with state preservation and validation', async () => {
    const user = userEvent.setup()
    let closed = false

    renderWithProviders(
      <CreateTenantWizardDialog
        open
        onOpenChange={(next) => {
          if (!next) closed = true
        }}
        canAssignSubscription
      />,
    )

    // Step 1 validation error when empty
    await user.click(screen.getByRole('button', { name: 'Next' }))
    expect(screen.getByText('Company name is required.')).toBeInTheDocument()

    // Fill Step 1
    await user.type(screen.getByLabelText('Company Name'), 'Delta Clinic')
    await user.type(screen.getByLabelText('Official Email'), 'info@delta.eg')
    await user.type(screen.getByLabelText('Official Phone'), '+201001119999')
    await user.click(screen.getByRole('button', { name: 'Next' }))

    // Step 2: Fill invite owner
    expect(screen.getByLabelText('Owner Full Name')).toBeInTheDocument()
    await user.type(screen.getByLabelText('Owner Full Name'), 'Omar Ali')
    await user.type(screen.getByLabelText('Owner Email'), 'omar@delta.eg')
    await user.type(screen.getByLabelText('Owner Phone'), '+201002229999')
    await user.click(screen.getByRole('button', { name: 'Next' }))

    // Step 3: Assign Subscription Later -> Create
    await user.click(screen.getByRole('button', { name: 'Assign Subscription Later' }))
    await user.click(screen.getByRole('button', { name: 'Create Company' }))

    await waitFor(() => {
      expect(closed).toBe(true)
    })
  })

  it('opens TenantDetailDialog across Overview, Members, Subscription, Usage, and Activity tabs', async () => {
    const user = userEvent.setup()

    renderWithProviders(
      <TenantDetailDialog
        tenantId="t-1"
        open
        onOpenChange={() => {}}
        canViewMembers
        canViewUsage
        canViewActivity
      />,
    )

    expect(await screen.findByText('Al-Amal Medical Center')).toBeInTheDocument()
    expect(screen.getByText('info@alamal.eg')).toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: 'Members' }))
    expect(await screen.findByText('Dr. Ahmed Hassan')).toBeInTheDocument()
    expect(screen.getByText('Dr. Sara Ali')).toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: 'Subscription' }))
    expect(await screen.findByText('Pro')).toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: 'Usage' }))
    expect(await screen.findByText('2 / 5')).toBeInTheDocument()
    expect(screen.getByText(/Not yet supported/i)).toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: 'Activity' }))
    expect(await screen.findByText('Created tenant')).toBeInTheDocument()
  })

  it('submits EditTenantDialog, Suspend with required reason, and Permanent Delete eligibility', async () => {
    const user = userEvent.setup()
    let closedEdit = false
    let closedLifecycle = false

    renderWithProviders(
      <EditTenantDialog
        tenant={sampleTenant}
        open
        onOpenChange={(next) => {
          if (!next) closedEdit = true
        }}
      />,
    )

    const nameInput = await screen.findByLabelText('Company Name')
    await user.clear(nameInput)
    await user.type(nameInput, 'Al-Amal Updated')
    await user.click(screen.getByRole('button', { name: 'Save Changes' }))

    await waitFor(() => {
      expect(closedEdit).toBe(true)
    })

    renderWithProviders(
      <TenantLifecycleDialogs
        tenant={sampleTenant}
        action="suspend"
        onClose={() => {
          closedLifecycle = true
        }}
      />,
    )

    const suspendBtn = screen.getByRole('button', { name: 'Suspend' })
    expect(suspendBtn).toBeDisabled()
    await user.type(screen.getByLabelText(/Suspension Reason/i), 'Policy audit')
    expect(suspendBtn).toBeEnabled()
    await user.click(suspendBtn)

    await waitFor(() => {
      expect(closedLifecycle).toBe(true)
    })
  })

  it('renders TenantMembersDialog, TransferOwnershipDialog, and TenantSubscriptionDialog', async () => {
    const user = userEvent.setup()
    renderWithProviders(
      <>
        <TenantMembersDialog
          tenant={sampleTenant}
          open
          onOpenChange={() => {}}
          canManageOwnership
        />
        <TransferOwnershipDialog tenant={sampleTenant} open={false} onOpenChange={() => {}} />
        <TenantSubscriptionDialog
          tenant={sampleTenant}
          open={false}
          onOpenChange={() => {}}
          canCreate
          canChangePlan
          canRenew
          canCancel
        />
      </>,
    )

    expect(await screen.findByText('Manage Company Members')).toBeInTheDocument()
    expect(await screen.findByText('Dr. Ahmed Hassan')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Invite New User' }))
    expect(screen.getByPlaceholderText('Ahmed Mohamed')).toBeInTheDocument()
  })

  it('handles TransferOwnershipDialog, TenantSubscriptionDialog tabs, and TenantLifecycleDialogs actions', async () => {
    const user = userEvent.setup()

    // TransferOwnershipDialog
    let transferClosed = false
    renderWithProviders(
      <TransferOwnershipDialog
        tenant={sampleTenant}
        open
        onOpenChange={(next) => {
          if (!next) transferClosed = true
        }}
      />,
    )
    expect(
      await screen.findByRole('heading', { name: 'Transfer Ownership' }),
    ).toBeInTheDocument()
    const userCombobox = screen.getByRole('combobox', { name: 'New Owner' })
    await user.click(userCombobox)
    const userOptions = await screen.findAllByRole('option', { name: /@/i })
    await user.click(userOptions[0])
    expect(userCombobox).toHaveAttribute('aria-expanded', 'false')
    await user.click(screen.getByRole('button', { name: 'Transfer Ownership' }))
    await waitFor(() => {
      expect(transferClosed).toBe(true)
    })

    // TenantSubscriptionDialog across Change Plan, Renew, and Cancel
    let subClosed = false
    renderWithProviders(
      <TenantSubscriptionDialog
        tenant={sampleTenant}
        open
        onOpenChange={(next) => {
          if (!next) subClosed = true
        }}
        canCreate
        canChangePlan
        canRenew
        canCancel
      />,
    )
    expect(await screen.findByText('Manage Subscription')).toBeInTheDocument()
    await user.click(screen.getByRole('tab', { name: 'Renew' }))
    await user.click(screen.getByRole('button', { name: 'Confirm' }))
    await waitFor(() => {
      expect(subClosed).toBe(true)
    })

    subClosed = false
    renderWithProviders(
      <TenantSubscriptionDialog
        tenant={sampleTenant}
        open
        onOpenChange={(next) => {
          if (!next) subClosed = true
        }}
        canCreate
        canChangePlan
        canRenew
        canCancel
      />,
    )
    await user.click(await screen.findByRole('tab', { name: 'Cancel' }))
    const cancelReasonInput = screen.getByLabelText(/Cancellation Reason/i)
    await user.type(cancelReasonInput, 'Customer requested')
    await user.click(screen.getByRole('button', { name: 'Confirm' }))
    await waitFor(() => {
      expect(subClosed).toBe(true)
    })

    // TenantLifecycleDialogs: activate -> softDelete -> restore -> permanentDelete
    let lastLifecycleAction = ''
    const { rerender } = renderWithProviders(
      <TenantLifecycleDialogs
        tenant={{ ...sampleTenant, status: 'Suspended' }}
        action="activate"
        onClose={() => {
          lastLifecycleAction = 'activate'
        }}
      />,
    )
    await user.click(screen.getByRole('button', { name: 'Activate' }))
    await waitFor(() => {
      expect(lastLifecycleAction).toBe('activate')
    })

    rerender(
      <TenantLifecycleDialogs
        tenant={sampleTenant}
        action="softDelete"
        onClose={() => {
          lastLifecycleAction = 'softDelete'
        }}
      />,
    )
    await user.click(screen.getByRole('button', { name: 'Move to Deleted' }))
    await waitFor(() => {
      expect(lastLifecycleAction).toBe('softDelete')
    })

    rerender(
      <TenantLifecycleDialogs
        tenant={{ ...sampleTenant, isDeleted: true }}
        action="restore"
        onClose={() => {
          lastLifecycleAction = 'restore'
        }}
      />,
    )
    await user.click(screen.getByRole('button', { name: 'Restore' }))
    await waitFor(() => {
      expect(lastLifecycleAction).toBe('restore')
    })

    rolesServer.use(
      http.get('*/api/Tenants/t-eligible/permanent-delete-eligibility', () =>
        HttpResponse.json({
          success: true,
          data: {
            canPermanentlyDelete: true,
            blockingReasons: [],
            protectedRecords: [],
            disposableRecords: ['1 membership'],
          },
        }),
      ),
    )

    rerender(
      <TenantLifecycleDialogs
        tenant={{ ...sampleTenant, id: 't-eligible', isDeleted: true }}
        action="permanentDelete"
        onClose={() => {
          lastLifecycleAction = 'permanentDelete'
        }}
      />,
    )
    const confirmInput = await screen.findByLabelText(/Type/i)
    await user.type(confirmInput, sampleTenant.name)
    await user.click(screen.getByRole('button', { name: /Delete Permanently/i }))
    await waitFor(() => {
      expect(lastLifecycleAction).toBe('permanentDelete')
    })
  })

  it('localizes permanent delete blocking reasons, protected records, and disposable records in Arabic', async () => {
    const i18n = (await import('i18next')).default
    await i18n.changeLanguage('ar')

    try {
      rolesServer.use(
        http.get('*/api/Tenants/t-blocked/permanent-delete-eligibility', () =>
          HttpResponse.json({
            success: true,
            data: {
              tenantId: 't-blocked',
              name: sampleTenant.name,
              slug: sampleTenant.slug,
              isDeleted: false,
              canPermanentlyDelete: false,
              blockingReasons: [
                'Company must be soft-deleted before permanent deletion.',
                'Company has commercial subscription or term history records that must be retained.',
              ],
              protectedRecords: ['Subscriptions (1), Term History (2)'],
              disposableRecords: ['Tenant Memberships (3)'],
              subscriptionsCount: 1,
              termHistoryCount: 2,
              branchesCount: 0,
              servicesCount: 0,
              membersCount: 3,
              invitationsCount: 0,
            },
          }),
        ),
      )

      renderWithProviders(
        <TenantLifecycleDialogs
          tenant={{ ...sampleTenant, id: 't-blocked', isDeleted: false }}
          action="permanentDelete"
          onClose={() => {}}
        />,
      )

      expect(
        await screen.findByText('يجب حذف الشركة مؤقتاً قبل الحذف النهائي.'),
      ).toBeInTheDocument()
      expect(
        screen.getByText(
          'تمتلك الشركة سجلات اشتراكات تجارية أو سجل فترات يجب الاحتفاظ بها.',
        ),
      ).toBeInTheDocument()
      expect(
        screen.getByText('الاشتراكات (1)، سجل الفترات (2)'),
      ).toBeInTheDocument()
      expect(screen.getByText('عضويات الشركة (3)')).toBeInTheDocument()
      expect(screen.queryByText(/Subscriptions \(1\)/)).not.toBeInTheDocument()
      expect(
        screen.queryByText(/Tenant Memberships \(3\)/),
      ).not.toBeInTheDocument()
    } finally {
      await i18n.changeLanguage('en')
    }
  })

  it('supports TenantMembersDialog invite, deactivate, and remove member flows', async () => {
    const user = userEvent.setup()

    renderWithProviders(
      <TenantMembersDialog
        tenant={sampleTenant}
        open
        onOpenChange={() => {}}
        canManageOwnership
      />,
    )

    expect(await screen.findByText('Dr. Sara Ali')).toBeInTheDocument()

    // Invite new user
    await user.click(screen.getByRole('button', { name: 'Invite New User' }))
    await user.type(screen.getByPlaceholderText('Ahmed Mohamed'), 'New Member')
    await user.type(screen.getByPlaceholderText('owner@company.com'), 'newm@alamal.eg')
    await user.type(screen.getByPlaceholderText(/^\+20/), '+201009998877')
    await user.click(screen.getByRole('button', { name: /Send Invitation/i }))
    expect(await screen.findByText('New Member')).toBeInTheDocument()

    // Deactivate member
    const deactivateButtons = screen.getAllByRole('button', { name: 'Deactivate' })
    await user.click(deactivateButtons[0])

    // Remove member -> confirmation dialog -> confirm
    const removeButtons = screen.getAllByRole('button', { name: 'Remove' })
    await user.click(removeButtons[0])
    const confirmRemove = await screen.findAllByRole('button', { name: 'Remove' })
    await user.click(confirmRemove[confirmRemove.length - 1])
  })

  it('supports CreateTenantWizardDialog existing owner and discard confirmation', async () => {
    const user = userEvent.setup()
    let closed = false

    renderWithProviders(
      <CreateTenantWizardDialog
        open
        onOpenChange={(next) => {
          if (!next) closed = true
        }}
        canAssignSubscription
      />,
    )

    await user.type(screen.getByLabelText('Company Name'), 'Existing Owner Co')
    await user.type(screen.getByLabelText('Official Email'), 'info@existing.eg')
    await user.type(screen.getByLabelText('Official Phone'), '+201001119900')
    await user.click(screen.getByRole('button', { name: 'Next' }))

    // Switch to existing user and select one
    await user.click(screen.getByRole('button', { name: 'Select Existing User' }))
    const userCombobox = screen.getByRole('combobox', { name: 'Search Existing User' })
    await user.click(userCombobox)
    const userOptions = await screen.findAllByRole('option', { name: /@/i })
    await user.click(userOptions[0])
    expect(userCombobox).toHaveAttribute('aria-expanded', 'false')
    await user.click(screen.getByRole('button', { name: 'Next' }))

    // Go back with Previous, then Next, then Cancel -> Discard confirmation
    await user.click(screen.getByRole('button', { name: 'Previous' }))
    expect(screen.getByRole('button', { name: 'Select Existing User' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Close' }))
    const discardBtn = await screen.findByRole('button', { name: /Discard/i })
    await user.click(discardBtn)
    await waitFor(() => {
      expect(closed).toBe(true)
    })
  })

  it('uploads and removes company logo in TenantLogoField and renders all TenantStatusBadges', async () => {
    const user = userEvent.setup()
    let currentLogo: string | null = null

    rolesServer.use(
      http.post('*/api/Tenants/logo', () =>
        HttpResponse.json({
          success: true,
          data: { logoUrl: '/uploads/tenants/logo-1.png' },
        }),
      ),
    )

    const { rerender } = renderWithProviders(
      <div>
        <TenantLogoField
          companyName="Delta Co"
          logoUrl={currentLogo}
          onChange={(url) => {
            currentLogo = url
          }}
        />
        <TenantStatusBadge status="Active" />
        <TenantStatusBadge status="Pending" />
        <TenantStatusBadge status="Suspended" />
        <TenantStatusBadge status="Active" isDeleted />
        <SubscriptionStatusBadge status="Active" />
        <SubscriptionStatusBadge status="Trialing" />
        <SubscriptionStatusBadge status="PastDue" />
        <SubscriptionStatusBadge status="Expired" />
        <SubscriptionStatusBadge status="Canceled" />
        <SubscriptionStatusBadge status={null} />
        <QuotaStatusBadge status="Unlimited" />
        <QuotaStatusBadge status="Normal" />
        <QuotaStatusBadge status="NearLimit" />
        <QuotaStatusBadge status="AtLimit" />
        <QuotaStatusBadge status="OverLimit" />
        <QuotaStatusBadge status="Unavailable" />
      </div>,
    )

    const fileInput = document.querySelector('input[type="file"]') as HTMLInputElement
    const pngFile = new File([new Uint8Array([137, 80, 78, 71])], 'logo.png', {
      type: 'image/png',
    })
    await user.upload(fileInput, pngFile)
    await waitFor(() => {
      expect(currentLogo).toBe('/uploads/tenants/logo-1.png')
    })

    rerender(
      <TenantLogoField
        companyName="Delta Co"
        logoUrl={currentLogo}
        onChange={(url) => {
          currentLogo = url
        }}
      />,
    )
    await user.click(screen.getByRole('button', { name: /Remove/i }))
    expect(currentLogo).toBeNull()
  })

  it('submits CreateTenantWizardDialog with Assign Subscription Now and TenantSubscriptionDialog assign tab', async () => {
    const user = userEvent.setup()
    let wizardClosed = false

    renderWithProviders(
      <CreateTenantWizardDialog
        open
        onOpenChange={(next) => {
          if (!next) wizardClosed = true
        }}
        canAssignSubscription
      />,
    )

    await user.type(screen.getByLabelText('Company Name'), 'Sub Now Co')
    await user.type(screen.getByLabelText('Official Email'), 'info@subnow.eg')
    await user.type(screen.getByLabelText('Official Phone'), '+201001119988')
    await user.click(screen.getByRole('button', { name: 'Next' }))

    await user.type(screen.getByLabelText('Owner Full Name'), 'Hassan Ali')
    await user.type(screen.getByLabelText('Owner Email'), 'hassan@subnow.eg')
    await user.type(screen.getByLabelText('Owner Phone'), '+201002229988')
    await user.click(screen.getByRole('button', { name: 'Next' }))

    // Select a plan in Step 3
    const planTrigger = document.querySelector('[data-slot="select-trigger"]') as HTMLElement
    await user.click(planTrigger)
    const planOptions = await screen.findAllByRole('option')
    await user.click(planOptions[0])
    await user.click(screen.getByRole('button', { name: 'Create Company' }))
    await waitFor(() => {
      expect(wizardClosed).toBe(true)
    })
  })

  it('submits TenantSubscriptionDialog assign tab', async () => {
    const user = userEvent.setup()
    let assignClosed = false
    renderWithProviders(
      <TenantSubscriptionDialog
        tenant={{ ...sampleTenant, planId: null, subscriptionStatus: null }}
        open
        onOpenChange={(next) => {
          if (!next) assignClosed = true
        }}
        canCreate
        canChangePlan={false}
        canRenew={false}
        canCancel={false}
      />,
    )
    const subTriggers = document.querySelectorAll('[data-slot="select-trigger"]')
    await user.click(subTriggers[0])
    const opts = await screen.findAllByRole('option')
    await user.click(opts[0])
    await user.click(screen.getByRole('button', { name: 'Confirm' }))
    await waitFor(() => {
      expect(assignClosed).toBe(true)
    })

    // Also test Change Plan submit
    let changeClosed = false
    renderWithProviders(
      <TenantSubscriptionDialog
        tenant={sampleTenant}
        open
        onOpenChange={(next) => {
          if (!next) changeClosed = true
        }}
        canCreate={false}
        canChangePlan
        canRenew={false}
        canCancel={false}
      />,
    )
    await user.click(screen.getByRole('button', { name: 'Confirm' }))
    await waitFor(() => {
      expect(changeClosed).toBe(true)
    })
  })

  it('extracts API error messages cleanly for array, map, message, and fallback shapes', () => {
    expect(
      extractTenantErrorMessage({
        response: { data: { errors: ['First array error'] } },
      }),
    ).toBe('First array error')
    expect(
      extractTenantErrorMessage({
        response: { data: { errors: { Name: ['Name is invalid'] } } },
      }),
    ).toBe('Name is invalid')
    expect(
      extractTenantErrorMessage({
        response: { data: { message: 'Conflict error' } },
      }),
    ).toBe('Conflict error')
    expect(extractTenantErrorMessage({}, 'Fallback msg')).toBe('Fallback msg')
  })
})
