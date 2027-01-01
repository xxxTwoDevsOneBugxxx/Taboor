import { afterAll, beforeAll, describe, expect, it, vi } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { HttpResponse, http } from 'msw'
import type * as ReactRouterModule from '@tanstack/react-router'
import {
  PageHeaderSlotProvider,
  usePageHeaderSlot,
} from '#/components/layout/PageHeaderSlot'
import { HistoryTable } from '#/feature/history/components/HistoryTable'
import { useIntentionalViewTracking } from '#/feature/history/hooks/use-intentional-view-tracking'
import { HistoryPage } from '#/routes/_authenticated/_platformAdmin/history'
import i18n from '#/lib/i18n'
import { getRecordedViewRequests } from '#/test/msw/history-handlers'
import { rolesServer } from '#/test/msw/roles-handlers'
import { renderWithProviders } from '#/test/render-with-providers'

vi.mock('@tanstack/react-router', async (importOriginal) => {
  const actual = await importOriginal<typeof ReactRouterModule>()
  return {
    ...actual,
    Link: ({
      to,
      children,
      ...rest
    }: {
      to: string
      children: React.ReactNode
      className?: string
      onClick?: () => void
    }) => (
      <a href={to} {...rest}>
        {children}
      </a>
    ),
  }
})

function TestHistoryShell() {
  const { register } = usePageHeaderSlot()
  return (
    <div>
      <div ref={register} />
      <HistoryPage />
    </div>
  )
}

function renderHistoryPage() {
  return renderWithProviders(
    <PageHeaderSlotProvider>
      <TestHistoryShell />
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

describe('HistoryPage', () => {
  it('renders summary cards, table rows, and records a single intentional view', async () => {
    renderHistoryPage()

    expect(await screen.findByText('Updated plan details')).toBeInTheDocument()
    expect(screen.getByText('Blocked user')).toBeInTheDocument()
    const viewRow = screen.getByText('Viewed role details').closest('tr')
    expect(viewRow).not.toBeNull()
    expect(within(viewRow!).getByText('—')).toBeInTheDocument()
    expect(screen.getByText('Total Records')).toBeInTheDocument()
    expect(screen.getByText('Data Changes')).toBeInTheDocument()

    await waitFor(() => {
      const views = getRecordedViewRequests()
      expect(views).toHaveLength(1)
      expect(views[0].moduleKey).toBe('history')
    })
  })

  it('filters by summary cards, search clear, and opens detail dialog', async () => {
    const user = userEvent.setup()
    renderHistoryPage()

    expect(await screen.findByText('Updated plan details')).toBeInTheDocument()

    // Click Today's Activity & Data Changes & View Activity cards
    await user.click(screen.getByRole('button', { name: /Today's Activity/i }))
    await user.click(screen.getByRole('button', { name: /Data Changes/i }))
    await waitFor(() => {
      expect(screen.queryByText('Viewed role details')).not.toBeInTheDocument()
    })

    await user.click(screen.getByRole('button', { name: /View Activity/i }))
    await waitFor(() => {
      expect(screen.queryByText('Updated plan details')).not.toBeInTheDocument()
      expect(screen.getByText('Viewed role details')).toBeInTheDocument()
    })

    await user.click(screen.getByRole('button', { name: /Total Records/i }))
    await waitFor(() => {
      expect(screen.getByText('Updated plan details')).toBeInTheDocument()
    })

    const searchInput = screen.getByPlaceholderText(
      /Search actor, action, module, or resource/i,
    )
    await user.type(searchInput, 'Starter')
    await waitFor(() => {
      expect(screen.getByText('Updated plan details')).toBeInTheDocument()
      expect(screen.queryByText('Blocked user')).not.toBeInTheDocument()
    })

    // Clear search
    await user.click(screen.getByRole('button', { name: /Clear search/i }))
    await waitFor(() => {
      expect(screen.getByText('Blocked user')).toBeInTheDocument()
    })

    // Open View Details
    const viewButtons = screen.getAllByRole('button', { name: /View Details/i })
    await user.click(viewButtons[0])
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByText('Updated plan details')).toBeInTheDocument()
  })

  it('supports module, action, actor, outcome, date preset, and sort selects', async () => {
    const user = userEvent.setup()
    renderHistoryPage()

    expect(await screen.findByText('Updated plan details')).toBeInTheDocument()

    // Custom date range reveals date inputs
    await user.click(screen.getByRole('combobox', { name: /Date Range/i }))
    await user.click(await screen.findByText('Custom Range'))
    const dateInputs = document.querySelectorAll('input[type="date"]')
    expect(dateInputs.length).toBe(2)

    // Module filter
    await user.click(screen.getByRole('combobox', { name: /Module/i }))
    await user.click(
      await screen.findByRole('option', { name: 'Users Management' }),
    )
    await waitFor(() => {
      expect(screen.getByText('Blocked user')).toBeInTheDocument()
      expect(screen.queryByText('Updated plan details')).not.toBeInTheDocument()
    })

    // Action, Actor, Sort filters
    await user.click(screen.getByRole('combobox', { name: /Action/i }))
    await user.click(await screen.findByRole('option', { name: 'Block' }))
    await user.click(screen.getByRole('combobox', { name: /Actor/i }))
    await user.click(
      await screen.findByRole('option', { name: 'Security Officer' }),
    )
    await user.click(screen.getByRole('combobox', { name: /Sort by/i }))
    await user.click(await screen.findByRole('option', { name: 'Actor' }))
    await waitFor(() => {
      expect(screen.getByText('Blocked user')).toBeInTheDocument()
    })
  })

  it('renders loading, empty, and error retry states cleanly in HistoryTable', async () => {
    const user = userEvent.setup()
    let retried = false

    const { rerender } = renderWithProviders(
      <HistoryTable
        isLoading={true}
        isError={false}
        pageSize={20}
        onPageChange={() => {}}
        onPageSizeChange={() => {}}
        onRetry={() => {}}
        onViewDetails={() => {}}
      />,
    )
    expect(document.querySelectorAll('.animate-pulse').length).toBeGreaterThan(0)

    rerender(
      <HistoryTable
        isLoading={false}
        isError={true}
        pageSize={20}
        onPageChange={() => {}}
        onPageSizeChange={() => {}}
        onRetry={() => {
          retried = true
        }}
        onViewDetails={() => {}}
      />,
    )
    expect(screen.getByText('Unable to load history')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Retry' }))
    expect(retried).toBe(true)

    rolesServer.use(
      http.get('*/api/platform/history', () =>
        HttpResponse.json({
          success: true,
          data: {
            items: [],
            totalCount: 0,
            pageNumber: 1,
            pageSize: 20,
            totalPages: 0,
          },
        }),
      ),
    )

    renderHistoryPage()
    expect(
      await screen.findByText('No history records found'),
    ).toBeInTheDocument()
  })

  it('renders Arabic labels in RTL mode', async () => {
    await i18n.changeLanguage('ar')
    renderHistoryPage()

    expect(await screen.findByText('إجمالي السجلات')).toBeInTheDocument()
    expect(screen.getByText('تعديلات البيانات')).toBeInTheDocument()
    await waitFor(() => {
      expect(getRecordedViewRequests().length).toBeGreaterThanOrEqual(1)
    })
  })

  it('skips recording a duplicate page-visit view on browser reload', async () => {
    const spy = vi
      .spyOn(window.performance, 'getEntriesByType')
      .mockReturnValue([{ type: 'reload' } as PerformanceNavigationTiming])

    window.sessionStorage.setItem(
      'taboor:intentional-view:reload-check-visit',
      window.location.pathname,
    )

    function ReloadTestProbe() {
      useIntentionalViewTracking(
        true,
        {
          moduleKey: 'history',
          entityType: 'History',
          entityId: 'platform',
          resourceName: null,
        },
        'reload-check-visit',
        { skipOnReload: true },
      )
      return <div>probe</div>
    }

    const beforeCount = getRecordedViewRequests().length
    renderWithProviders(<ReloadTestProbe />)

    await waitFor(() => {
      expect(screen.getByText('probe')).toBeInTheDocument()
    })
    expect(getRecordedViewRequests()).toHaveLength(beforeCount)

    spy.mockRestore()
    window.sessionStorage.removeItem(
      'taboor:intentional-view:reload-check-visit',
    )
  })
})
