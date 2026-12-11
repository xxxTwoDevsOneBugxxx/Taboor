import { beforeEach, describe, expect, it } from 'vitest'
import { HttpResponse, http } from 'msw'
import { cleanup, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { PageHeaderSlotProvider, usePageHeaderSlot } from '#/components/layout/PageHeaderSlot'
import { FeaturesPage } from '#/routes/_authenticated/_platformAdmin/features'
import { renderWithProviders } from '#/test/render-with-providers'
import { rolesServer, setMockMyPermissions } from '#/test/msw/roles-handlers'
import {
  FeatureAccessModeBadge,
  FeatureLifecycleBadge,
  FeatureOverrideStateBadge,
  GlobalStatusBadge,
} from '#/feature/features/components/FeatureStatusBadges'
import { EntitlementControl } from '#/feature/features/components/EntitlementControl'
import { GlobalFeatureFlagDialog } from '#/feature/features/components/GlobalFeatureFlagDialog'
import { PlanEntitlementsTab } from '#/feature/features/components/PlanEntitlementsTab'
import { FeatureOverrideDialog } from '#/feature/features/components/FeatureOverrideDialog'
import { RevokeOverrideDialog } from '#/feature/features/components/RevokeOverrideDialog'
import { FeatureActivityDialog } from '#/feature/features/components/FeatureActivityDialog'
import {
  getMinFutureCustomDateTime,
  isCustomDateAfterToday,
  toLocalDateTimeInputValue,
} from '#/feature/features/utils/feature-date'
import {
  featuresHandlers,
  sampleFeaturesRegistry,
  sampleOverrides,
} from '#/test/msw/features-handlers'
import i18n from '#/lib/i18n'

function TestFeaturesShell() {
  const { register } = usePageHeaderSlot()
  return (
    <div>
      <div ref={register} />
      <FeaturesPage />
    </div>
  )
}

function renderFeaturesPage() {
  return renderWithProviders(
    <PageHeaderSlotProvider>
      <TestFeaturesShell />
    </PageHeaderSlotProvider>,
  )
}

describe('Features & Entitlements Page', () => {
  beforeEach(() => {
    rolesServer.use(...featuresHandlers)
    setMockMyPermissions([
      'Platform.Features.View',
      'Platform.Features.ManageGlobalFlags',
      'Platform.Features.ManagePlanEntitlements',
      'Platform.Features.ManageTenantOverrides',
      'Platform.Features.ManageBranchOverrides',
      'Platform.Features.ViewAffectedTenants',
      'Platform.Features.ViewActivity',
      'Platform.Plans.View',
      'Platform.Tenants.View',
    ])
  })

  it('renders summary cards, global flags, plans, tenants, and branches tabs', async () => {
    const user = userEvent.setup()
    renderFeaturesPage()

    expect(await screen.findByText('Branch Management')).toBeInTheDocument()
    expect(screen.getByText('Service Management')).toBeInTheDocument()
    expect(screen.getByText('Queue Management')).toBeInTheDocument()

    // Search and clear in Global Flags tab
    const searchInput = screen.getByPlaceholderText(/Search features/i)
    await user.type(searchInput, 'Branch')
    expect(await screen.findByText('Branch Management')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Clear search' }))

    // Switch to Plans tab and toggle Service Management entitlement in the matrix
    await user.click(screen.getByRole('tab', { name: 'Plans' }))
    const svcCheckbox = (
      await screen.findAllByRole('checkbox', {
        name: /Service Management/i,
      })
    )[0]
    await user.click(svcCheckbox)
    expect(screen.getByText('1 plan(s) modified')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Save Changes' }))
    await waitFor(() =>
      expect(screen.queryByText('1 plan(s) modified')).not.toBeInTheDocument(),
    )

    // Switch to Tenants tab and open Create Tenant Override dialog
    await user.click(screen.getByRole('tab', { name: 'Tenants' }))
    expect(await screen.findByText('Cairo Care Clinic')).toBeInTheDocument()
    await user.click(
      screen.getByRole('button', { name: /Add Tenant Override/i }),
    )
    expect(
      await screen.findByText('Create Tenant Feature Override'),
    ).toBeInTheDocument()
    await user.type(
      screen.getByLabelText(/Mandatory Reason/i),
      'Enterprise trial boost',
    )
    await user.click(screen.getByRole('button', { name: 'Save Override' }))
    await waitFor(() =>
      expect(
        screen.queryByText('Create Tenant Feature Override'),
      ).not.toBeInTheDocument(),
    )

    // Switch to Branches tab
    await user.click(screen.getByRole('tab', { name: 'Branches' }))
    expect(await screen.findByText('Nasr City Branch')).toBeInTheDocument()

    // Click SummaryCards to filter across tabs
    await user.click(screen.getByRole('button', { name: /Available/i }))
    expect(await screen.findByText('Branch Management')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Planned/i }))
    expect(await screen.findByText('Queue Management')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Global Restrictions/i }))
    await user.click(screen.getByRole('button', { name: /Tenant Overrides/i }))
    expect(await screen.findByText('Cairo Care Clinic')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Branch Overrides/i }))
    expect(await screen.findByText('Nasr City Branch')).toBeInTheDocument()
  }, 15000)

  it('submits GlobalFeatureFlagDialog, RevokeOverrideDialog, and renders FeatureActivityDialog', async () => {
    const user = userEvent.setup()
    let globalClosed = false
    renderWithProviders(
      <GlobalFeatureFlagDialog
        feature={sampleFeaturesRegistry[0]}
        open
        onOpenChange={(next) => {
          if (!next) globalClosed = true
        }}
      />,
    )

    expect(await screen.findByText('Estimated Impact Preview')).toBeInTheDocument()
    const reasonBox = screen.getByLabelText(/Mandatory Reason/i)
    await user.type(reasonBox, 'Emergency platform restriction')
    await user.click(screen.getByRole('button', { name: 'Confirm Global Change' }))
    await waitFor(() => expect(globalClosed).toBe(true))

    let revokeClosed = false
    renderWithProviders(
      <RevokeOverrideDialog
        override={sampleOverrides[0]}
        open
        onOpenChange={(next) => {
          if (!next) revokeClosed = true
        }}
      />,
    )
    await user.type(screen.getByLabelText(/Revocation Reason/i), 'No longer needed')
    await user.click(screen.getByRole('button', { name: 'Revoke Override' }))
    await waitFor(() => expect(revokeClosed).toBe(true))

    renderWithProviders(
      <FeatureActivityDialog
        featureKey="Features.BranchManagement"
        featureName="Branch Management"
        open
        onOpenChange={() => {}}
      />,
    )
    expect(await screen.findByText('Feature Configuration Activity')).toBeInTheDocument()

    // Edit existing override with Disabled state + Restricted mode
    let editClosed = false
    renderWithProviders(
      <FeatureOverrideDialog
        scope="Branch"
        editingOverride={sampleOverrides[1]}
        open
        onOpenChange={(next) => {
          if (!next) editClosed = true
        }}
      />,
    )
    expect(await screen.findByText('Edit Feature Override')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Save Override' }))
    await waitFor(() => expect(editClosed).toBe(true))

    renderWithProviders(
      <div>
        <FeatureAccessModeBadge mode="Restricted" />
        <FeatureAccessModeBadge mode="FullDisable" />
        <FeatureAccessModeBadge mode="Unavailable" />
        <FeatureLifecycleBadge status="Deprecated" />
        <FeatureLifecycleBadge status="Retired" />
        <GlobalStatusBadge lifecycleStatus="Available" restrictionMode="Restricted" />
        <GlobalStatusBadge lifecycleStatus="Available" restrictionMode="FullDisable" />
        <GlobalStatusBadge lifecycleStatus="Retired" restrictionMode="None" />
        <FeatureOverrideStateBadge state="Inherit" />
      </div>,
    )
    expect(screen.getByText('Restricted Mode')).toBeInTheDocument()
    expect(screen.getAllByText('Fully Disabled').length).toBe(2)
  })

  it('supports Arabic localization and permission gating', async () => {
    await i18n.changeLanguage('ar')
    setMockMyPermissions([])
    renderFeaturesPage()

    expect(await screen.findByText('الميزات والاستحقاقات')).toBeInTheDocument()
    expect(screen.queryByText('Branch Management')).not.toBeInTheDocument()
  })

  it('paginates Global Flags client-side (10/page), omits page-size selector, and resets to page 1 on search', async () => {
    const user = userEvent.setup()
    await i18n.changeLanguage('en')

    const twelveFeatures = Array.from({ length: 12 }, (_, idx) => ({
      ...sampleFeaturesRegistry[0],
      key: `Features.Item${idx + 1}`,
      name: `Feature Item ${idx + 1}`,
      description: `Description ${idx + 1}`,
    }))

    rolesServer.use(
      http.get('*/platform/features', ({ request }) => {
        const url = new URL(request.url)
        const search = url.searchParams.get('search')?.toLowerCase() ?? ''
        const filtered = twelveFeatures.filter(
          (f) => !search || f.name.toLowerCase().includes(search),
        )
        return HttpResponse.json({ success: true, data: filtered })
      }),
    )

    renderFeaturesPage()

    expect(await screen.findByText('Feature Item 1')).toBeInTheDocument()
    expect(screen.getByText('Feature Item 10')).toBeInTheDocument()
    expect(screen.queryByText('Feature Item 11')).not.toBeInTheDocument()
    expect(screen.getByText('Showing 1–10 of 12')).toBeInTheDocument()
    expect(screen.getByText('Page 1 of 2')).toBeInTheDocument()
    expect(screen.queryByText('Rows per page:')).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Next' }))
    expect(await screen.findByText('Feature Item 11')).toBeInTheDocument()
    expect(screen.getByText('Feature Item 12')).toBeInTheDocument()
    expect(screen.queryByText('Feature Item 1')).not.toBeInTheDocument()
    expect(screen.getByText('Page 2 of 2')).toBeInTheDocument()

    const searchInput = screen.getByPlaceholderText(/Search features/i)
    await user.type(searchInput, 'Item 12')
    expect(await screen.findByText('Feature Item 12')).toBeInTheDocument()
    expect(screen.getByText('Page 1 of 1')).toBeInTheDocument()
  })

  it('paginates Tenants and Branches overrides server-side (10/page), resets to page 1 on search, and supports Arabic RTL', async () => {
    const user = userEvent.setup()
    await i18n.changeLanguage('en')

    const makeOverrides = (scope: 'Tenant' | 'Branch') =>
      Array.from({ length: 12 }, (_, idx) => ({
        ...sampleOverrides[0],
        id: `${scope.toLowerCase()}-ov-${idx + 1}`,
        scope,
        tenantName: `${scope} Clinic ${idx + 1}`,
        branchId: scope === 'Branch' ? `br-${idx + 1}` : null,
        branchName: scope === 'Branch' ? `Branch ${idx + 1}` : null,
      }))

    const allPagedOverrides = [
      ...makeOverrides('Tenant'),
      ...makeOverrides('Branch'),
    ]

    rolesServer.use(
      http.get('*/platform/features/overrides', ({ request }) => {
        const url = new URL(request.url)
        const scope = url.searchParams.get('scope')
        const search = url.searchParams.get('search')?.toLowerCase() ?? ''
        const pageNumber = Number(url.searchParams.get('pageNumber') ?? '1')
        const pageSize = Number(url.searchParams.get('pageSize') ?? '10')

        const filtered = allPagedOverrides.filter((o) => {
          if (scope && o.scope !== scope) return false
          if (search && !o.tenantName.toLowerCase().includes(search)) return false
          return true
        })

        const start = (pageNumber - 1) * pageSize
        const items = filtered.slice(start, start + pageSize)
        return HttpResponse.json({
          success: true,
          data: {
            items,
            pageNumber,
            pageSize,
            totalCount: filtered.length,
            totalPages: Math.max(1, Math.ceil(filtered.length / pageSize)),
          },
        })
      }),
    )

    renderFeaturesPage()

    await user.click(await screen.findByRole('tab', { name: 'Tenants' }))
    expect(await screen.findByText('Tenant Clinic 1')).toBeInTheDocument()
    expect(screen.getByText('Tenant Clinic 10')).toBeInTheDocument()
    expect(screen.queryByText('Tenant Clinic 11')).not.toBeInTheDocument()
    expect(screen.getByText('Showing 1–10 of 12')).toBeInTheDocument()
    expect(screen.getByText('Page 1 of 2')).toBeInTheDocument()
    expect(screen.queryByText('Rows per page:')).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Next' }))
    expect(await screen.findByText('Tenant Clinic 11')).toBeInTheDocument()
    expect(screen.getByText('Page 2 of 2')).toBeInTheDocument()

    const ovSearch = screen.getByPlaceholderText(/Search by company/i)
    await user.type(ovSearch, 'Clinic 12')
    expect(await screen.findByText('Tenant Clinic 12')).toBeInTheDocument()
    expect(screen.getByText('Page 1 of 1')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Clear search' }))
    expect(await screen.findByText('Page 1 of 2')).toBeInTheDocument()

    await i18n.changeLanguage('ar')
    await user.click(screen.getByRole('tab', { name: 'الفروع' }))
    expect(await screen.findByText('Branch Clinic 1')).toBeInTheDocument()
    expect(screen.getByText('عرض 1–10 من 12')).toBeInTheDocument()
    expect(screen.getByText('صفحة 1 من 2')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'التالي' }))
    expect(await screen.findByText('Branch Clinic 11')).toBeInTheDocument()
    expect(screen.getByText('صفحة 2 من 2')).toBeInTheDocument()
  })

  it('supports Plan Entitlements Matrix editing, pagination/filter state preservation, dependency validation, permissions, partial save/concurrency failure, and RTL', async () => {
    const user = userEvent.setup()
    await i18n.changeLanguage('en')

    const twelveMatrixFeatures = Array.from({ length: 12 }, (_, idx) => ({
      ...sampleFeaturesRegistry[0],
      key: `Features.Matrix${idx + 1}`,
      name: `Matrix Feature ${idx + 1}`,
      description: `Matrix Desc ${idx + 1}`,
      category: idx < 6 ? 'Operations' : 'Scheduling',
      categoryLabel: idx < 6 ? 'Operations' : 'Scheduling',
      lifecycleStatus: idx === 11 ? ('Planned' as const) : ('Available' as const),
      dependencies: idx === 1 ? ['Features.Matrix1'] : [],
    }))

    const plansList = [
      { id: 1, name: 'Starter', isActive: true },
      { id: 2, name: 'Growth', isActive: true },
    ]

    const planEntitlementState: Record<number, string[]> = {
      1: ['Features.Matrix1'],
      2: ['Features.Matrix1'],
    }

    rolesServer.use(
      http.get('*/platform/features', () =>
        HttpResponse.json({ success: true, data: twelveMatrixFeatures }),
      ),
      http.get('*/Plans', () =>
        HttpResponse.json({
          success: true,
          data: { items: plansList, pageNumber: 1, pageSize: 100, totalCount: 2, totalPages: 1 },
        }),
      ),
      http.get('*/platform/features/plans/:planId', ({ params }) => {
        const planId = Number(params.planId)
        const plan = plansList.find((p) => p.id === planId)!
        const entitled = planEntitlementState[planId] ?? []
        return HttpResponse.json({
          success: true,
          data: {
            planId,
            planName: plan.name,
            planIsActive: true,
            concurrencyStamp: `stamp-${planId}`,
            entitledFeatureKeys: entitled,
            features: twelveMatrixFeatures.map((f) => ({
              featureKey: f.key,
              featureName: f.name,
              categoryLabel: f.categoryLabel,
              lifecycleStatus: f.lifecycleStatus,
              isIncluded: entitled.includes(f.key),
              dependencies: f.dependencies,
            })),
          },
        })
      }),
      http.put('*/platform/features/plans/:planId', async ({ params, request }) => {
        const planId = Number(params.planId)
        if (planId === 2) {
          return HttpResponse.json(
            { success: false, message: 'Concurrency conflict on Growth' },
            { status: 409 },
          )
        }
        const body = (await request.json()) as { featureKeys: string[] }
        planEntitlementState[planId] = body.featureKeys
        return HttpResponse.json({
          success: true,
          data: {
            planId,
            planName: 'Starter',
            planIsActive: true,
            concurrencyStamp: 'stamp-1-new',
            entitledFeatureKeys: body.featureKeys,
            features: [],
          },
        })
      }),
    )

    renderFeaturesPage()
    await user.click(await screen.findByRole('tab', { name: 'Plans' }))

    // Category grouping + pagination (10/page, no page-size selector)
    expect(await screen.findByText('Matrix Feature 1')).toBeInTheDocument()
    expect(screen.getByText('Matrix Feature 10')).toBeInTheDocument()
    expect(screen.queryByText('Matrix Feature 11')).not.toBeInTheDocument()
    expect(screen.getByText('Page 1 of 2')).toBeInTheDocument()
    expect(screen.queryByText('Rows per page:')).not.toBeInTheDocument()

    // Save disabled when clean
    expect(screen.getByRole('button', { name: 'Save Changes' })).toBeDisabled()

    // Dependency validation: uncheck Matrix1 on Starter while Matrix2 depends on it
    const starterM2 = screen.getByRole('checkbox', {
      name: 'Matrix Feature 2 - Starter',
    })
    const starterM1 = screen.getByRole('checkbox', {
      name: 'Matrix Feature 1 - Starter',
    })
    await user.click(starterM2)
    await user.click(starterM1)
    expect(screen.getByRole('alert')).toHaveTextContent(/Requires prerequisite/i)
    expect(screen.getByRole('button', { name: 'Save Changes' })).toBeDisabled()
    await user.click(starterM1) // re-check Matrix1 to satisfy dependency

    // Edit Growth on page 1, navigate to page 2 -> Planned feature is disabled, unsaved edit preserved
    const growthM2 = screen.getByRole('checkbox', {
      name: 'Matrix Feature 2 - Growth',
    })
    await user.click(growthM2)
    expect(screen.getByText('2 plan(s) modified')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Next' }))
    expect(await screen.findByText('Matrix Feature 12')).toBeInTheDocument()
    const plannedLock = screen.getByRole('img', {
      name: /Matrix Feature 12 - Starter/i,
    })
    expect(plannedLock).toHaveClass('cursor-not-allowed')
    expect(
      screen.queryByRole('checkbox', { name: 'Matrix Feature 12 - Starter' }),
    ).not.toBeInTheDocument()
    expect(screen.getByText('2 plan(s) modified')).toBeInTheDocument()

    // Partial save failure (Starter succeeds, Growth returns 409 conflict and preserves its unsaved edit)
    await user.click(screen.getByRole('button', { name: 'Save Changes' }))
    expect(await screen.findByRole('alert')).toHaveTextContent(/Concurrency conflict on Growth/i)
    expect(screen.getByText('1 plan(s) modified')).toBeInTheDocument()

    // Accidental tab-switch guard opens confirmation dialog (Stay keeps edits, Leave discards & switches)
    await user.click(screen.getByRole('tab', { name: 'Global Flags' }))
    expect(await screen.findByText('Unsaved Entitlement Changes')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Stay & Keep Editing' }))

    // Discard changes clears dirty state
    await user.click(screen.getByRole('button', { name: 'Discard Changes' }))
    expect(screen.queryByText('1 plan(s) modified')).not.toBeInTheDocument()

    // Re-dirty and test "Discard & Leave" path
    await user.click(screen.getByRole('button', { name: 'Previous' }))
    await user.click(screen.getByRole('checkbox', { name: 'Matrix Feature 2 - Growth' }))
    await user.click(screen.getByRole('tab', { name: 'Global Flags' }))
    await user.click(await screen.findByRole('button', { name: 'Discard & Leave' }))
    expect(await screen.findByText('Matrix Feature 1')).toBeInTheDocument()
    await user.click(screen.getByRole('tab', { name: 'Plans' }))
    await user.click(await screen.findByRole('button', { name: 'Next' }))

    // Arabic RTL localization (Planned -> لم تُطوّر بعد)
    await i18n.changeLanguage('ar')
    expect(await screen.findByText('صفحة 2 من 2')).toBeInTheDocument()
    expect(screen.getAllByText('لم تُطوّر بعد').length).toBeGreaterThan(0)
    expect(screen.queryByText('مخططة')).not.toBeInTheDocument()

    // Permission restriction: without ManagePlanEntitlements, Available checkbox is disabled (distinct from lock icon on Planned)
    cleanup()
    setMockMyPermissions(['Platform.Features.View'])
    renderFeaturesPage()
    await user.click(await screen.findByRole('tab', { name: 'الباقات' }))
    await user.click(await screen.findByRole('button', { name: 'التالي' }))
    const readOnlyCb = await screen.findByRole('checkbox', {
      name: 'Matrix Feature 11 - Starter',
    })
    expect(readOnlyCb).toHaveAttribute('aria-disabled', 'true')
    expect(
      screen.getByRole('img', { name: /Matrix Feature 12 - Starter/i }),
    ).toBeInTheDocument()

    // Single-plan editor (fixedPlanId) also renders lock icon for Planned and checkbox for Available
    cleanup()
    renderWithProviders(<PlanEntitlementsTab fixedPlanId={1} />)
    expect(
      await screen.findByRole('img', { name: /Matrix Feature 12/i }),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('checkbox', { name: 'Matrix Feature 1' }),
    ).toBeInTheDocument()

    // EntitlementControl Retired & Deprecated branches
    cleanup()
    await i18n.changeLanguage('en')
    renderWithProviders(
      <div>
        <EntitlementControl
          featureName="Retired Feat"
          lifecycleStatus="Retired"
          checked={false}
          originallyIncluded={false}
          canManage
          onCheckedChange={() => {}}
        />
        <EntitlementControl
          featureName="Deprecated New"
          lifecycleStatus="Deprecated"
          checked={false}
          originallyIncluded={false}
          canManage
          onCheckedChange={() => {}}
        />
      </div>,
    )
    expect(screen.getByRole('img', { name: /Retired Feat/i })).toBeInTheDocument()
    expect(
      screen.getByRole('checkbox', { name: 'Deprecated New' }),
    ).toHaveAttribute('aria-disabled', 'true')
  })

  it('filters Global Flags via summary cards and handles matrix search/empty state', async () => {
    const user = userEvent.setup()
    await i18n.changeLanguage('en')
    renderFeaturesPage()

    expect(await screen.findByText('Branch Management')).toBeInTheDocument()

    // Click summary cards to filter Global Flags & switch tabs
    await user.click(screen.getByRole('button', { name: /Available/i }))
    await user.click(screen.getByRole('button', { name: /Planned/i }))
    await user.click(screen.getByRole('button', { name: /Global Restrictions/i }))
    await user.click(screen.getByRole('button', { name: /Total Features/i }))
    await user.click(screen.getByRole('button', { name: /Tenant Overrides/i }))
    expect(await screen.findByText('Cairo Care Clinic')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Branch Overrides/i }))
    const addBranchBtn = await screen.findByRole('button', {
      name: /Add Branch Override/i,
    })
    expect(addBranchBtn).toBeInTheDocument()

    // Add Branch Override modal only lists companies that have branches (branchesCount > 0)
    await user.click(addBranchBtn)
    expect(
      await screen.findByText('Create Branch Feature Override'),
    ).toBeInTheDocument()
    const branchModal = screen.getByRole('dialog')
    const companyCombo = await waitFor(() => {
      const match = Array.from(
        branchModal.querySelectorAll('[role="combobox"]'),
      ).find((el) => el.textContent.includes('Al-Amal Medical Center'))
      expect(match).toBeTruthy()
      return match!
    })
    await user.click(companyCombo)
    expect(
      await screen.findByRole('option', { name: 'Al-Amal Medical Center' }),
    ).toBeInTheDocument()
    expect(
      screen.queryByRole('option', { name: 'Nile Retail Co' }),
    ).not.toBeInTheDocument()
    await user.click(screen.getByRole('option', { name: 'Al-Amal Medical Center' }))

    // Feature dropdown displays Service Management (supportsBranchOverride) and excludes Planned/tenant-only features
    const featureCombo = await waitFor(() => {
      const match = Array.from(
        branchModal.querySelectorAll('[role="combobox"]'),
      ).find((el) => el.textContent.includes('Service Management'))
      expect(match).toBeTruthy()
      return match!
    })
    await user.click(featureCombo)
    expect(
      await screen.findByRole('option', { name: 'Service Management' }),
    ).toBeInTheDocument()
    expect(
      screen.queryByRole('option', { name: 'Branch Management' }),
    ).not.toBeInTheDocument()
    expect(
      screen.queryByRole('option', { name: 'Queue Management' }),
    ).not.toBeInTheDocument()
    await user.click(screen.getByRole('option', { name: 'Service Management' }))

    // Custom expiration date rejects today and past dates (min = tomorrow 00:00)
    await user.click(screen.getByRole('button', { name: 'Custom' }))
    const dateInput = branchModal.querySelector('input[type="datetime-local"]') as HTMLInputElement
    expect(dateInput).toBeTruthy()
    const now = new Date()
    const pad = (n: number) => String(n).padStart(2, '0')
    const todayIso = `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}T23:59`
    const tomorrow = new Date(now)
    tomorrow.setHours(0, 0, 0, 0)
    tomorrow.setDate(tomorrow.getDate() + 1)
    const minExpected = `${tomorrow.getFullYear()}-${pad(tomorrow.getMonth() + 1)}-${pad(tomorrow.getDate())}T00:00`
    expect(dateInput).toHaveAttribute('min', minExpected)

    await user.type(dateInput, todayIso)
    expect(
      await screen.findByText('Expiration date must be after today.'),
    ).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Save Override' })).toBeDisabled()

    await user.click(screen.getByRole('button', { name: '14 days' }))

    // Submit branch override
    await user.type(
      screen.getByPlaceholderText(/Explain why this override is needed/i),
      'Enable services for branch',
    )
    await user.click(screen.getByRole('button', { name: 'Save Override' }))
    await waitFor(() =>
      expect(
        screen.queryByText('Create Branch Feature Override'),
      ).not.toBeInTheDocument(),
    )

    // Verify global restriction hides Service Management from Enabled branch overrides and shows localized empty state
    rolesServer.use(
      http.get('*/platform/features', () =>
        HttpResponse.json({
          success: true,
          data: sampleFeaturesRegistry.map((f) =>
            f.key === 'Features.ServiceManagement'
              ? { ...f, globalIsEnabled: false, globalRestrictionMode: 'FullDisable' }
              : f,
          ),
        }),
      ),
    )
    await user.click(addBranchBtn)
    expect(
      await screen.findByText('Create Branch Feature Override'),
    ).toBeInTheDocument()
    const emptyModal = screen.getByRole('dialog')
    const emptyFeatureCombo = emptyModal.querySelectorAll('[role="combobox"]')[2]
    await user.click(emptyFeatureCombo)
    expect(
      await screen.findByText('No eligible features available for this selection.'),
    ).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Cancel' }))

    // Matrix search -> empty state -> clear search
    await user.click(screen.getByRole('tab', { name: 'Plans' }))
    const matrixSearch = await screen.findByPlaceholderText(/Search features/i)
    await user.type(matrixSearch, 'NonExistentFeatureXYZ')
    expect(
      await screen.findByText('No features match the current filters.'),
    ).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Clear search' }))
    expect(await screen.findByText('Branch Management')).toBeInTheDocument()

    // Matrix category & lifecycle filter selects
    const comboboxes = screen.getAllByRole('combobox')
    await user.click(comboboxes[0])
    await user.click(await screen.findByRole('option', { name: 'Operations' }))
    await user.click(comboboxes[1])
    await user.click(await screen.findByRole('option', { name: 'Available' }))
    expect(screen.getByText('Branch Management')).toBeInTheDocument()
    expect(screen.queryByText('Queue Management')).not.toBeInTheDocument()
  })

  it('converts UTC override expiresAt to local datetime-local on edit and enforces tomorrow minimum in GlobalFeatureFlagDialog', async () => {
    const user = userEvent.setup()
    const utcExpiresAt = new Date(Date.now() + 3 * 24 * 60 * 60 * 1000).toISOString()
    const expectedLocal = toLocalDateTimeInputValue(utcExpiresAt)
    const minExpected = getMinFutureCustomDateTime()

    expect(isCustomDateAfterToday(minExpected)).toBe(true)

    renderWithProviders(
      <FeatureOverrideDialog
        scope="Branch"
        editingOverride={{
          ...sampleOverrides[0],
          scope: 'Branch',
          branchId: 'branch-1',
          branchName: 'Main Branch',
          expiresAt: utcExpiresAt,
        }}
        open={true}
        onOpenChange={() => {}}
      />,
    )

    const editDialog = await screen.findByRole('dialog')
    const editDateInput = editDialog.querySelector(
      'input[type="datetime-local"]',
    ) as HTMLInputElement
    expect(editDateInput).toBeTruthy()
    expect(editDateInput.value).toBe(expectedLocal)
    expect(editDateInput).toHaveAttribute('min', minExpected)

    cleanup()

    renderWithProviders(
      <GlobalFeatureFlagDialog
        feature={sampleFeaturesRegistry[0]}
        open={true}
        onOpenChange={() => {}}
      />,
    )

    await user.click(await screen.findByRole('button', { name: 'Custom' }))
    const globalDateInput = document.querySelector(
      '#global-expires-at',
    ) as HTMLInputElement
    expect(globalDateInput).toBeTruthy()
    expect(globalDateInput).toHaveAttribute('min', minExpected)

    await user.type(
      document.querySelector('#global-reason') as HTMLTextAreaElement,
      'Temporary maintenance',
    )
    const now = new Date()
    const pad = (n: number) => String(n).padStart(2, '0')
    const todayIso = `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}T23:59`
    await user.type(globalDateInput, todayIso)
    expect(
      await screen.findByText('Expiration date must be after today.'),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: 'Confirm Global Change' }),
    ).toBeDisabled()
    await user.click(screen.getByRole('button', { name: '7 days' }))
    expect(
      screen.getByRole('button', { name: 'Confirm Global Change' }),
    ).toBeEnabled()
  })

  it('uses server-side hasBranchesOnly filter only for Branch Override creation and preserves Tenant Override selector', async () => {
    const user = userEvent.setup()
    const recordedUrls: string[] = []
    rolesServer.use(
      http.get('*/api/Tenants', ({ request }) => {
        recordedUrls.push(request.url)
        const url = new URL(request.url)
        const hasBranchesOnly = url.searchParams.get('hasBranchesOnly') === 'true'
        const items = hasBranchesOnly
          ? [
              {
                id: 't-c',
                name: 'Tenant C Active Branch',
                slug: 'tenant-c',
                logoUrl: null,
                category: 'Retail',
                creationSource: 'PlatformAdmin',
                contactEmail: 'c@co.eg',
                contactPhone: '01000000003',
                status: 'Active',
                isDeleted: false,
                deletedAt: null,
                createdAt: '2026-12-01T00:00:00Z',
                ownerName: null,
                additionalOwnersCount: 0,
                ownerEmail: null,
                ownerPhone: null,
                branchesCount: null,
                membersCount: null,
                planId: null,
                planName: null,
                planPrice: null,
                currency: null,
                billingCycle: null,
                subscriptionStatus: null,
                subscriptionStartDate: null,
                subscriptionEndDate: null,
                autoRenew: false,
                concurrencyStamp: 's-c',
              },
            ]
          : [
              {
                id: 't-a',
                name: 'Tenant A No Branch',
                slug: 'tenant-a',
                logoUrl: null,
                category: 'Retail',
                creationSource: 'PlatformAdmin',
                contactEmail: 'a@co.eg',
                contactPhone: '01000000001',
                status: 'Active',
                isDeleted: false,
                deletedAt: null,
                createdAt: '2026-12-01T00:00:00Z',
                ownerName: null,
                additionalOwnersCount: 0,
                ownerEmail: null,
                ownerPhone: null,
                branchesCount: 0,
                membersCount: 0,
                planId: null,
                planName: null,
                planPrice: null,
                currency: null,
                billingCycle: null,
                subscriptionStatus: null,
                subscriptionStartDate: null,
                subscriptionEndDate: null,
                autoRenew: false,
                concurrencyStamp: 's-a',
              },
              {
                id: 't-c',
                name: 'Tenant C Active Branch',
                slug: 'tenant-c',
                logoUrl: null,
                category: 'Retail',
                creationSource: 'PlatformAdmin',
                contactEmail: 'c@co.eg',
                contactPhone: '01000000003',
                status: 'Active',
                isDeleted: false,
                deletedAt: null,
                createdAt: '2026-12-01T00:00:00Z',
                ownerName: null,
                additionalOwnersCount: 0,
                ownerEmail: null,
                ownerPhone: null,
                branchesCount: 1,
                membersCount: 1,
                planId: null,
                planName: null,
                planPrice: null,
                currency: null,
                billingCycle: null,
                subscriptionStatus: null,
                subscriptionStartDate: null,
                subscriptionEndDate: null,
                autoRenew: false,
                concurrencyStamp: 's-c',
              },
            ]
        return HttpResponse.json({
          success: true,
          data: items,
          pagination: {
            pageNumber: 1,
            pageSize: 50,
            totalCount: items.length,
            totalPages: 1,
            hasPreviousPage: false,
            hasNextPage: false,
          },
        })
      }),
    )

    renderWithProviders(
      <FeatureOverrideDialog scope="Branch" open={true} onOpenChange={() => {}} />,
    )

    const branchDialog = await screen.findByRole('dialog')
    const branchTenantTrigger = branchDialog.querySelectorAll('[role="combobox"]')[0]
    await waitFor(() =>
      expect(recordedUrls.some((u) => u.includes('hasBranchesOnly=true'))).toBe(true),
    )
    await user.click(branchTenantTrigger)
    expect(
      await screen.findByRole('option', { name: 'Tenant C Active Branch' }),
    ).toBeInTheDocument()
    expect(
      screen.queryByRole('option', { name: 'Tenant A No Branch' }),
    ).not.toBeInTheDocument()

    cleanup()
    recordedUrls.length = 0

    renderWithProviders(
      <FeatureOverrideDialog scope="Tenant" open={true} onOpenChange={() => {}} />,
    )

    const tenantDialog = await screen.findByRole('dialog')
    const tenantTrigger = tenantDialog.querySelectorAll('[role="combobox"]')[0]
    await waitFor(() => expect(recordedUrls.length).toBeGreaterThan(0))
    expect(recordedUrls.every((u) => !u.includes('hasBranchesOnly=true'))).toBe(true)
    await user.click(tenantTrigger)
    expect(
      await screen.findByRole('option', { name: 'Tenant A No Branch' }),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('option', { name: 'Tenant C Active Branch' }),
    ).toBeInTheDocument()
  })

  it('refetches localized overrides and updates feature names and reasons immediately on language switch without refresh', async () => {
    const user = userEvent.setup()
    await i18n.changeLanguage('ar')

    rolesServer.use(
      http.get('*/api/platform/features/overrides', ({ request }) => {
        const lang = request.headers.get('accept-language') ?? 'en'
        const isAr = lang.toLowerCase().startsWith('ar')
        return HttpResponse.json({
          success: true,
          data: {
            items: [
              {
                ...sampleOverrides[1],
                featureName: isAr ? 'إدارة الخدمات' : 'Service Management',
                effectiveReasonMessage: isAr
                  ? 'هذه الميزة مقيدة حالياً لهذا الفرع.'
                  : 'This feature is currently restricted for this branch.',
              },
            ],
            pageNumber: 1,
            pageSize: 10,
            totalCount: 1,
            totalPages: 1,
            hasPreviousPage: false,
            hasNextPage: false,
          },
        })
      }),
    )

    renderFeaturesPage()

    await user.click(await screen.findByRole('tab', { name: 'الفروع' }))
    expect(await screen.findByText('إدارة الخدمات')).toBeInTheDocument()
    expect(
      screen.getByText('هذه الميزة مقيدة حالياً لهذا الفرع.'),
    ).toBeInTheDocument()
    expect(screen.getByText('Cairo Care Clinic')).toBeInTheDocument()
    expect(screen.getByText('Nasr City Branch')).toBeInTheDocument()

    // Switch language to English without remounting or refreshing
    await i18n.changeLanguage('en')

    expect(await screen.findByText('Service Management')).toBeInTheDocument()
    expect(
      screen.getByText('This feature is currently restricted for this branch.'),
    ).toBeInTheDocument()
    expect(screen.queryByText('إدارة الخدمات')).not.toBeInTheDocument()
    expect(screen.getByText('Cairo Care Clinic')).toBeInTheDocument()
    expect(screen.getByText('Nasr City Branch')).toBeInTheDocument()
  })
})
