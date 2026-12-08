import { afterAll, beforeAll, beforeEach, describe, expect, it } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import {
  PageHeaderSlotProvider,
  usePageHeaderSlot,
} from '#/components/layout/PageHeaderSlot'
import { PlansPage } from '#/routes/_authenticated/_platformAdmin/plans'
import i18n from '#/lib/i18n'
import { setMockMyPermissions } from '#/test/msw/roles-handlers'
import { resetMockPlansStore } from '#/test/msw/plans-handlers'
import { renderWithProviders } from '#/test/render-with-providers'

function TestPlansShell() {
  const { register } = usePageHeaderSlot()
  return (
    <div>
      <div ref={register} />
      <PlansPage />
    </div>
  )
}

function renderPlansPage() {
  return renderWithProviders(
    <PageHeaderSlotProvider>
      <TestPlansShell />
    </PageHeaderSlotProvider>,
  )
}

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

const ALL_PLAN_PERMISSIONS = [
  'Platform.Plans.View',
  'Platform.Plans.Create',
  'Platform.Plans.Edit',
  'Platform.Plans.Activate',
  'Platform.Plans.Deactivate',
  'Platform.Plans.Delete',
  'Platform.Plans.ViewSubscribers',
  'Platform.Plans.ViewActivity',
  'Platform.Plans.ManagePricing',
  'Platform.Plans.ManageLimits',
]

describe('PlansPage', () => {
  beforeEach(() => {
    window.localStorage.clear()
    resetMockPlansStore()
    setMockMyPermissions(ALL_PLAN_PERMISSIONS)
  })

  it('renders summary cards, searches plans, filters by status via summary cards, and resets filters', async () => {
    const user = userEvent.setup()
    renderPlansPage()

    expect(await screen.findByText('Starter')).toBeInTheDocument()
    expect(screen.getByText('Pro')).toBeInTheDocument()
    expect(screen.getByText('Enterprise')).toBeInTheDocument()

    expect(screen.getByText('Total Plans')).toBeInTheDocument()
    expect(screen.getByText('Active Subscribers')).toBeInTheDocument()

    await user.click(screen.getByText('Inactive Plans'))
    await waitFor(() => {
      expect(screen.getByText('Enterprise')).toBeInTheDocument()
      expect(screen.queryByText('Starter')).not.toBeInTheDocument()
    })

    await user.click(screen.getByRole('button', { name: 'All' }))
    expect(await screen.findByText('Starter')).toBeInTheDocument()

    const searchInput = screen.getByPlaceholderText(
      'Search plans by name or description...',
    )
    expect(searchInput).toHaveAttribute('type', 'text')
    await user.type(searchInput, 'Pro')
    await waitFor(() => {
      expect(screen.getByText('Pro')).toBeInTheDocument()
      expect(screen.queryByText('Starter')).not.toBeInTheDocument()
    })

    await user.click(screen.getByRole('button', { name: 'Clear search' }))
    expect(searchInput).toHaveValue('')
    expect(await screen.findByText('Starter')).toBeInTheDocument()
  })

  it('toggles between Grid and Table views and persists view mode in localStorage', async () => {
    const user = userEvent.setup()
    renderPlansPage()

    expect(await screen.findByText('Starter')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Table' }))
    expect(window.localStorage.getItem('taboor.plans.viewMode')).toBe('table')

    const table = await screen.findByRole('table')
    expect(within(table).getByText('Pro')).toBeInTheDocument()
    expect(within(table).getByText('Monthly Price')).toBeInTheDocument()
    expect(within(table).getByText('Yearly Price')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Grid' }))
    expect(window.localStorage.getItem('taboor.plans.viewMode')).toBe('grid')
  })

  it('sorts table columns and filters by billing cycle', async () => {
    const user = userEvent.setup()
    renderPlansPage()

    expect(await screen.findByText('Starter')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Table' }))

    const table = await screen.findByRole('table')
    await user.click(within(table).getByRole('button', { name: /Plan/i }))
    await user.click(within(table).getByRole('button', { name: /Monthly Price/i }))

    const billingSelect = screen.getByLabelText('Billing')
    await user.click(billingSelect)
    await user.click(await screen.findByRole('option', { name: 'Monthly & Yearly' }))

    await waitFor(() => {
      const currentTable = screen.getByRole('table')
      expect(within(currentTable).getByText('Pro')).toBeInTheDocument()
      expect(
        within(currentTable).queryByText('Enterprise'),
      ).not.toBeInTheDocument()
    })
  })

  it('hides subscriber statistics and create button when permissions are restricted', async () => {
    setMockMyPermissions(['Platform.Plans.View'])
    renderPlansPage()

    expect(await screen.findByText('Starter')).toBeInTheDocument()
    expect(screen.queryByText('Active Subscribers')).not.toBeInTheDocument()
    expect(
      screen.queryByRole('button', { name: 'Create Plan' }),
    ).not.toBeInTheDocument()
  })

  it('shows unauthorized view when Platform.Plans.View is missing', async () => {
    setMockMyPermissions([])
    renderPlansPage()

    expect(await screen.findByText('Access Restricted')).toBeInTheDocument()
  })

  it('renders localized Arabic UI when language switches to ar', async () => {
    await i18n.changeLanguage('ar')
    renderPlansPage()

    expect(await screen.findByText('باقات الاشتراك')).toBeInTheDocument()
    expect(await screen.findByText('إجمالي الباقات')).toBeInTheDocument()

    const user = userEvent.setup()
    const arSearchInput = screen.getByPlaceholderText(
      'ابحث عن باقة بالاسم أو الوصف...',
    )
    expect(arSearchInput).toHaveAttribute('type', 'text')
    await user.type(arSearchInput, 'Pro')
    await user.click(screen.getByRole('button', { name: 'مسح البحث' }))
    expect(arSearchInput).toHaveValue('')
  })
})
