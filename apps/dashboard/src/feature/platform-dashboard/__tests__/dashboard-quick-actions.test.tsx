import { beforeEach, describe, expect, it, vi } from 'vitest'
import { cleanup, render, screen } from '@testing-library/react'
import { I18nextProvider } from 'react-i18next'
import type * as ReactRouterModule from '@tanstack/react-router'
import i18n from '#/lib/i18n'
import { DashboardQuickActions } from '../components/DashboardQuickActions'
import { DashboardTrendsSection } from '../components/DashboardTrendsSection'
import { DashboardHealthCard } from '../components/DashboardHealthCard'

let mockPermissions: string[] = []

vi.mock('#/feature/roles/hooks/use-roles', () => ({
  useMyPlatformPermissions: () => ({
    data: mockPermissions,
    isLoading: false,
  }),
}))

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

describe('Step 06 Quick Actions & Polish', () => {
  beforeEach(async () => {
    cleanup()
    mockPermissions = []
    await i18n.changeLanguage('en')
  })

  it('hides Quick Actions when user has zero permitted target routes', () => {
    const { container } = wrap(<DashboardQuickActions />)
    expect(container.firstChild).toBeNull()
  })

  it('renders only permission-authorized Quick Actions with valid links', () => {
    mockPermissions = ['Platform.Tenants.View', 'Platform.Support.ViewAssigned']
    wrap(<DashboardQuickActions />)

    expect(screen.getByText('Quick Actions')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Manage Tenants' })).toHaveAttribute('href', '/tenants')
    expect(screen.getByRole('link', { name: 'Open Support Workspace' })).toHaveAttribute('href', '/support-tickets')
    expect(screen.queryByText('View Billing')).not.toBeInTheDocument()
    expect(screen.queryByText('Manage Subscriptions')).not.toBeInTheDocument()
  })

  it('renders Arabic localized Quick Actions cleanly', async () => {
    await i18n.changeLanguage('ar')
    mockPermissions = ['Platform.Billing.View']
    wrap(<DashboardQuickActions />)

    expect(screen.getByText('إجراءات سريعة')).toBeInTheDocument()
    expect(screen.getByText('عرض الفوترة')).toBeInTheDocument()
    expect(screen.getByText('مراجعة المدفوعات الفاشلة')).toBeInTheDocument()
  })

  it('renders Stale badge on stale trend series (S5-02)', () => {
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
            state: 'Stale',
            data: {
              key: 'tenantGrowth',
              title: 'Tenant Growth',
              chartType: 'line',
              points: [{ key: '2026-12-31', label: '12/31', value: 3 }],
            },
          },
          collectionsTrend: null,
          subscriptionDistribution: null,
        }}
      />,
    )
    expect(screen.getByText('Stale')).toBeInTheDocument()
  })

  it('shows Warnings badge when hasWarnings is true even if overallState is Healthy (S5-03)', () => {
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
    expect(screen.getByText('Warnings')).toBeInTheDocument()
    expect(screen.getByText('Warnings detected')).toBeInTheDocument()
  })
})
