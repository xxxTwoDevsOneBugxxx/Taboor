import { beforeEach, describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { PageHeaderSlotProvider, usePageHeaderSlot } from '#/components/layout/PageHeaderSlot'
import i18n from '#/lib/i18n'
import { SubscriptionsPage } from '#/routes/_authenticated/_platformAdmin/subscriptions'
import { rolesServer, setMockMyPermissions } from '#/test/msw/roles-handlers'
import { subscriptionsHandlers } from '#/test/msw/subscriptions-handlers'
import { renderWithProviders } from '#/test/render-with-providers'

const ALL_SUBSCRIPTION_PERMISSIONS = [
  'Platform.Subscriptions.View',
  'Platform.Subscriptions.Create',
  'Platform.Subscriptions.Renew',
  'Platform.Subscriptions.ChangePlan',
  'Platform.Subscriptions.Cancel',
  'Platform.Subscriptions.UndoCancellation',
  'Platform.Subscriptions.ExtendTrial',
  'Platform.Subscriptions.ConvertTrial',
  'Platform.Subscriptions.ViewHistory',
  'Platform.Subscriptions.ViewActivity',
  'Platform.Subscriptions.ViewUsage',
]

function TestSubscriptionsShell() {
  const { register } = usePageHeaderSlot()
  return (
    <div>
      <div ref={register} />
      <SubscriptionsPage />
    </div>
  )
}

describe('SubscriptionsPage', () => {
  beforeEach(async () => {
    rolesServer.use(...subscriptionsHandlers)
    setMockMyPermissions(ALL_SUBSCRIPTION_PERMISSIONS)
    await i18n.changeLanguage('en')
  })

  it('renders summary cards, table rows, and supports summary-card filtering and search', { timeout: 15000 }, async () => {
    const user = userEvent.setup()
    renderWithProviders(
      <PageHeaderSlotProvider>
        <TestSubscriptionsShell />
      </PageHeaderSlotProvider>,
    )

    expect(await screen.findByText('Cairo Care Clinic')).toBeInTheDocument()
    expect(screen.getByText('Nile Salon')).toBeInTheDocument()
    expect(screen.getByText('Total Subscriptions')).toBeInTheDocument()

    // Click Trialing summary card -> filters list to Trialing only
    await user.click(screen.getByRole('button', { name: /Trialing/i }))
    await waitFor(() => {
      expect(screen.queryByText('Cairo Care Clinic')).not.toBeInTheDocument()
    })
    expect(screen.getByText('Nile Salon')).toBeInTheDocument()

    // Click Expiring Soon, Expired, Canceled, Active summary cards
    await user.click(screen.getByRole('button', { name: /Expiring Soon/i }))
    await user.click(screen.getByRole('button', { name: /Expired/i }))
    await user.click(screen.getByRole('button', { name: /Canceled/i }))
    await user.click(screen.getByRole('button', { name: /^Active/i }))

    // Reset via Total Subscriptions card
    await user.click(screen.getByRole('button', { name: /Total Subscriptions/i }))
    expect(await screen.findByText('Cairo Care Clinic')).toBeInTheDocument()

    // Search filters by company name, then clear search
    const searchInput = screen.getByPlaceholderText(/Search by company name/i)
    await user.type(searchInput, 'Cairo')
    await waitFor(() => {
      expect(screen.queryByText('Nile Salon')).not.toBeInTheDocument()
    })
    await user.click(screen.getByRole('button', { name: /Clear search/i }))
    expect(await screen.findByText('Nile Salon')).toBeInTheDocument()

    // Open Filters popover, test Expiration custom range & Reset button
    await user.click(screen.getByRole('button', { name: /Filters/i }))
    expect((await screen.findAllByText('Auto-Renew')).length).toBeGreaterThan(1)
    const expTrigger = screen.getByText('Any time')
    await user.click(expTrigger)
    await user.click(await screen.findByRole('option', { name: 'Custom range' }))
    expect(screen.getByText('From')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Reset' }))

    // Change Sort & Billing Cycle inline selects
    await user.click(screen.getByText('Newest first'))
    await user.click(await screen.findByRole('option', { name: 'Company (A–Z)' }))
    await user.click(screen.getByText('All cycles'))
    await user.click(await screen.findByRole('option', { name: 'Monthly' }))

    // Open New Subscription dialog & cancel
    await user.click(screen.getByRole('button', { name: /New Subscription/i }))
    expect(await screen.findByText('Assign Subscription')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Cancel' }))

    // Open row Actions menu -> Undo Cancellation, then View Details
    const actionMenus = await screen.findAllByRole('button', { name: /Actions/i })
    await user.click(actionMenus[0])
    await user.click(await screen.findByRole('menuitem', { name: /Undo Cancellation/i }))
    expect(await screen.findByText('Undo Scheduled Cancellation')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Cancel' }))

    const actionMenus2 = await screen.findAllByRole('button', { name: /Actions/i })
    await user.click(actionMenus2[0])
    await user.click(await screen.findByRole('menuitem', { name: /Renew/i }))
    expect(await screen.findByText('Renew Subscription')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Cancel' }))

    const actionMenus3 = await screen.findAllByRole('button', { name: /Actions/i })
    await user.click(actionMenus3[0])
    await user.click(await screen.findByRole('menuitem', { name: /Change Plan/i }))
    expect(await screen.findByText('Change Subscription Plan')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Cancel' }))

    const actionMenus4 = await screen.findAllByRole('button', { name: /Actions/i })
    await user.click(actionMenus4[1])
    await user.click(await screen.findByRole('menuitem', { name: /Extend Trial/i }))
    expect(await screen.findByText('Extend Free Trial')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Cancel' }))

    const actionMenus5 = await screen.findAllByRole('button', { name: /Actions/i })
    await user.click(actionMenus5[1])
    await user.click(await screen.findByRole('menuitem', { name: /Convert Trial/i }))
    expect(await screen.findByText('Convert Trial to Active Subscription')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Cancel' }))

    const actionMenus6 = await screen.findAllByRole('button', { name: /Actions/i })
    await user.click(actionMenus6[1])
    await user.click(await screen.findByRole('menuitem', { name: /Schedule Cancellation/i }))
    expect(await screen.findByText('Schedule Subscription Cancellation')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Cancel' }))

    const actionMenus7 = await screen.findAllByRole('button', { name: /Actions/i })
    await user.click(actionMenus7[0])
    const viewItem = await screen.findByRole('menuitem', { name: /View Details/i })
    await user.click(viewItem)
    expect(await screen.findByText('Scheduled End-of-Period Cancellation')).toBeInTheDocument()
  })

  it('shows unauthorized state when Platform.Subscriptions.View is missing', async () => {
    setMockMyPermissions([])
    renderWithProviders(
      <PageHeaderSlotProvider>
        <TestSubscriptionsShell />
      </PageHeaderSlotProvider>,
    )

    expect(
      await screen.findByText('You do not have permission to view subscriptions.'),
    ).toBeInTheDocument()
  })

  it('supports Arabic RTL rendering cleanly', async () => {
    await i18n.changeLanguage('ar')
    renderWithProviders(
      <PageHeaderSlotProvider>
        <TestSubscriptionsShell />
      </PageHeaderSlotProvider>,
    )

    expect(await screen.findByText('إدارة الاشتراكات')).toBeInTheDocument()
    expect(await screen.findByText('إجمالي الاشتراكات')).toBeInTheDocument()
    expect(await screen.findByText('Cairo Care Clinic')).toBeInTheDocument()
  })
})
