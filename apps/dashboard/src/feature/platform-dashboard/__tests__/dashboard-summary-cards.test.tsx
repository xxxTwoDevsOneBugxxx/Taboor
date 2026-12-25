import { beforeEach, describe, expect, it } from 'vitest'
import { cleanup, render, screen } from '@testing-library/react'
import { I18nextProvider } from 'react-i18next'
import i18n from '#/lib/i18n'
import { DashboardSummaryCards } from '../components/DashboardSummaryCards'
import type { PlatformDashboardSummaryDto } from '../platform-dashboard-types'

function renderCards(summary: PlatformDashboardSummaryDto | undefined, isLoading = false) {
  return render(
    <I18nextProvider i18n={i18n}>
      <DashboardSummaryCards summary={summary} isLoading={isLoading} />
    </I18nextProvider>,
  )
}

const fullSummary: PlatformDashboardSummaryDto = {
  generatedAtUtc: '2026-12-31T18:00:00Z',
  period: 'Last30Days',
  environment: 'Test',
  currency: 'EGP',
  isTestPreview: true,
  dateRange: {
    preset: 'Last30Days',
    startDate: '2026-12-02',
    endDate: '2026-12-31',
    fromUtc: '2026-12-01T22:00:00Z',
    toUtc: '2026-12-31T22:00:00Z',
    timeZoneId: 'Africa/Cairo',
  },
  activeTenants: { state: 'Available', data: 42 },
  activePaidSubscriptions: { state: 'Available', data: 18 },
  activeTrials: { state: 'Available', data: 5 },
  monthlyRecurringContractedValue: {
    state: 'Available',
    data: [
      { currency: 'EGP', amount: 12500.5 },
      { currency: 'USD', amount: 300 },
    ],
  },
  netCollections: {
    state: 'Available',
    data: [{ currency: 'EGP', amount: 8400 }],
  },
  outstandingBalance: {
    state: 'Available',
    data: [{ currency: 'EGP', amount: 1200 }],
  },
}

describe('DashboardSummaryCards', () => {
  beforeEach(async () => {
    cleanup()
    await i18n.changeLanguage('en')
  })

  it('renders loading skeletons when isLoading is true', () => {
    const { container } = renderCards(undefined, true)
    expect(container.querySelector('[aria-busy="true"]')).toBeInTheDocument()
  })

  it('renders all 6 authorized summary cards with separate EGP and USD MRCV values', () => {
    renderCards(fullSummary)
    expect(screen.getByText('Active Tenants')).toBeInTheDocument()
    expect(screen.getByText('42')).toBeInTheDocument()
    expect(screen.getByText('Active Paid Subscriptions')).toBeInTheDocument()
    expect(screen.getByText('18')).toBeInTheDocument()
    expect(screen.getByText('Active Trials')).toBeInTheDocument()
    expect(screen.getByText('5')).toBeInTheDocument()
    // Multi-currency MRCV entries displayed separately (never summed)
    expect(screen.getByText('12,500.50 EGP')).toBeInTheDocument()
    expect(screen.getByText('300.00 USD')).toBeInTheDocument()
    expect(screen.getByText('8,400.00 EGP')).toBeInTheDocument()
    expect(screen.getByText('1,200.00 EGP')).toBeInTheDocument()
  })

  it('omits unauthorized cards when server returns null', () => {
    renderCards({
      ...fullSummary,
      monthlyRecurringContractedValue: null,
      netCollections: null,
      outstandingBalance: null,
    })

    expect(screen.getByText('Active Tenants')).toBeInTheDocument()
    expect(screen.queryByText('Net Collections')).not.toBeInTheDocument()
    expect(screen.queryByText('Outstanding Balance')).not.toBeInTheDocument()
    expect(
      screen.queryByText('Monthly Recurring Contracted Value'),
    ).not.toBeInTheDocument()
  })

  it('renders empty-widgets notice when all summary cards are unauthorized', () => {
    renderCards({
      ...fullSummary,
      activeTenants: null,
      activePaidSubscriptions: null,
      activeTrials: null,
      monthlyRecurringContractedValue: null,
      netCollections: null,
      outstandingBalance: null,
    })
    expect(
      screen.getByText('No summary widgets available'),
    ).toBeInTheDocument()
  })

  it('never renders zero for Unavailable or Error financial cards', () => {
    renderCards({
      ...fullSummary,
      netCollections: {
        state: 'Unavailable',
        data: null,
        reasonCode: 'LIVE_MODE_DISABLED',
      },
      outstandingBalance: {
        state: 'Error',
        data: null,
        reasonCode: 'AUDIT_PERSISTENCE_FAILED',
      },
    })

    const netCard = screen.getByTestId('dashboard-card-netCollections')
    expect(netCard).toHaveAttribute('data-state', 'Unavailable')
    expect(netCard).toHaveTextContent('Unavailable')
    expect(netCard).toHaveTextContent('Live payment gateway is disabled.')
    expect(netCard).not.toHaveTextContent('0.00')

    const outstandingCard = screen.getByTestId(
      'dashboard-card-outstandingBalance',
    )
    expect(outstandingCard).toHaveAttribute('data-state', 'Error')
    expect(outstandingCard).toHaveTextContent('Error')
    expect(outstandingCard).toHaveTextContent(
      'Test Preview audit failed. Financial data withheld.',
    )
    expect(outstandingCard).not.toHaveTextContent('0.00')
  })

  it('renders Stale badge when card state is Stale', () => {
    renderCards({
      ...fullSummary,
      activeTenants: { state: 'Stale', data: 42 },
    })
    expect(screen.getByText('Stale')).toBeInTheDocument()
  })

  it('renders localized Arabic labels cleanly', async () => {
    await i18n.changeLanguage('ar')
    renderCards(fullSummary)
    expect(screen.getByText('المستأجرون النشطون')).toBeInTheDocument()
    expect(screen.getByText('صافي التحصيلات')).toBeInTheDocument()
    expect(screen.getByText('الرصيد المستحق')).toBeInTheDocument()
  })
})
