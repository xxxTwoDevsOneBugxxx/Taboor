import { BanIcon, EyeIcon, KeyRoundIcon, PencilIcon, Trash2Icon, UsersIcon } from 'lucide-react'
import { describe, expect, it, vi } from 'vitest'
import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { ResponsiveRowActions } from '#/components/ui/responsive-row-actions'
import type { RowActionItem } from '#/components/ui/responsive-row-actions'
import { renderWithProviders } from '#/test/render-with-providers'

function buildSampleActions(overrides?: Partial<Record<string, () => void>>): RowActionItem[] {
  return [
    {
      id: 'view-details',
      label: 'View Details',
      icon: EyeIcon,
      priority: 1,
      onSelect: overrides?.view ?? vi.fn(),
    },
    {
      id: 'edit',
      label: 'Edit Role',
      icon: PencilIcon,
      priority: 2,
      onSelect: overrides?.edit ?? vi.fn(),
    },
    {
      id: 'manage-permissions',
      label: 'Manage Permissions',
      icon: KeyRoundIcon,
      priority: 3,
      onSelect: overrides?.perms ?? vi.fn(),
    },
    {
      id: 'assigned-users',
      label: 'View Assigned Users',
      icon: UsersIcon,
      priority: 4,
      onSelect: overrides?.users ?? vi.fn(),
    },
    {
      id: 'deactivate',
      label: 'Deactivate Role',
      icon: BanIcon,
      priority: 5,
      onSelect: overrides?.deactivate ?? vi.fn(),
    },
    {
      id: 'delete',
      label: 'Delete Role',
      icon: Trash2Icon,
      priority: 6,
      variant: 'destructive',
      disabled: true,
      disabledReason: 'Deactivate this role before deleting it.',
      onSelect: overrides?.delete ?? vi.fn(),
    },
    {
      id: 'hidden-action',
      label: 'Hidden Action',
      icon: EyeIcon,
      priority: 7,
      visible: false,
      onSelect: vi.fn(),
    },
  ]
}

describe('ResponsiveRowActions', () => {
  it('renders only dropdown in compact mode and executes actions', async () => {
    const user = userEvent.setup()
    const onView = vi.fn()
    renderWithProviders(
      <ResponsiveRowActions
        actions={buildSampleActions({ view: onView })}
        menuLabel="Open role actions"
        mode="compact"
      />,
    )

    expect(screen.queryByRole('button', { name: 'View Details' })).not.toBeInTheDocument()
    const menuTrigger = screen.getByRole('button', { name: 'Open role actions' })
    await user.click(menuTrigger)

    const menu = await screen.findByRole('menu')
    expect(within(menu).getByText('View Details')).toBeInTheDocument()
    expect(within(menu).getByText('Delete Role')).toBeInTheDocument()
    expect(within(menu).queryByText('Hidden Action')).not.toBeInTheDocument()

    await user.click(within(menu).getByText('View Details'))
    expect(onView).toHaveBeenCalledTimes(1)
  })

  it('renders top 3 priority actions inline and remaining in dropdown in intermediate mode without duplication', async () => {
    const user = userEvent.setup()
    renderWithProviders(
      <ResponsiveRowActions
        actions={buildSampleActions()}
        menuLabel="Open role actions"
        mode="intermediate"
      />,
    )

    expect(screen.getByRole('button', { name: 'View Details' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Edit Role' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Manage Permissions' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'View Assigned Users' })).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Open role actions' }))
    const menu = await screen.findByRole('menu')
    expect(within(menu).getByText('View Assigned Users')).toBeInTheDocument()
    expect(within(menu).getByText('Deactivate Role')).toBeInTheDocument()
    expect(within(menu).getByText('Delete Role')).toBeInTheDocument()
    // Inline items must not be duplicated inside dropdown
    expect(within(menu).queryByText('Edit Role')).not.toBeInTheDocument()
  })

  it('hides dropdown in intermediate mode when 3 or fewer actions are visible', () => {
    const actions = buildSampleActions().slice(0, 2)
    renderWithProviders(
      <ResponsiveRowActions
        actions={actions}
        menuLabel="Open role actions"
        mode="intermediate"
      />,
    )

    expect(screen.getByRole('button', { name: 'View Details' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Edit Role' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Open role actions' })).not.toBeInTheDocument()
  })

  it('renders all visible actions inline in expanded mode and blocks disabled callbacks', async () => {
    const user = userEvent.setup()
    const onDelete = vi.fn()
    renderWithProviders(
      <ResponsiveRowActions
        actions={buildSampleActions({ delete: onDelete })}
        menuLabel="Open role actions"
        mode="expanded"
      />,
    )

    expect(screen.queryByRole('button', { name: 'Open role actions' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'View Details' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Deactivate Role' })).toBeInTheDocument()

    const deleteBtn = screen.getByRole('button', { name: 'Delete Role' })
    expect(deleteBtn).toBeDisabled()
    await user.click(deleteBtn)
    expect(onDelete).not.toHaveBeenCalled()
  })
})
