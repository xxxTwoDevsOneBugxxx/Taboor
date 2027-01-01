import { beforeEach, describe, expect, it } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import i18n from '#/lib/i18n'
import { rolesServer, setMockMyPermissions } from '#/test/msw/roles-handlers'
import {
  sampleSubscriptions,
  subscriptionsHandlers,
} from '#/test/msw/subscriptions-handlers'
import { renderWithProviders } from '#/test/render-with-providers'
import { SubscriptionDetailDialog } from '../components/SubscriptionDetailDialog'
import { CreateSubscriptionDialog } from '../components/dialogs/CreateSubscriptionDialog'
import { RenewSubscriptionDialog } from '../components/dialogs/RenewSubscriptionDialog'
import { ExtendTrialDialog } from '../components/dialogs/ExtendTrialDialog'
import { ConvertTrialDialog } from '../components/dialogs/ConvertTrialDialog'
import { CancelSubscriptionDialog } from '../components/dialogs/CancelSubscriptionDialog'
import { UndoCancellationDialog } from '../components/dialogs/UndoCancellationDialog'
import { ChangeSubscriptionPlanDialog } from '../components/dialogs/ChangeSubscriptionPlanDialog'
import type { SubscriptionActionTarget } from '../components/dialogs/SubscriptionActionTarget'

const activeTarget: SubscriptionActionTarget = {
  ...sampleSubscriptions[0],
}

const trialTarget: SubscriptionActionTarget = {
  ...sampleSubscriptions[1],
}

describe('Subscription Dialogs', () => {
  beforeEach(async () => {
    rolesServer.use(...subscriptionsHandlers)
    setMockMyPermissions([
      'Platform.Subscriptions.View',
      'Platform.Subscriptions.ViewUsage',
      'Platform.Subscriptions.ViewHistory',
      'Platform.Subscriptions.ViewActivity',
    ])
    await i18n.changeLanguage('en')
  })

  it('renders SubscriptionDetailDialog across all 4 tabs', async () => {
    const user = userEvent.setup()
    renderWithProviders(
      <SubscriptionDetailDialog
        subscriptionId={activeTarget.id}
        open
        onOpenChange={() => {}}
        canViewUsage
        canViewHistory
        canViewActivity
      />,
    )

    expect((await screen.findAllByText('Cairo Care Clinic')).length).toBeGreaterThan(0)
    expect(screen.getByText('Scheduled End-of-Period Cancellation')).toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: 'Limits & Usage' }))
    expect(await screen.findByText(/2 of 5 used/i)).toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: 'Terms History' }))
    expect(await screen.findByText('Cancellation Scheduled')).toBeInTheDocument()

    await user.click(screen.getByRole('tab', { name: 'Activity' }))
    expect(await screen.findByText('Scheduled subscription cancellation')).toBeInTheDocument()
  })

  it('submits CreateSubscriptionDialog, ConvertTrialDialog, RenewSubscriptionDialog, ExtendTrialDialog, CancelSubscriptionDialog, and UndoCancellationDialog', async () => {
    const user = userEvent.setup()

    let createClosed = false
    renderWithProviders(
      <CreateSubscriptionDialog
        open
        onOpenChange={(next) => {
          if (!next) createClosed = true
        }}
        initialTenantId={activeTarget.tenantId}
        initialTenantName={activeTarget.tenantName}
      />,
    )
    expect(await screen.findByText('Assign Subscription')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Free Trial' }))
    await user.click(screen.getByRole('button', { name: 'Custom' }))
    const customDays = screen.getByLabelText(/Custom Trial Days/i)
    await user.clear(customDays)
    await user.type(customDays, '21')
    await user.click(screen.getByRole('button', { name: 'Standard Active' }))
    const createCombos = screen.getAllByRole('combobox')
    await user.click(createCombos[0])
    await user.click(await screen.findByRole('option', { name: 'Starter' }))
    await user.click(screen.getByRole('button', { name: 'Create Subscription' }))
    await waitFor(() => expect(createClosed).toBe(true))

    let convertClosed = false
    renderWithProviders(
      <ConvertTrialDialog
        subscription={trialTarget}
        open
        onOpenChange={(next) => {
          if (!next) convertClosed = true
        }}
      />,
    )
    expect(await screen.findByText('Convert Trial to Active Subscription')).toBeInTheDocument()
    await user.click(screen.getByRole('checkbox'))
    await waitFor(() =>
      expect(screen.getByRole('button', { name: 'Convert to Active' })).not.toBeDisabled(),
    )
    await user.click(screen.getByRole('button', { name: 'Convert to Active' }))
    await waitFor(() => expect(convertClosed).toBe(true))

    let closed = false
    renderWithProviders(
      <RenewSubscriptionDialog
        subscription={activeTarget}
        open
        onOpenChange={(next) => {
          if (!next) closed = true
        }}
      />,
    )
    await user.click(screen.getByText('Keep Existing Terms'))
    await user.click(await screen.findByRole('option', { name: 'Apply Current Plan Terms' }))
    await user.type(screen.getByLabelText(/External Payment/i), 'INV-100')
    await user.click(screen.getByRole('button', { name: 'Confirm Renewal' }))
    await waitFor(() => expect(closed).toBe(true))

    let extendClosed = false
    renderWithProviders(
      <ExtendTrialDialog
        subscription={trialTarget}
        open
        onOpenChange={(next) => {
          if (!next) extendClosed = true
        }}
      />,
    )
    await user.click(screen.getByRole('button', { name: '+14 days' }))
    await user.click(screen.getByRole('button', { name: 'Custom' }))
    const customExt = screen.getByLabelText(/Additional Days/i)
    await user.clear(customExt)
    await user.type(customExt, '10')
    await user.type(screen.getByLabelText(/Reason/i), 'Customer requested extra week')
    await user.click(screen.getByRole('button', { name: 'Extend Trial' }))
    await waitFor(() => expect(extendClosed).toBe(true))

    let cancelClosed = false
    renderWithProviders(
      <CancelSubscriptionDialog
        subscription={trialTarget}
        open
        onOpenChange={(next) => {
          if (!next) cancelClosed = true
        }}
      />,
    )
    await user.type(screen.getByLabelText(/Cancellation Reason/i), 'End of pilot')
    await user.click(screen.getByRole('button', { name: 'Schedule Cancellation' }))
    await waitFor(() => expect(cancelClosed).toBe(true))

    let undoClosed = false
    renderWithProviders(
      <UndoCancellationDialog
        subscription={activeTarget}
        open
        onOpenChange={(next) => {
          if (!next) undoClosed = true
        }}
      />,
    )
    await user.click(screen.getByRole('button', { name: 'Undo Cancellation' }))
    await waitFor(() => expect(undoClosed).toBe(true))
  })

  it('displays downgrade violations and disables confirmation in ChangeSubscriptionPlanDialog', async () => {
    const user = userEvent.setup()
    renderWithProviders(
      <ChangeSubscriptionPlanDialog
        subscription={activeTarget}
        open
        onOpenChange={() => {}}
      />,
    )

    expect(await screen.findByText('Change Subscription Plan')).toBeInTheDocument()
    const comboboxes = await screen.findAllByRole('combobox')
    await user.click(comboboxes[0])
    const starterOption = await screen.findByRole('option', { name: 'Starter' })
    await user.click(starterOption)

    expect(
      await screen.findByText('Downgrade Blocked — Usage Exceeds Target Limits'),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: 'Confirm Plan Change' }),
    ).toBeDisabled()
  })
})
