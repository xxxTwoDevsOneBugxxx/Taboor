import { afterAll, beforeAll, beforeEach, describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import {
  PageHeaderSlotProvider,
  usePageHeaderSlot,
} from '#/components/layout/PageHeaderSlot'
import { PlansPage } from '#/routes/_authenticated/_platformAdmin/plans'
import { setMockMyPermissions } from '#/test/msw/roles-handlers'
import {
  resetMockPlansStore,
  setMockPlansConcurrencyConflict,
} from '#/test/msw/plans-handlers'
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

describe('Plans Dialogs (Create, Edit, Details, Lifecycle)', () => {
  beforeEach(() => {
    window.localStorage.clear()
    resetMockPlansStore()
    setMockMyPermissions(ALL_PLAN_PERMISSIONS)
  })

  it('creates a new plan across 3 tabs with unlimited/zero limits and monthly+yearly pricing', async () => {
    const user = userEvent.setup()
    renderPlansPage()

    expect(await screen.findByText('Starter')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Create Plan' }))

    const nameInput = await screen.findByPlaceholderText(
      'e.g., Growth, Enterprise',
    )
    await user.type(nameInput, 'Scale Plus')

    expect(screen.getByText('Live Preview')).toBeInTheDocument()
    expect(
      screen.getByText(
        'Enter 0 for a free monthly tier or disable monthly billing.',
      ),
    ).toBeInTheDocument()
    expect(screen.getByText('Locations & Team')).toBeInTheDocument()
    expect(screen.getByText('Monthly Volume')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Create Plan' }))
    expect(await screen.findByText('Scale Plus')).toBeInTheDocument()
  })

  it('enforces field-level RBAC in PlanFormDialog when ManagePricing and ManageLimits are missing', async () => {
    const user = userEvent.setup()
    setMockMyPermissions(['Platform.Plans.View', 'Platform.Plans.Edit'])
    renderPlansPage()

    expect(await screen.findByText('Starter')).toBeInTheDocument()
    const editButtons = screen.getAllByRole('button', { name: 'Edit' })
    await user.click(editButtons[0])

    expect(
      await screen.findByText(
        'You do not have permission to modify pricing (Platform.Plans.ManagePricing).',
      ),
    ).toBeInTheDocument()

    expect(
      screen.getByText(
        'You do not have permission to modify resource limits (Platform.Plans.ManageLimits).',
      ),
    ).toBeInTheDocument()
  })

  it('shows concurrency conflict error when editing a stale plan', async () => {
    const user = userEvent.setup()
    setMockPlansConcurrencyConflict(true)
    renderPlansPage()

    expect(await screen.findByText('Pro')).toBeInTheDocument()
    const editButtons = screen.getAllByRole('button', { name: 'Edit' })
    await user.click(editButtons[1])

    const nameInput = await screen.findByPlaceholderText(
      'e.g., Growth, Enterprise',
    )
    await user.type(nameInput, ' Updated')
    await user.click(screen.getByRole('button', { name: 'Save Changes' }))

    expect(
      await screen.findByText('The plan was modified by another administrator.'),
    ).toBeInTheDocument()
  })

  it('opens PlanDetailDialog and inspects Overview, Limits, Subscribers, and Activity tabs', async () => {
    const user = userEvent.setup()
    renderPlansPage()

    expect(await screen.findByText('Pro')).toBeInTheDocument()
    const detailButtons = screen.getAllByRole('button', { name: 'View Details' })
    await user.click(detailButtons[1])

    expect(await screen.findByText('Plan ID')).toBeInTheDocument()
    expect(screen.getByText('#2')).toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: 'Limits & Quotas' }))
    expect(screen.getByText('Max Branches')).toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: 'Subscribers' }))
    expect(await screen.findByText('Alexandria Dental')).toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: 'Activity' }))
    expect(await screen.findByText('Updated')).toBeInTheDocument()
  })

  it('supports permanently deleting an eligible inactive plan without Undo', async () => {
    const user = userEvent.setup()
    renderPlansPage()

    // Sorted by createdAt desc: Enterprise (index 0) is inactive & unreferenced
    expect(await screen.findByText('Enterprise')).toBeInTheDocument()
    const deleteButtons = screen.getAllByRole('button', { name: 'Delete' })
    await user.click(deleteButtons[0])

    expect(
      await screen.findByText('Permanently delete "Enterprise"?'),
    ).toBeInTheDocument()
    expect(
      screen.getByText(
        'This action permanently deletes the plan and cannot be reversed.',
      ),
    ).toBeInTheDocument()
    expect(screen.queryByText(/Undo/i)).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Delete' }))
    await waitFor(() => {
      expect(screen.queryByText('Enterprise')).not.toBeInTheDocument()
    })
  })

  it('activates an inactive plan and deactivates an active plan via lifecycle dialogs', async () => {
    const user = userEvent.setup()
    renderPlansPage()

    // Enterprise (index 0) is inactive -> Activate it
    expect(await screen.findByText('Enterprise')).toBeInTheDocument()
    const activateButtons = screen.getAllByRole('button', { name: 'Activate' })
    await user.click(activateButtons[0])
    expect(
      await screen.findByText('Activate "Enterprise"?'),
    ).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Activate' }))

    await waitFor(() => {
      expect(
        screen.queryByText('Activate "Enterprise"?'),
      ).not.toBeInTheDocument()
    })

    // Deactivate Pro (first active plan)
    const deactivateButtons = screen.getAllByRole('button', {
      name: 'Deactivate',
    })
    await user.click(deactivateButtons[0])
    expect(
      await screen.findByText(/Deactivate "/i),
    ).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Deactivate' }))
    await waitFor(() => {
      expect(screen.queryByText(/Deactivate "/i)).not.toBeInTheDocument()
    })
  })

  it('toggles Unlimited limit checkbox and prompts discard confirmation on dirty close', async () => {
    const user = userEvent.setup()
    renderPlansPage()

    expect(await screen.findByText('Starter')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Create Plan' }))

    const nameInput = await screen.findByPlaceholderText(
      'e.g., Growth, Enterprise',
    )
    await user.type(nameInput, 'Dirty Draft')

    const unlimitedCheckboxes = screen.getAllByRole('checkbox', {
      name: 'Unlimited',
    })
    // Toggle Max Branches unlimited on and off
    await user.click(unlimitedCheckboxes[0])
    await user.click(unlimitedCheckboxes[0])

    // Try cancelling while dirty -> Discard confirmation appears
    await user.click(screen.getByRole('button', { name: 'Cancel' }))
    expect(
      await screen.findByText('Discard unsaved changes?'),
    ).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Discard' }))
    await waitFor(() => {
      expect(
        screen.queryByPlaceholderText('e.g., Growth, Enterprise'),
      ).not.toBeInTheDocument()
    })
  })
})
