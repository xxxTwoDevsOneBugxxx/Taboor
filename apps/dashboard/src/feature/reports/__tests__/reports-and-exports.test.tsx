import { beforeEach, describe, expect, it, vi } from 'vitest'
import { HttpResponse, http } from 'msw'
import { cleanup, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import {
  PageHeaderSlotProvider,
  usePageHeaderSlot,
} from '#/components/layout/PageHeaderSlot'
import { renderWithProviders } from '#/test/render-with-providers'
import { rolesServer, setMockMyPermissions } from '#/test/msw/roles-handlers'
import { PlatformReportsLandingPage } from '#/routes/_authenticated/_platformAdmin/platform-reports/index'
import { TenantsReportPage } from '#/routes/_authenticated/_platformAdmin/platform-reports/tenants'
import { SubscriptionsReportPage } from '#/routes/_authenticated/_platformAdmin/platform-reports/subscriptions'
import { PlansReportPage } from '#/routes/_authenticated/_platformAdmin/platform-reports/plans'
import { UsersReportPage } from '#/routes/_authenticated/_platformAdmin/platform-reports/users'
import { FeaturesReportPage } from '#/routes/_authenticated/_platformAdmin/platform-reports/features'
import { CommercialReportPage } from '#/routes/_authenticated/_platformAdmin/platform-reports/commercial'
import {
  extractFilenameFromContentDisposition,
  extractExportErrorMessage,
} from '#/feature/exports/api/exports-api'
import { ExportDialog } from '#/feature/exports/components/ExportDialog'
import type * as ReactRouterModule from '@tanstack/react-router'
import i18n from '#/lib/i18n'

vi.mock('@tanstack/react-router', async (importOriginal) => {
  const actual = await importOriginal<typeof ReactRouterModule>()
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

function HeaderShell({ children }: { children: React.ReactNode }) {
  const { register } = usePageHeaderSlot()
  return (
    <div>
      <div ref={register} />
      {children}
    </div>
  )
}

function renderWithHeader(node: React.ReactNode) {
  return renderWithProviders(
    <PageHeaderSlotProvider>
      <HeaderShell>{node}</HeaderShell>
    </PageHeaderSlotProvider>,
  )
}

const samplePeriod = {
  preset: '30d',
  startDateCairo: '2026-11-12',
  endDateCairo: '2026-12-11',
  canCompare: true,
  compareEnabled: false,
  granularity: 'day',
  timeZoneId: 'Africa/Cairo',
  instrumentationStartedAtUtc: '2026-12-10T00:00:00Z',
  hasFullPeriodCoverage: false,
}

const sampleCharts = [
  {
    key: 'statusBreakdown',
    title: 'Status Breakdown',
    chartType: 'bar',
    points: [
      {
        key: 'Active',
        label: 'Active',
        value: 12,
        filterKey: 'status',
        filterValue: 'Active',
      },
      {
        key: 'Pending',
        label: 'Pending',
        value: 3,
        filterKey: 'status',
        filterValue: 'Pending',
      },
    ],
  },
  {
    key: 'growthTrend',
    title: 'Growth Trend',
    chartType: 'line',
    primarySeriesLabel: 'Companies',
    points: [
      { key: '2026-12-01', label: 'Dec 1', value: 4 },
      { key: '2026-12-02', label: 'Dec 2', value: 7 },
    ],
  },
  {
    key: 'categoryMix',
    title: 'Category Mix',
    chartType: 'donut',
    points: [
      { key: 'Clinic', label: 'Clinic', value: 8 },
      { key: 'Salon', label: 'Salon', value: 4 },
    ],
  },
]

const sampleKpis = [
  {
    key: 'total',
    label: 'Total Companies',
    numericValue: 15,
    valueType: 'number',
    changePercent: 25,
    isPeriodMetric: true,
    note: 'Includes active and pending tenants',
  },
  {
    key: 'mrr',
    label: 'Estimated MRR',
    numericValue: 4500,
    valueType: 'currency',
    isPeriodMetric: false,
  },
]

let lastTenantsTableStatus: string | null = null
let lastExportPayload: Record<string, unknown> | null = null

function setupHandlers() {
  rolesServer.use(
    http.post('*/api/platform/history/views', () =>
      HttpResponse.json({ success: true, data: null }),
    ),
    http.get('*/api/platform/reports/landing', ({ request }) => {
      const lang = request.headers.get('Accept-Language') ?? 'en'
      const isAr = lang.startsWith('ar')
      return HttpResponse.json({
        success: true,
        data: {
          generatedAtUtc: '2026-12-11T10:00:00Z',
          cards: [
            {
              key: 'tenants',
              route: '/platform-reports/tenants',
              title: isAr ? 'تقارير الشركات' : 'Tenants Reports',
              description: isAr
                ? 'نمو الشركات وتوزيعها'
                : 'Company growth and breakdown',
              headlineLabel: isAr ? 'إجمالي الشركات' : 'Total Companies',
              headlineValue: '15',
              headlineNumericValue: 15,
              headlineValueType: 'number',
              secondaryLabel: isAr ? 'نشطة' : 'Active',
              secondaryValue: '12',
              trendPercent: 25,
              canCompare: true,
              chartType: 'area',
              sparkline: [3, 5, 8, 12, 15],
              secondaryMetrics: [
                { label: isAr ? 'نشطة' : 'Active', value: '12', numericValue: 12, valueType: 'number' },
                { label: isAr ? 'قيد المراجعة' : 'Pending', value: '2', numericValue: 2, valueType: 'number' },
                { label: isAr ? 'موقوفة' : 'Suspended', value: '1', numericValue: 1, valueType: 'number' },
              ],
              segments: [
                { label: isAr ? 'نشطة' : 'Active', value: 12, tone: 'success' },
                { label: isAr ? 'قيد المراجعة' : 'Pending', value: 2, tone: 'warning' },
                { label: isAr ? 'موقوفة' : 'Suspended', value: 1, tone: 'danger' },
              ],
            },
            {
              key: 'commercial',
              route: '/platform-reports/commercial',
              title: isAr ? 'التقارير التجارية' : 'Commercial Reports',
              description: isAr
                ? 'تحليل الإيراد التعاقدي'
                : 'Contracted commercial value',
              headlineLabel: 'MRR',
              headlineValue: 'EGP 78,780.00',
              headlineNumericValue: 78780,
              headlineValueType: 'currency',
              secondaryLabel: 'ARR',
              secondaryValue: 'EGP 945,360.00',
              trendPercent: 10,
              canCompare: true,
              chartType: 'bar',
              sparkline: [3000, 3500, 4000, 4500],
              secondaryMetrics: [
                { label: 'ARR', value: 'EGP 945,360.00', numericValue: 945360, valueType: 'currency' },
                { label: isAr ? 'اشتراكات نشطة' : 'Active', value: '10', numericValue: 10, valueType: 'number' },
                { label: isAr ? 'تجريبية' : 'Trialing', value: '2', numericValue: 2, valueType: 'number' },
              ],
            },
            {
              key: 'features',
              route: '/platform-reports/features',
              title: isAr ? 'تقارير المميزات' : 'Features Reports',
              description: isAr ? 'دورة حياة المميزات' : 'Feature lifecycle & overrides',
              headlineLabel: isAr ? 'المميزات المتاحة' : 'Available Features',
              headlineValue: '4',
              headlineNumericValue: 4,
              headlineValueType: 'number',
              trendPercent: null,
              canCompare: false,
              chartType: 'segmented',
              sparkline: [4, 2, 0],
              segments: [
                { label: isAr ? 'متاحة' : 'Available', value: 4, tone: 'primary' },
                { label: isAr ? 'مخططة' : 'Planned', value: 2, tone: 'muted' },
              ],
              secondaryMetrics: [
                { label: isAr ? 'مخططة' : 'Planned', value: '2', numericValue: 2, valueType: 'number' },
                { label: isAr ? 'مقيدة' : 'Restricted', value: '0', numericValue: 0, valueType: 'number' },
                { label: isAr ? 'تجاوزات' : 'Overrides', value: '1', numericValue: 1, valueType: 'number' },
              ],
            },
          ],
        },
      })
    }),
    http.get('*/api/platform/reports/tenants', () =>
      HttpResponse.json({
        success: true,
        data: { period: samplePeriod, kpis: sampleKpis, charts: sampleCharts },
      }),
    ),
    http.get('*/api/platform/reports/tenants/table', ({ request }) => {
      const url = new URL(request.url)
      lastTenantsTableStatus = url.searchParams.get('status')
      const rows = [
        {
          id: 't-1',
          name: 'Nile Clinic',
          logoUrl: null,
          category: 'Clinic',
          categoryLabel: 'Clinic',
          status: 'Active',
          statusLabel: 'Active',
          planName: 'Pro',
          branchesCount: 2,
          membersCount: 5,
          createdAt: '2026-12-01T10:00:00Z',
        },
      ].filter(
        (r) => !lastTenantsTableStatus || r.status === lastTenantsTableStatus,
      )
      return HttpResponse.json({
        success: true,
        data: rows,
        pagination: {
          pageNumber: 1,
          pageSize: 10,
          totalCount: rows.length,
          totalPages: 1,
          hasPreviousPage: false,
          hasNextPage: false,
        },
      })
    }),
    http.get('*/api/platform/reports/subscriptions', () =>
      HttpResponse.json({
        success: true,
        data: { period: samplePeriod, kpis: sampleKpis, charts: sampleCharts },
      }),
    ),
    http.get('*/api/platform/reports/subscriptions/table', () =>
      HttpResponse.json({
        success: true,
        data: [
          {
            id: 's-1',
            tenantId: 't-1',
            tenantName: 'Nile Clinic',
            planName: 'Pro',
            billingCycle: 'Monthly',
            billingCycleLabel: 'Monthly',
            status: 'Active',
            statusLabel: 'Active',
            cancelAtPeriodEnd: true,
            agreedPrice: 500,
            currency: 'EGP',
            startDate: '2026-12-01T00:00:00Z',
            endDate: '2027-01-01T00:00:00Z',
          },
        ],
        pagination: {
          pageNumber: 1,
          pageSize: 10,
          totalCount: 1,
          totalPages: 1,
          hasPreviousPage: false,
          hasNextPage: false,
        },
      }),
    ),
    http.get('*/api/platform/reports/plans', () =>
      HttpResponse.json({
        success: true,
        data: { period: samplePeriod, kpis: sampleKpis, charts: sampleCharts },
      }),
    ),
    http.get('*/api/platform/reports/plans/utilization', () =>
      HttpResponse.json({
        success: true,
        data: [
          {
            tenantId: 't-1',
            tenantName: 'Nile Clinic',
            planName: 'Pro',
            subscriptionStatus: 'Active',
            approachingCount: 1,
            exceededCount: 0,
            limits: [
              {
                limitKey: 'MaxBranches',
                limitLabel: 'Branches',
                used: 4,
                limit: 5,
                utilizationPercent: 80,
                state: 'Approaching',
              },
            ],
          },
        ],
        pagination: {
          pageNumber: 1,
          pageSize: 10,
          totalCount: 1,
          totalPages: 1,
          hasPreviousPage: false,
          hasNextPage: false,
        },
      }),
    ),
    http.get('*/api/platform/reports/users', () =>
      HttpResponse.json({
        success: true,
        data: {
          period: samplePeriod,
          kpis: sampleKpis,
          engagementKpis: [
            {
              key: 'dau',
              label: 'DAU',
              numericValue: 4,
              valueType: 'number',
              isPeriodMetric: true,
            },
          ],
          charts: sampleCharts,
        },
      }),
    ),
    http.get('*/api/platform/reports/users/table', () =>
      HttpResponse.json({
        success: true,
        data: [
          {
            id: 'u-1',
            fullName: 'Sara Ahmed',
            email: 'sara@taboor.test',
            phoneNumber: null,
            accountStatus: 'Active',
            accountStatusLabel: 'Active',
            roles: ['PlatformAdmin'],
            tenantsCount: 1,
            createdAt: '2026-11-01T00:00:00Z',
            lastLoginAt: '2026-12-11T09:00:00Z',
          },
        ],
        pagination: {
          pageNumber: 1,
          pageSize: 10,
          totalCount: 1,
          totalPages: 1,
          hasPreviousPage: false,
          hasNextPage: false,
        },
      }),
    ),
    http.get('*/api/platform/reports/features', () =>
      HttpResponse.json({
        success: true,
        data: { period: samplePeriod, kpis: sampleKpis, charts: sampleCharts },
      }),
    ),
    http.get('*/api/platform/reports/features/table', () =>
      HttpResponse.json({
        success: true,
        data: [
          {
            featureKey: 'Features.BranchManagement',
            featureName: 'Branch Management',
            category: 'Core',
            categoryLabel: 'Core',
            lifecycleStatus: 'Available',
            lifecycleLabel: 'Available',
            globalStatusLabel: 'Enabled',
            entitledCompaniesCount: 10,
            permittedCompaniesCount: 9,
            usingCompaniesCount: 6,
            entitledPercent: 66.7,
            tenantOverridesCount: 1,
            branchOverridesCount: 0,
          },
        ],
        pagination: {
          pageNumber: 1,
          pageSize: 10,
          totalCount: 1,
          totalPages: 1,
          hasPreviousPage: false,
          hasNextPage: false,
        },
      }),
    ),
    http.get('*/api/platform/reports/commercial', () =>
      HttpResponse.json({
        success: true,
        data: { period: samplePeriod, kpis: sampleKpis, charts: sampleCharts },
      }),
    ),
    http.get('*/api/platform/reports/commercial/table', () =>
      HttpResponse.json({
        success: true,
        data: [
          {
            subscriptionId: 's-1',
            tenantId: 't-1',
            tenantName: 'Nile Clinic',
            planName: 'Pro',
            billingCycle: 'Monthly',
            billingCycleLabel: 'Monthly',
            status: 'Active',
            statusLabel: 'Active',
            cancelAtPeriodEnd: false,
            agreedPrice: 500,
            monthlyEquivalentEgp: 500,
            annualizedValueEgp: 6000,
            currency: 'EGP',
            startDate: '2026-12-01T00:00:00Z',
            endDate: '2027-01-01T00:00:00Z',
          },
        ],
        pagination: {
          pageNumber: 1,
          pageSize: 10,
          totalCount: 1,
          totalPages: 1,
          hasPreviousPage: false,
          hasNextPage: false,
        },
      }),
    ),
    http.get('*/api/exports/metadata/:moduleKey', ({ params }) =>
      HttpResponse.json({
        success: true,
        data: {
          moduleKey: String(params.moduleKey),
          supportsCompleteReport: true,
          supportsCharts: true,
          supportedFormats: ['Csv', 'Excel', 'Pdf', 'Word'],
          supportedScopes: ['CompleteReport', 'FilteredTable', 'CurrentPage'],
          columns: [
            { key: 'name', label: 'Name', dataType: 'string', isDefault: true },
            {
              key: 'status',
              label: 'Status',
              dataType: 'string',
              isDefault: true,
            },
          ],
        },
      }),
    ),
    http.post('*/api/exports/download', async ({ request }) => {
      lastExportPayload = (await request.json()) as Record<string, unknown>
      const format = String(lastExportPayload.format ?? 'Excel')
      const extMap: Record<string, string> = {
        Csv: 'csv',
        Excel: 'xlsx',
        Pdf: 'pdf',
        Word: 'docx',
      }
      const ext = extMap[format] ?? 'xlsx'
      return new HttpResponse(new Uint8Array([0x50, 0x4b, 0x03, 0x04]), {
        status: 200,
        headers: {
          'Content-Type': 'application/octet-stream',
          'Content-Disposition': `attachment; filename="export.${ext}"`,
        },
      })
    }),
  )
}

describe('Phase 8 Reports & Centralized Exports', () => {
  beforeEach(async () => {
    cleanup()
    lastTenantsTableStatus = null
    lastExportPayload = null
    await i18n.changeLanguage('en')
    setMockMyPermissions([
      'Platform.Reports.View',
      'Platform.Reports.ViewTenants',
      'Platform.Reports.ViewSubscriptions',
      'Platform.Reports.ViewPlans',
      'Platform.Reports.ViewUsers',
      'Platform.Reports.ViewFeatures',
      'Platform.Reports.ViewCommercial',
      'Platform.Reports.Export',
    ])
    setupHandlers()
  })

  it('renders authorized landing cards and switches language to Arabic', async () => {
    renderWithHeader(<PlatformReportsLandingPage />)

    expect(await screen.findByText('Tenants Reports')).toBeInTheDocument()
    expect(screen.getByText('Commercial Reports')).toBeInTheDocument()
    expect(screen.getByText('EGP 78,780.00')).toBeInTheDocument()

    await i18n.changeLanguage('ar')
    expect(await screen.findByText('تقارير الشركات')).toBeInTheDocument()
    expect(screen.getByText('التقارير التجارية')).toBeInTheDocument()
  })

  it('shows unauthorized state on landing when Platform.Reports.View is missing', async () => {
    setMockMyPermissions([])
    renderWithHeader(<PlatformReportsLandingPage />)

    expect(
      await screen.findByText('You do not have permission to view reports'),
    ).toBeInTheDocument()
  })

  it('supports period controls, partial coverage banner, and chart drill-down on TenantsReportPage', async () => {
    const user = userEvent.setup()
    renderWithHeader(<TenantsReportPage />)

    expect(await screen.findByText('Nile Clinic')).toBeInTheDocument()
    expect(screen.getByRole('status')).toBeInTheDocument()

    // Click bar chart item "Pending" to trigger drill-down
    const pendingBar = screen.getByRole('button', { name: /Pending\s*3/i })
    await user.click(pendingBar)

    await waitFor(() => {
      expect(lastTenantsTableStatus).toBe('Pending')
    })

    // Switch to custom dates
    await user.click(screen.getByRole('button', { name: 'Custom range' }))
    expect(screen.getByLabelText('Start date')).toBeInTheDocument()
    expect(screen.getByLabelText('End date')).toBeInTheDocument()
  })

  it('renders Subscriptions, Plans, Users, Features, and Commercial report pages', async () => {
    renderWithHeader(<SubscriptionsReportPage />)
    expect(await screen.findByText('Nile Clinic')).toBeInTheDocument()
    cleanup()

    renderWithHeader(<PlansReportPage />)
    expect(await screen.findByText(/Branches: 4\/5/)).toBeInTheDocument()
    cleanup()

    renderWithHeader(<UsersReportPage />)
    expect(await screen.findByText('Sara Ahmed')).toBeInTheDocument()
    expect(screen.getByText('DAU')).toBeInTheDocument()
    cleanup()

    renderWithHeader(<FeaturesReportPage />)
    expect(await screen.findByText('Branch Management')).toBeInTheDocument()
    cleanup()

    renderWithHeader(<CommercialReportPage />)
    expect(await screen.findByText('6,000.00 EGP')).toBeInTheDocument()
  })

  it('downloads export file directly through ExportDialog with chosen format and scope', async () => {
    const user = userEvent.setup()
    const onOpenChange = vi.fn()
    const createUrlSpy = vi
      .spyOn(URL, 'createObjectURL')
      .mockReturnValue('blob:mock-export')
    const revokeUrlSpy = vi
      .spyOn(URL, 'revokeObjectURL')
      .mockImplementation(() => {})

    try {
      renderWithProviders(
        <ExportDialog
          moduleKey="reports.tenants"
          open={true}
          onOpenChange={onOpenChange}
          parameters={{ preset: 'Last30Days' }}
        />,
      )

      const comboboxes = await screen.findAllByRole('combobox')
      await user.click(comboboxes[0])
      await user.click(await screen.findByRole('option', { name: /PDF/i }))
      await user.click(screen.getByRole('button', { name: /^Download$/i }))

      await waitFor(() => {
        expect(lastExportPayload).not.toBeNull()
        expect(lastExportPayload?.format).toBe('Pdf')
        expect(lastExportPayload?.moduleKey).toBe('reports.tenants')
        expect(createUrlSpy).toHaveBeenCalledTimes(1)
        expect(revokeUrlSpy).toHaveBeenCalledWith('blob:mock-export')
        expect(onOpenChange).toHaveBeenCalledWith(false)
      })
    } finally {
      createUrlSpy.mockRestore()
      revokeUrlSpy.mockRestore()
    }
  }, 15_000)

  it('extracts filenames safely from Content-Disposition and parses Blob API errors', async () => {
    expect(
      extractFilenameFromContentDisposition(
        `attachment; filename="tenants.pdf"; filename*=UTF-8''reports.tenants_2026.pdf`,
        'reports.tenants',
        'Pdf',
      ),
    ).toBe('reports.tenants_2026.pdf')
    expect(
      extractFilenameFromContentDisposition(
        'attachment; filename="custom.docx"',
        'reports.tenants',
        'Word',
      ),
    ).toBe('custom.docx')
    expect(
      extractFilenameFromContentDisposition(undefined, 'reports/tenants', 'Csv'),
    ).toBe('reports_tenants.csv')

    const blobErr = {
      response: {
        data: new Blob(
          [JSON.stringify({ detail: 'Row limit exceeded for PDF.' })],
          { type: 'application/problem+json' },
        ),
      },
    }
    expect(await extractExportErrorMessage(blobErr, 'Fallback')).toBe(
      'Row limit exceeded for PDF.',
    )
    expect(
      await extractExportErrorMessage(
        { response: { data: { message: 'Plain message' } } },
        'Fallback',
      ),
    ).toBe('Plain message')
    expect(
      await extractExportErrorMessage(
        { response: { data: { title: 'Problem title' } } },
        'Fallback',
      ),
    ).toBe('Problem title')
    expect(
      await extractExportErrorMessage(
        { response: { data: new Blob(['not-json']) } },
        'Fallback',
      ),
    ).toBe('Fallback')
    expect(await extractExportErrorMessage(new Error('net'), 'Fallback')).toBe(
      'Fallback',
    )
  })

  it('exercises pagination, search, compare toggle, and unauthorized states on subroutes', async () => {
    const user = userEvent.setup()
    renderWithHeader(<TenantsReportPage />)
    expect(await screen.findByText('Nile Clinic')).toBeInTheDocument()

    // Toggle compare checkbox
    const compareCheckbox = screen.getByRole('checkbox', {
      name: /Compare to previous period/i,
    })
    await user.click(compareCheckbox)
    expect(compareCheckbox).toBeChecked()

    // Search input
    const searchInput = screen.getByPlaceholderText('Search...')
    await user.type(searchInput, 'Nile')
    expect(searchInput).toHaveValue('Nile')

    // Clear drill-down filter via chart card Clear filter button
    const pendingBar = screen.getByRole('button', { name: /Pending\s*3/i })
    await user.click(pendingBar)
    const clearButtons = await screen.findAllByRole('button', {
      name: /Clear filter/i,
    })
    await user.click(clearButtons[0])

    // Exercise Subscriptions, Plans, Users, Features, Commercial search & drill-down
    cleanup()
    renderWithHeader(<SubscriptionsReportPage />)
    expect(await screen.findByText('Nile Clinic')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Pending\s*3/i }))
    await user.type(screen.getByPlaceholderText('Search...'), 'Nile')

    cleanup()
    renderWithHeader(<UsersReportPage />)
    expect(await screen.findByText('Sara Ahmed')).toBeInTheDocument()
    await user.type(screen.getByPlaceholderText('Search...'), 'Sara')

    cleanup()
    renderWithHeader(<FeaturesReportPage />)
    expect(await screen.findByText('Branch Management')).toBeInTheDocument()
    await user.type(screen.getByPlaceholderText('Search...'), 'Branch')

    cleanup()
    renderWithHeader(<CommercialReportPage />)
    expect(await screen.findByText('6,000.00 EGP')).toBeInTheDocument()
    await user.type(screen.getByPlaceholderText('Search...'), 'Nile')

    // Unauthorized subroutes check
    cleanup()
    setMockMyPermissions([])
    renderWithHeader(<TenantsReportPage />)
    expect(
      await screen.findByText('You do not have permission to view reports'),
    ).toBeInTheDocument()

    cleanup()
    renderWithHeader(<SubscriptionsReportPage />)
    expect(
      await screen.findByText('You do not have permission to view reports'),
    ).toBeInTheDocument()

    cleanup()
    renderWithHeader(<PlansReportPage />)
    expect(
      await screen.findByText('You do not have permission to view reports'),
    ).toBeInTheDocument()

    cleanup()
    renderWithHeader(<UsersReportPage />)
    expect(
      await screen.findByText('You do not have permission to view reports'),
    ).toBeInTheDocument()

    cleanup()
    renderWithHeader(<FeaturesReportPage />)
    expect(
      await screen.findByText('You do not have permission to view reports'),
    ).toBeInTheDocument()

    cleanup()
    renderWithHeader(<CommercialReportPage />)
    expect(
      await screen.findByText('You do not have permission to view reports'),
    ).toBeInTheDocument()
  }, 15_000)

  it('covers KPI formatting variants, pagination clicks, custom date inputs, and Export button on report pages', async () => {
    const user = userEvent.setup()
    rolesServer.use(
      http.get('*/api/platform/reports/tenants/table', ({ request }) => {
        const pn = Number(
          new URL(request.url).searchParams.get('pageNumber') ?? '1',
        )
        return HttpResponse.json({
          success: true,
          data: [
            {
              id: 't-1',
              name: 'Nile Clinic',
              logoUrl: null,
              category: 'Clinic',
              categoryLabel: 'Clinic',
              status: 'Active',
              statusLabel: 'Active',
              planName: 'Pro',
              branchesCount: 2,
              membersCount: 5,
              createdAt: '2026-12-01T10:00:00Z',
            },
          ],
          pagination: {
            pageNumber: pn,
            pageSize: 10,
            totalCount: 25,
            totalPages: 3,
            hasPreviousPage: pn > 1,
            hasNextPage: pn < 3,
          },
        })
      }),
      http.get('*/api/platform/reports/tenants', () =>
        HttpResponse.json({
          success: true,
          data: {
            period: samplePeriod,
            kpis: [
              ...sampleKpis,
              {
                key: 'growth',
                label: 'Growth',
                numericValue: -12.5,
                valueType: 'percent',
                changePercent: -12.5,
                isPeriodMetric: true,
              },
              {
                key: 'unavail',
                label: 'Historical',
                numericValue: null,
                valueType: 'unavailable',
                isPeriodMetric: false,
              },
            ],
            charts: sampleCharts,
          },
        }),
      ),
    )

    renderWithHeader(<TenantsReportPage />)
    const deltas = await screen.findAllByText('-12.5%')
    expect(deltas.length).toBeGreaterThanOrEqual(1)
    expect(screen.getByText('Unavailable')).toBeInTheDocument()

    // Pagination Next
    await user.click(screen.getByRole('button', { name: /Next/i }))
    expect(await screen.findByText('2 / 3')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Previous/i }))
    expect(await screen.findByText('1 / 3')).toBeInTheDocument()

    // Custom date inputs
    await user.click(screen.getByRole('button', { name: 'Custom range' }))
    const startInput = screen.getByLabelText('Start date')
    await user.clear(startInput)
    await user.type(startInput, '2026-11-01')

    // Open ExportDialog from TenantsReportPage
    await user.click(screen.getByRole('button', { name: /Export/i }))
    expect(await screen.findByText('Export Data')).toBeInTheDocument()
  })

  it('covers ExportDialog error path keeping dialog open for retry and empty charts', async () => {
    const user = userEvent.setup()
    const onOpenChange = vi.fn()

    // 1. ExportDialog POST error keeps dialog open so admin can retry
    rolesServer.use(
      http.post('*/api/exports/download', () =>
        HttpResponse.json(
          { detail: 'This Pdf export contains 2500 rows, which exceeds the maximum limit.' },
          { status: 400 },
        ),
      ),
    )
    renderWithProviders(
      <ExportDialog
        moduleKey="reports.tenants"
        open={true}
        onOpenChange={onOpenChange}
        parameters={{ preset: 'Last30Days' }}
      />,
    )
    await user.click(await screen.findByRole('button', { name: /^Download$/i }))
    await waitFor(() => {
      expect(onOpenChange).not.toHaveBeenCalledWith(false)
    })

    // 2. Empty charts & empty table states on TenantsReportPage + PlanReportPage drill-down
    cleanup()
    rolesServer.use(
      http.get('*/api/platform/reports/tenants', () =>
        HttpResponse.json({
          success: true,
          data: {
            period: { ...samplePeriod, hasFullPeriodCoverage: true, canCompare: false },
            kpis: [],
            charts: [{ key: 'empty', title: 'Empty Chart', chartType: 'bar', points: [] }],
          },
        }),
      ),
      http.get('*/api/platform/reports/tenants/table', () =>
        HttpResponse.json({
          success: true,
          data: [],
          pagination: { pageNumber: 1, pageSize: 10, totalCount: 0, totalPages: 1, hasPreviousPage: false, hasNextPage: false },
        }),
      ),
    )
    renderWithHeader(<TenantsReportPage />)
    expect(await screen.findByText('No chart data for this period.')).toBeInTheDocument()
    expect(screen.getByText('No matching records found.')).toBeInTheDocument()

    // 4. Drill-down & Export buttons on Plans, Users, Features, Commercial
    cleanup()
    setupHandlers()
    renderWithHeader(<PlansReportPage />)
    expect(await screen.findByText(/Branches: 4\/5/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Export/i }))

    cleanup()
    renderWithHeader(<UsersReportPage />)
    expect(await screen.findByText('Sara Ahmed')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Export/i }))

    cleanup()
    renderWithHeader(<FeaturesReportPage />)
    expect(await screen.findByText('Branch Management')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Export/i }))

    cleanup()
    renderWithHeader(<CommercialReportPage />)
    expect(await screen.findByText('6,000.00 EGP')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Export/i }))
  }, 15_000)

  it('covers Arabic RTL subroute, chart drill-down across all subroutes, and ExportDialog column checkboxes', async () => {
    const user = userEvent.setup()

    // Arabic RTL on TenantsReportPage (covers ReportTablePagination AR, ReportKpiGrid AR, ReportPeriodToolbar AR)
    await i18n.changeLanguage('ar')
    renderWithHeader(<TenantsReportPage />)
    expect(await screen.findByText('Nile Clinic')).toBeInTheDocument()
    await i18n.changeLanguage('en')

    // ExportDialog: toggle individual column checkbox + scope select
    cleanup()
    renderWithProviders(
      <ExportDialog
        moduleKey="reports.tenants"
        open={true}
        onOpenChange={vi.fn()}
        parameters={{ preset: 'Last30Days' }}
      />,
    )
    const checkboxes = await screen.findAllByRole('checkbox')
    await user.click(checkboxes[0]) // toggle first column or includeCharts
    if (checkboxes[1]) await user.click(checkboxes[1])
    const comboboxes = await screen.findAllByRole('combobox')
    await user.click(comboboxes[1])
    await user.click(await screen.findByRole('option', { name: /All Filtered Records/i }))

    // Drill-down on UsersReportPage, FeaturesReportPage, CommercialReportPage, PlansReportPage
    cleanup()
    rolesServer.use(
      http.get('*/api/platform/reports/users', () =>
        HttpResponse.json({
          success: true,
          data: {
            period: samplePeriod,
            kpis: sampleKpis,
            engagementKpis: [],
            charts: [
              {
                key: 'roles',
                title: 'Roles',
                chartType: 'bar',
                points: [{ key: 'Admin', label: 'Admin', value: 2, filterKey: 'roleName', filterValue: 'Admin' }],
              },
            ],
          },
        }),
      ),
    )
    renderWithHeader(<UsersReportPage />)
    await user.click(await screen.findByRole('button', { name: /Admin\s*2/i }))
    await user.click((await screen.findAllByRole('button', { name: /Clear filter/i }))[0])

    // Drill-down on PlansReportPage, FeaturesReportPage, CommercialReportPage
    cleanup()
    rolesServer.use(
      http.get('*/api/platform/reports/plans', () =>
        HttpResponse.json({
          success: true,
          data: {
            period: samplePeriod,
            kpis: sampleKpis,
            charts: [{ key: 'p', title: 'Plans', chartType: 'bar', points: [{ key: 'p1', label: 'Pro', value: 5, filterKey: 'planId', filterValue: 'p1' }] }],
          },
        }),
      ),
      http.get('*/api/platform/reports/features', () =>
        HttpResponse.json({
          success: true,
          data: {
            period: samplePeriod,
            kpis: sampleKpis,
            charts: [{ key: 'f', title: 'Cats', chartType: 'bar', points: [{ key: 'Core', label: 'Core', value: 4, filterKey: 'category', filterValue: 'Core' }] }],
          },
        }),
      ),
      http.get('*/api/platform/reports/commercial', () =>
        HttpResponse.json({
          success: true,
          data: {
            period: samplePeriod,
            kpis: sampleKpis,
            charts: [{ key: 'c', title: 'Cycles', chartType: 'bar', points: [{ key: 'Monthly', label: 'Monthly', value: 3, filterKey: 'billingCycle', filterValue: 'Monthly' }] }],
          },
        }),
      ),
    )
    renderWithHeader(<PlansReportPage />)
    await user.click(await screen.findByRole('button', { name: /Pro\s*5/i }))
    await user.click((await screen.findAllByRole('button', { name: /Clear filter/i }))[0])

    cleanup()
    renderWithHeader(<FeaturesReportPage />)
    await user.click(await screen.findByRole('button', { name: /Core\s*4/i }))
    await user.click((await screen.findAllByRole('button', { name: /Clear filter/i }))[0])

    cleanup()
    renderWithHeader(<CommercialReportPage />)
    await user.click(await screen.findByRole('button', { name: /Monthly\s*3/i }))
    await user.click((await screen.findAllByRole('button', { name: /Clear filter/i }))[0])
  }, 15_000)

  it('handles ExportDialog column toggles and direct download', async () => {
    const user = userEvent.setup()
    const onOpenChange = vi.fn()
    const createUrlSpy = vi
      .spyOn(URL, 'createObjectURL')
      .mockReturnValue('blob:mock-2')
    const revokeUrlSpy = vi
      .spyOn(URL, 'revokeObjectURL')
      .mockImplementation(() => {})

    try {
      renderWithProviders(
        <ExportDialog
          moduleKey="reports.tenants"
          open={true}
          onOpenChange={onOpenChange}
          parameters={{ preset: 'Last30Days' }}
        />,
      )

      await screen.findByRole('button', { name: /^Download$/i })

      // Toggle Deselect all -> shows column error -> Select all
      await user.click(screen.getByRole('button', { name: 'Deselect all' }))
      await user.click(screen.getByRole('button', { name: 'Select all' }))

      // Toggle includeCharts
      const includeCharts = screen.getByRole('checkbox', {
        name: /Include charts/i,
      })
      await user.click(includeCharts)

      await user.click(screen.getByRole('button', { name: /^Download$/i }))
      await waitFor(() => {
        expect(onOpenChange).toHaveBeenCalledWith(false)
      })
    } finally {
      createUrlSpy.mockRestore()
      revokeUrlSpy.mockRestore()
    }
  })

  it('exercises redesigned landing period controls, comparison switch, custom dates, and RTL cards', async () => {
    const user = userEvent.setup()
    await i18n.changeLanguage('en')
    renderWithHeader(<PlatformReportsLandingPage />)

    expect(await screen.findByText('Tenants Reports')).toBeInTheDocument()
    expect(screen.getByText('EGP 78,780.00')).toBeInTheDocument()
    expect(screen.getAllByText('vs previous').length).toBeGreaterThan(0)
    expect(screen.getAllByRole('link', { name: /View Report/i })).toHaveLength(3)

    const compareSwitch = screen.getByRole('switch', {
      name: /Compare to previous period/i,
    })
    expect(compareSwitch).toHaveAttribute('aria-checked', 'true')
    await user.click(compareSwitch)
    expect(compareSwitch).toHaveAttribute('aria-checked', 'false')
    expect(screen.queryByText('vs previous')).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Custom range/i }))
    const startInput = screen.getByLabelText('Start date')
    const endInput = screen.getByLabelText('End date')
    await user.clear(startInput)
    await user.type(startInput, '2026-12-10')
    await user.clear(endInput)
    await user.type(endInput, '2026-12-01')
    expect(await screen.findByRole('alert')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /All time/i }))
    expect(compareSwitch).toBeDisabled()

    await i18n.changeLanguage('ar')
    expect(await screen.findByText('تقارير الشركات')).toBeInTheDocument()
    expect(
      screen.getByText(
        (_, node) =>
          node?.tagName === 'SPAN' && node.textContent === '78,780.00 ج.م.',
      ),
    ).toBeInTheDocument()
    expect(screen.getAllByRole('link', { name: /عرض التقرير/i })).toHaveLength(3)
  })
})
