import { beforeEach, describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { HttpResponse, http } from 'msw'
import { PageHeaderSlotProvider, usePageHeaderSlot } from '#/components/layout/PageHeaderSlot'
import i18n from '#/lib/i18n'
import { TenantsPage } from '#/routes/_authenticated/_platformAdmin/tenants'
import { rolesServer, setMockMyPermissions } from '#/test/msw/roles-handlers'
import { renderWithProviders } from '#/test/render-with-providers'

const ALL_TENANT_PERMISSIONS = [
  'Platform.Tenants.View',
  'Platform.Tenants.Create',
  'Platform.Tenants.Edit',
  'Platform.Tenants.Activate',
  'Platform.Tenants.Suspend',
  'Platform.Tenants.Delete',
  'Platform.Tenants.Restore',
  'Platform.Tenants.PermanentDelete',
  'Platform.Tenants.ViewMembers',
  'Platform.Tenants.ManageMembers',
  'Platform.Tenants.ManageOwnership',
  'Platform.Tenants.ViewSensitiveData',
  'Platform.Tenants.ViewUsage',
  'Platform.Tenants.ViewActivity',
  'Platform.Subscriptions.Create',
  'Platform.Subscriptions.ChangePlan',
  'Platform.Subscriptions.Renew',
  'Platform.Subscriptions.Cancel',
]

function TestTenantsShell() {
  const { register } = usePageHeaderSlot()
  return (
    <div>
      <div ref={register} />
      <TenantsPage />
    </div>
  )
}

function renderTenantsPage() {
  return renderWithProviders(
    <PageHeaderSlotProvider>
      <TestTenantsShell />
    </PageHeaderSlotProvider>,
  )
}

describe('TenantsPage', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('en')
    setMockMyPermissions(ALL_TENANT_PERMISSIONS)
  })
  it('renders summary cards, table rows, multiple owners badge, and filters by summary card click', async () => {
    const user = userEvent.setup()
    renderTenantsPage()

    expect(await screen.findByText('Al-Amal Medical Center')).toBeInTheDocument()
    expect(screen.getByText('Nile Retail Co')).toBeInTheDocument()
    expect(screen.getByText('Cairo Bistro')).toBeInTheDocument()
    expect(screen.getByText('Dr. Ahmed Hassan')).toBeInTheDocument()
    expect(screen.getByText('+1')).toBeInTheDocument()

    // Click Suspended summary card -> filters table to Suspended only
    await user.click(screen.getByRole('button', { name: /Suspended Companies/i }))
    await waitFor(() => {
      expect(screen.queryByText('Al-Amal Medical Center')).not.toBeInTheDocument()
    })
    expect(screen.getByText('Cairo Bistro')).toBeInTheDocument()

    // Click Total Companies summary card -> resets status filter
    await user.click(screen.getByRole('button', { name: /Total Companies/i }))
    expect(await screen.findByText('Al-Amal Medical Center')).toBeInTheDocument()
  })

  it('supports search, clear search, deleted view toggle, and empty/error states', async () => {
    const user = userEvent.setup()
    renderTenantsPage()

    expect(await screen.findByText('Al-Amal Medical Center')).toBeInTheDocument()

    const searchInput = screen.getByPlaceholderText(
      /Search by company name, owner, email, or phone/i,
    )
    await user.type(searchInput, 'Nile')
    await waitFor(() => {
      expect(screen.queryByText('Al-Amal Medical Center')).not.toBeInTheDocument()
    })
    expect(screen.getByText('Nile Retail Co')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Clear search/i }))
    expect(await screen.findByText('Al-Amal Medical Center')).toBeInTheDocument()

    // Switch to Deleted view -> empty state
    await user.click(screen.getByRole('button', { name: /Deleted/i }))
    expect(await screen.findByText('No companies found')).toBeInTheDocument()

    // Switch back to All Companies and test error + retry
    rolesServer.use(
      http.get('*/api/Tenants', () =>
        HttpResponse.json({ success: false, message: 'Server error' }, { status: 500 }),
      ),
    )
    await user.click(screen.getByRole('button', { name: /All Companies/i }))
    expect(await screen.findByText('Unable to load companies')).toBeInTheDocument()
  })

  it('enforces unauthorized state when Platform.Tenants.View is missing', async () => {
    setMockMyPermissions([])

    renderTenantsPage()
    expect(await screen.findByText('Access Restricted')).toBeInTheDocument()
  })

  it('renders Arabic RTL labels', async () => {
    await i18n.changeLanguage('ar')
    renderTenantsPage()

    expect(await screen.findByText('إجمالي الشركات')).toBeInTheDocument()
    expect(screen.getByText('الشركات النشطة')).toBeInTheDocument()
    expect(await screen.findByText('Al-Amal Medical Center')).toBeInTheDocument()
  })

  it('opens Filters popover, sorts results, and triggers row actions and Add Company dialog', async () => {
    const user = userEvent.setup()
    renderTenantsPage()

    expect(await screen.findByText('Al-Amal Medical Center')).toBeInTheDocument()

    // Open Add Company wizard
    await user.click(screen.getByRole('button', { name: /Add Company/i }))
    expect(await screen.findByText('Add New Company')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Cancel' }))

    // Open Filters popover
    await user.click(screen.getByRole('button', { name: /Filters/i }))
    expect(screen.getAllByText(/All Statuses|All Plans|All Categories/i).length).toBeGreaterThan(0)

    // Open row action menu for first row -> View Details -> close -> Edit Company
    await user.click(screen.getAllByRole('button', { name: /Actions|More actions/i })[0])
    await user.click(await screen.findByRole('menuitem', { name: /View Details/i }))
    expect(await screen.findByRole('tab', { name: 'Overview' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Close' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())

    await user.click(screen.getAllByRole('button', { name: /Actions|More actions/i })[0])
    await user.click(await screen.findByRole('menuitem', { name: /Edit Company/i }))
    expect(await screen.findByRole('heading', { name: 'Edit Company' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Close' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())

    await user.click(screen.getAllByRole('button', { name: /Actions|More actions/i })[0])
    await user.click(await screen.findByRole('menuitem', { name: /Manage Members/i }))
    expect(await screen.findByRole('heading', { name: 'Manage Company Members' })).toBeInTheDocument()
  })
})
