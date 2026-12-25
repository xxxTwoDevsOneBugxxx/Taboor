import { beforeEach, describe, expect, it, vi } from 'vitest'
import type * as ReactRouterModule from '@tanstack/react-router'
import { cleanup, render, screen } from '@testing-library/react'
import { I18nextProvider } from 'react-i18next'
import i18n from '#/lib/i18n'
import {
  DashboardActionsCard,
  sanitizeActionFilterParams,
} from '../components/DashboardActionsCard'
import { DashboardActivityCard } from '../components/DashboardActivityCard'
import { DashboardHealthCard } from '../components/DashboardHealthCard'
import { validateBillingPaymentsSearch } from '#/routes/_authenticated/_platformAdmin/billing/payments'
import {
  validateBillingDisputesSearch,
  validateBillingInvoicesSearch,
  validateBillingJobsSearch,
  validateBillingReconciliationSearch,
  validateBillingRefundsSearch,
} from '#/feature/billing/utils/billing-route-search'
import { validateSupportTicketsSearch } from '#/routes/_authenticated/_platformAdmin/support-tickets/index'
import { DashboardTrendsSection } from '../components/DashboardTrendsSection'

vi.mock('@tanstack/react-router', async () => {
  const actual = await vi.importActual<typeof ReactRouterModule>(
    '@tanstack/react-router',
  )
  return {
    ...actual,
    Link: ({
      children,
      to,
      ...rest
    }: {
      children: React.ReactNode
      to?: string
      className?: string
    }) => (
      <a href={to ?? '#'} {...rest}>
        {children}
      </a>
    ),
  }
})

function wrap(ui: React.ReactElement) {
  return render(<I18nextProvider i18n={i18n}>{ui}</I18nextProvider>)
}

describe('Step 05 Operational Widgets', () => {
  beforeEach(async () => {
    cleanup()
    await i18n.changeLanguage('en')
  })

  it('DashboardActionsCard renders assigned/platform actions with links and Stale audit notice', () => {
    wrap(
      <DashboardActionsCard
        isLoading={false}
        isError={false}
        actions={{
          generatedAtUtc: '2026-12-31T18:00:00Z',
          environment: 'Test',
          currency: 'EGP',
          isTestPreview: true,
          assignedToMe: {
            state: 'Available',
            data: [
              {
                id: 'support-assigned-urgent',
                priority: 'High',
                category: 'Support',
                count: 3,
                labelKey: 'dashboard.actions.urgentAssignedTickets',
                targetRoute: '/support-tickets',
              },
            ],
          },
          platformWide: {
            state: 'Stale',
            reasonCode: 'AUDIT_PERSISTENCE_FAILED',
            data: [
              {
                id: 'support-unassigned-tickets',
                priority: 'High',
                category: 'Support',
                count: 7,
                labelKey: 'dashboard.actions.unassignedTickets',
                targetRoute: '/support-tickets',
              },
            ],
          },
        }}
      />,
    )

    expect(screen.getByText('Urgent tickets assigned to you')).toBeInTheDocument()
    expect(screen.getByText('Unassigned support tickets')).toBeInTheDocument()
    expect(screen.getByText('Stale')).toBeInTheDocument()
    expect(
      screen.getByText('Test Preview audit failed. Financial data withheld.'),
    ).toBeInTheDocument()
    const links = screen.getAllByRole('link')
    expect(links[0]).toHaveAttribute('href', '/support-tickets')
  })

  it('DashboardTrendsSection renders Unavailable without zero for disabled Live collections', () => {
    wrap(
      <DashboardTrendsSection
        isLoading={false}
        isError={false}
        trends={{
          generatedAtUtc: '2026-12-31T18:00:00Z',
          period: 'Last7Days',
          environment: 'Live',
          currency: 'EGP',
          isTestPreview: false,
          dateRange: {
            preset: 'Last7Days',
            startDate: '2026-12-25',
            endDate: '2026-12-31',
            fromUtc: '2026-12-24T22:00:00Z',
            toUtc: '2026-12-31T22:00:00Z',
            timeZoneId: 'Africa/Cairo',
          },
          tenantGrowth: {
            state: 'Available',
            data: {
              key: 'tenantGrowth',
              title: 'Tenant Growth',
              chartType: 'line',
              points: [
                { key: '2026-12-30', label: '12/30', value: 2 },
                { key: '2026-12-31', label: '12/31', value: 4 },
              ],
            },
          },
          collectionsTrend: {
            state: 'Unavailable',
            data: null,
            reasonCode: 'LIVE_MODE_DISABLED',
          },
          subscriptionDistribution: null,
        }}
      />,
    )

    expect(screen.getByTestId('trend-tenant-growth')).toBeInTheDocument()
    const collections = screen.getByTestId('trend-collections')
    expect(collections).toHaveAttribute('data-state', 'Unavailable')
    expect(collections).toHaveTextContent('Live payment gateway is disabled.')
    expect(
      screen.queryByTestId('trend-subscription-distribution'),
    ).not.toBeInTheDocument()
  })

  it('DashboardActivityCard hides when FORBIDDEN and renders EnvironmentScope badges', () => {
    const { container } = wrap(
      <DashboardActivityCard
        isLoading={false}
        isError={false}
        activity={{
          generatedAtUtc: '2026-12-31T18:00:00Z',
          environment: 'Test',
          items: {
            state: 'Unavailable',
            data: null,
            reasonCode: 'FORBIDDEN',
          },
        }}
      />,
    )
    expect(container.firstChild).toBeNull()

    wrap(
      <DashboardActivityCard
        isLoading={false}
        isError={false}
        activity={{
          generatedAtUtc: '2026-12-31T18:00:00Z',
          environment: 'Test',
          items: {
            state: 'Available',
            data: [
              {
                id: 'evt-1',
                eventKey: 'billing.invoice_issued',
                actionKey: 'create',
                moduleKey: 'billing',
                title: 'Invoice issued',
                actorName: 'Admin',
                resourceName: 'TEST-INV-001',
                outcome: 'Success',
                createdAtUtc: '2026-12-31T17:00:00Z',
                environmentScope: 'Test',
              },
              {
                id: 'evt-2',
                eventKey: 'tenants.created',
                actionKey: 'create',
                moduleKey: 'tenants',
                title: 'Tenant created',
                actorName: null,
                resourceName: 'Clinic A',
                outcome: 'Success',
                createdAtUtc: '2026-12-31T16:00:00Z',
                environmentScope: 'Global',
              },
            ],
          },
        }}
      />,
    )

    expect(screen.getByText('Invoice issued')).toBeInTheDocument()
    expect(screen.getByText('Test')).toBeInTheDocument()
    expect(screen.getByText('Global')).toBeInTheDocument()
    expect(screen.getByText(/System/)).toBeInTheDocument()
  })

  it('DashboardHealthCard hides when FORBIDDEN and treats Unknown as warning', async () => {
    const { container } = wrap(
      <DashboardHealthCard
        isLoading={false}
        isError={false}
        health={{
          generatedAtUtc: '2026-12-31T18:00:00Z',
          hasWarnings: false,
          overallState: 'Unavailable',
          components: {
            state: 'Unavailable',
            data: null,
            reasonCode: 'FORBIDDEN',
          },
        }}
      />,
    )
    expect(container.firstChild).toBeNull()

    await i18n.changeLanguage('ar')
    wrap(
      <DashboardHealthCard
        isLoading={false}
        isError={false}
        health={{
          generatedAtUtc: '2026-12-31T18:00:00Z',
          hasWarnings: true,
          overallState: 'Healthy',
          components: {
            state: 'Available',
            data: [
              {
                key: 'signalr',
                name: 'SignalR',
                status: 'Unknown',
                summary: 'Single instance',
                latencyMs: null,
                checkedAtUtc: '2026-12-31T18:00:00Z',
              },
            ],
          },
        }}
      />,
    )

    expect(screen.getByText('سلامة التشغيل')).toBeInTheDocument()
    expect(screen.getByText('تم رصد تحذيرات')).toBeInTheDocument()
    expect(screen.getByText('غير معروف')).toBeInTheDocument()
  })

  it('A-03: DashboardActionsCard renders localized partial-data warning in EN and AR', async () => {
    wrap(
      <DashboardActionsCard
        isLoading={false}
        isError={false}
        actions={{
          generatedAtUtc: '2026-12-31T18:00:00Z',
          environment: 'Test',
          currency: 'ZZZ',
          isTestPreview: true,
          assignedToMe: null,
          platformWide: {
            state: 'Stale',
            reasonCode: 'UNSUPPORTED_CURRENCY',
            data: [
              {
                id: 'support-unassigned-tickets',
                priority: 'High',
                category: 'Support',
                count: 4,
                labelKey: 'dashboard.actions.unassignedTickets',
                targetRoute: '/support-tickets',
              },
            ],
          },
        }}
      />,
    )

    expect(
      screen.getByTestId('actions-platform-wide-partial-warning'),
    ).toHaveTextContent(
      'Some action sources could not be loaded. Showing partial results.',
    )

    cleanup()
    await i18n.changeLanguage('ar')
    wrap(
      <DashboardActionsCard
        isLoading={false}
        isError={false}
        actions={{
          generatedAtUtc: '2026-12-31T18:00:00Z',
          environment: 'Test',
          currency: 'ZZZ',
          isTestPreview: true,
          assignedToMe: null,
          platformWide: {
            state: 'Stale',
            reasonCode: 'UNSUPPORTED_CURRENCY',
            data: [
              {
                id: 'support-unassigned-tickets',
                priority: 'High',
                category: 'Support',
                count: 4,
                labelKey: 'dashboard.actions.unassignedTickets',
                targetRoute: '/support-tickets',
              },
            ],
          },
        }}
      />,
    )

    expect(
      screen.getByTestId('actions-platform-wide-partial-warning'),
    ).toHaveTextContent(
      'تعذّر تحميل بعض مصادر الإجراءات. يتم عرض نتائج جزئية.',
    )
  })

  it('A-05: DashboardTrendsSection renders empty-period state with date range instead of zero chart', () => {
    wrap(
      <DashboardTrendsSection
        isLoading={false}
        isError={false}
        trends={{
          generatedAtUtc: '2026-12-31T18:00:00Z',
          period: 'Last7Days',
          environment: 'Test',
          currency: 'EGP',
          isTestPreview: true,
          dateRange: {
            preset: 'Last7Days',
            startDate: '2026-12-25',
            endDate: '2026-12-31',
            fromUtc: '2026-12-24T22:00:00Z',
            toUtc: '2026-12-31T22:00:00Z',
            timeZoneId: 'Africa/Cairo',
          },
          tenantGrowth: {
            state: 'Empty',
            data: {
              key: 'tenantGrowth',
              title: 'Tenant Growth',
              chartType: 'line',
              points: [
                { key: '2026-12-30', label: '12/30', value: 0 },
                { key: '2026-12-31', label: '12/31', value: 0 },
              ],
            },
          },
          collectionsTrend: null,
          subscriptionDistribution: null,
        }}
      />,
    )

    const tenantGrowth = screen.getByTestId('trend-tenant-growth')
    expect(tenantGrowth).toHaveAttribute('data-state', 'Empty')
    expect(tenantGrowth).toHaveTextContent('No trend data for the selected range.')
    expect(tenantGrowth).toHaveTextContent('2026-12-25')
    expect(tenantGrowth).toHaveTextContent('2026-12-31')
  })

  it('S5-01: sanitizeActionFilterParams forwards allowlisted params and drops unknown ones', () => {
    expect(
      sanitizeActionFilterParams('/billing/payments', {
        status: 'Failed',
        environment: 'Test',
        injected: 'bad',
      }),
    ).toEqual({ status: 'Failed', environment: 'Test' })

    expect(
      sanitizeActionFilterParams('/support-tickets', {
        assignee: 'me',
        priority: 'Urgent',
      }),
    ).toEqual({ assignee: 'me', priority: 'Urgent' })

    expect(
      sanitizeActionFilterParams('/billing/invoices', {
        status: 'InvalidStatus',
      }),
    ).toBeUndefined()

    expect(
      sanitizeActionFilterParams('/unknown-route', { environment: 'Test' }),
    ).toBeUndefined()
  })

  it('Empty Subscription Distribution uses snapshot caption without historical date range', async () => {
    wrap(
      <DashboardTrendsSection
        isLoading={false}
        isError={false}
        trends={{
          generatedAtUtc: '2026-12-31T18:00:00Z',
          period: 'Last30Days',
          environment: 'Live',
          currency: 'EGP',
          isTestPreview: false,
          dateRange: {
            preset: 'Last30Days',
            startDate: '2026-12-01',
            endDate: '2026-12-31',
            fromUtc: '2026-11-30T22:00:00Z',
            toUtc: '2026-12-31T22:00:00Z',
            timeZoneId: 'Africa/Cairo',
          },
          tenantGrowth: null,
          collectionsTrend: null,
          subscriptionDistribution: {
            state: 'Empty',
            data: {
              key: 'subscriptionDistribution',
              title: 'Subscription Distribution',
              chartType: 'donut',
              points: [],
            },
          },
        }}
      />,
    )

    const slot = screen.getByTestId('trend-subscription-distribution')
    expect(slot).toHaveTextContent(
      'No subscriptions found in the current snapshot.',
    )
    expect(slot).not.toHaveTextContent('2026-12-01')
    expect(slot).not.toHaveTextContent('2026-12-31')

    cleanup()
    await i18n.changeLanguage('ar')
    wrap(
      <DashboardTrendsSection
        isLoading={false}
        isError={false}
        trends={{
          generatedAtUtc: '2026-12-31T18:00:00Z',
          period: 'Last30Days',
          environment: 'Live',
          currency: 'EGP',
          isTestPreview: false,
          dateRange: {
            preset: 'Last30Days',
            startDate: '2026-12-01',
            endDate: '2026-12-31',
            fromUtc: '2026-11-30T22:00:00Z',
            toUtc: '2026-12-31T22:00:00Z',
            timeZoneId: 'Africa/Cairo',
          },
          tenantGrowth: null,
          collectionsTrend: null,
          subscriptionDistribution: {
            state: 'Empty',
            data: {
              key: 'subscriptionDistribution',
              title: 'Subscription Distribution',
              chartType: 'donut',
              points: [],
            },
          },
        }}
      />,
    )

    const slotAr = screen.getByTestId('trend-subscription-distribution')
    expect(slotAr).toHaveTextContent('لا توجد اشتراكات في اللقطة الحالية.')
    expect(slotAr).not.toHaveTextContent('2026-12-01')
  })

  it('S5-01: destination route search validators accept supported filters and reject invalid values', () => {
    expect(
      validateBillingPaymentsSearch({ status: 'Failed', environment: 'Test', extra: 'drop' }),
    ).toEqual({ status: 'Failed', environment: 'Test' })

    expect(
      validateBillingPaymentsSearch({ status: 'Bogus', environment: 'Staging' }),
    ).toEqual({})

    expect(
      validateSupportTicketsSearch({ assignee: 'me', priority: 'Urgent', bad: 'x' }),
    ).toEqual({ assignee: 'me', priority: 'Urgent' })

    expect(
      validateSupportTicketsSearch({ assigned: 'unassigned', priority: 'Invalid' }),
    ).toEqual({ assigned: 'unassigned' })
  })

  it('S5-01a: all Billing destination route validators preserve Test/Live isolation and drop invalid params', () => {
    expect(
      validateBillingInvoicesSearch({ status: 'Overdue', environment: 'Test', currency: 'egp', extra: 'x' }),
    ).toEqual({ status: 'Overdue', environment: 'Test', currency: 'EGP' })
    expect(validateBillingInvoicesSearch({ environment: 'Staging', currency: '12' })).toEqual({})

    expect(validateBillingRefundsSearch({ status: 'Pending', environment: 'Test' })).toEqual({
      status: 'Pending',
      environment: 'Test',
    })
    expect(validateBillingDisputesSearch({ status: 'Opened', environment: 'Test' })).toEqual({
      status: 'Opened',
      environment: 'Test',
    })
    expect(validateBillingReconciliationSearch({ environment: 'Test', bad: '1' })).toEqual({
      environment: 'Test',
    })
    expect(validateBillingJobsSearch({ status: 'Failed', environment: 'Test' })).toEqual({
      status: 'Failed',
      environment: 'Test',
    })
    expect(validateBillingJobsSearch({ status: 'Bogus', environment: 'Other' })).toEqual({})

    // P12-FINAL-04: canonical backend enum contracts
    expect(validateBillingInvoicesSearch({ status: 'Void', environment: 'Test' })).toEqual({
      status: 'Void',
      environment: 'Test',
    })
    expect(validateBillingInvoicesSearch({ status: 'Voided', environment: 'Test' })).toEqual({
      environment: 'Test',
    })
    expect(validateBillingJobsSearch({ status: 'Completed', environment: 'Test' })).toEqual({
      status: 'Completed',
      environment: 'Test',
    })
    expect(validateBillingJobsSearch({ status: 'Succeeded', environment: 'Test' })).toEqual({
      environment: 'Test',
    })
    expect(validateBillingJobsSearch({ status: 'Cancelled', environment: 'Test' })).toEqual({
      environment: 'Test',
    })
    expect(validateBillingDisputesSearch({ status: 'Closed', environment: 'Live' })).toEqual({
      status: 'Closed',
      environment: 'Live',
    })

    // P12-FINAL-02: currency drill-through allowlist
    expect(
      sanitizeActionFilterParams('/billing/payments', {
        status: 'Failed',
        environment: 'Test',
        currency: 'egp',
      }),
    ).toEqual({ status: 'Failed', environment: 'Test', currency: 'EGP' })
    expect(
      sanitizeActionFilterParams('/billing/invoices', {
        status: 'Overdue',
        environment: 'Test',
        currency: 'INVALID',
      }),
    ).toEqual({ status: 'Overdue', environment: 'Test' })
  })

  it('O-01: DashboardHealthCard hides when all systems are healthy with no warnings', () => {
    const { container } = wrap(
      <DashboardHealthCard
        isLoading={false}
        isError={false}
        health={{
          generatedAtUtc: '2026-12-31T18:00:00Z',
          hasWarnings: false,
          overallState: 'Healthy',
          components: {
            state: 'Available',
            data: [
              {
                key: 'database',
                name: 'Database',
                status: 'Healthy',
                summary: 'Connected',
                latencyMs: 12,
                checkedAtUtc: '2026-12-31T18:00:00Z',
              },
            ],
          },
        }}
      />,
    )
    expect(container.firstChild).toBeNull()
  })
})
