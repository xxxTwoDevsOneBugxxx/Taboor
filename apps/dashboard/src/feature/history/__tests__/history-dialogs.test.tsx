import { describe, expect, it, vi } from 'vitest'
import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { HttpResponse, http } from 'msw'
import type * as ReactRouterModule from '@tanstack/react-router'
import { HistoryChangeList } from '../components/HistoryChangeList'
import { HistoryDetailDialog } from '../components/HistoryDetailDialog'
import { RoleDetailDialog } from '#/feature/roles/components/RoleDetailDialog'
import i18n from '#/lib/i18n'
import {
  getRecordedViewRequests,
  setMockHistorySensitive,
} from '#/test/msw/history-handlers'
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

describe('HistoryDetailDialog, HistoryChangeList, and RoleDetailDialog Activity', () => {
  it('shows typed field changes and sensitive metadata when allowed', async () => {
    setMockHistorySensitive(true)
    renderWithProviders(
      <HistoryDetailDialog
        historyId="hist-1"
        open={true}
        onOpenChange={() => {}}
      />,
    )

    expect(await screen.findByText('Updated plan details')).toBeInTheDocument()
    expect(screen.getByText('Monthly Price')).toBeInTheDocument()
    expect(screen.getByText('100')).toBeInTheDocument()
    expect(screen.getByText('199')).toBeInTheDocument()
    expect(screen.getByText('127.0.0.1')).toBeInTheDocument()
    expect(screen.getByText('Open Resource')).toBeInTheDocument()
    expect(screen.getByText(/Retained indefinitely/i)).toBeInTheDocument()
  })

  it('hides technical metadata when sensitive data permission is absent and shows expiration for views', async () => {
    setMockHistorySensitive(false)
    const { rerender } = renderWithProviders(
      <HistoryDetailDialog
        historyId="hist-1"
        open={true}
        onOpenChange={() => {}}
      />,
    )

    expect(
      await screen.findByText(/Technical metadata is restricted/i),
    ).toBeInTheDocument()
    expect(screen.queryByText('127.0.0.1')).not.toBeInTheDocument()

    setMockHistorySensitive(true)
    rerender(
      <HistoryDetailDialog
        historyId="hist-3"
        open={true}
        onOpenChange={() => {}}
      />,
    )
    expect(await screen.findByText('Viewed role details')).toBeInTheDocument()
    expect(screen.getByText(/Expires on/i)).toBeInTheDocument()
  })

  it('handles detail fetch error and retry', async () => {
    const user = userEvent.setup()
    let fail = true
    rolesServer.use(
      http.get('*/api/platform/history/:id', () => {
        if (fail) {
          return HttpResponse.json(
            { success: false, message: 'Server error' },
            { status: 500 },
          )
        }
        return HttpResponse.json({
          success: true,
          data: {
            id: 'hist-err',
            createdAt: new Date().toISOString(),
            actorUserId: 'u-1',
            actorDisplayName: 'Admin',
            actorEmail: null,
            eventKey: 'plans.updated',
            actionKey: 'update',
            moduleKey: 'plans',
            actionLabel: 'Update',
            eventTitle: 'Recovered event',
            moduleLabel: 'Plans Management',
            entityType: 'Plan',
            entityId: '1',
            resourceName: 'Starter',
            targetUserId: null,
            tenantId: null,
            branchId: null,
            scope: 'Platform',
            scopeLabel: 'Platform',
            outcome: 'Success',
            outcomeLabel: 'Success',
            reason: 'Manual adjustment',
            canNavigateToResource: false,
            resourceRoute: null,
            hasChanges: false,
            changeCount: 0,
            canViewSensitiveData: true,
            ipAddress: null,
            userAgent: null,
            correlationId: null,
            retentionExpiresAt: null,
            retentionPolicyVersion: 1,
            changes: [],
            metadata: { Source: 'API' },
          },
        })
      }),
    )

    renderWithProviders(
      <HistoryDetailDialog
        historyId="hist-err"
        open={true}
        onOpenChange={() => {}}
      />,
    )

    expect(
      await screen.findByText('Unable to load history'),
    ).toBeInTheDocument()
    fail = false
    await user.click(screen.getByRole('button', { name: 'Retry' }))
    expect(await screen.findByText('Recovered event')).toBeInTheDocument()
    expect(screen.getByText('Manual adjustment')).toBeInTheDocument()
  })

  it('renders HistoryChangeList empty state and RTL sensitive field', async () => {
    await i18n.changeLanguage('ar')
    const { rerender } = renderWithProviders(
      <HistoryChangeList changes={[]} emptyMessage="No changes recorded" />,
    )
    expect(screen.getByText('No changes recorded')).toBeInTheDocument()

    rerender(
      <HistoryChangeList
        changes={[
          {
            fieldKey: 'email',
            fieldLabel: 'البريد الإلكتروني',
            previousValue: null,
            newValue: '••••••',
            valueType: 'sensitive',
            isSensitive: true,
          },
        ]}
      />,
    )
    expect(screen.getByText('البريد الإلكتروني')).toBeInTheDocument()
    expect(screen.getByText('••••••')).toBeInTheDocument()
  })

  it('renders RoleDetailDialog Activity tab and records intentional role view', async () => {
    const user = userEvent.setup()
    renderWithProviders(
      <RoleDetailDialog
        open={true}
        onOpenChange={() => {}}
        role={{
          id: 'role-1',
          name: 'Support Lead',
          description: 'Lead support',
          isActive: true,
          isSystemRole: false,
          assignedUsersCount: 2,
          permissionsCount: 3,
          createdAt: new Date().toISOString(),
          updatedAt: null,
        }}
      />,
    )

    await waitFor(() => {
      const views = getRecordedViewRequests()
      expect(views.some((v) => v.moduleKey === 'roles')).toBe(true)
    })

    const activityTab = await screen.findByText('Activity')
    await user.click(activityTab)

    expect(await screen.findByText('Updated role')).toBeInTheDocument()
    expect(screen.getByText('Taboor Admin')).toBeInTheDocument()
    expect(screen.getAllByText('Support Lead').length).toBeGreaterThanOrEqual(1)
  })

  it('expands HistoryDetailDialog width for large payloads and formats JSON changes', async () => {
    await i18n.changeLanguage('en')
    setMockHistorySensitive(true)
    rolesServer.use(
      http.get('*/api/platform/history/:id', () =>
        HttpResponse.json({
          success: true,
          data: {
            id: 'hist-large',
            createdAt: new Date().toISOString(),
            actorUserId: 'u-1',
            actorDisplayName: 'Admin',
            actorEmail: 'admin@taboor.sa',
            eventKey: 'plans.entitlements.updated',
            actionKey: 'update',
            moduleKey: 'features',
            actionLabel: 'Update',
            eventTitle: 'Updated plan entitlements',
            moduleLabel: 'Features & Entitlements',
            entityType: 'Plan',
            entityId: '1',
            resourceName: 'Pro Plan',
            targetUserId: null,
            tenantId: null,
            branchId: null,
            scope: 'Platform',
            scopeLabel: 'Platform',
            outcome: 'Success',
            outcomeLabel: 'Success',
            reason: null,
            canNavigateToResource: false,
            resourceRoute: null,
            hasChanges: true,
            changeCount: 1,
            canViewSensitiveData: true,
            ipAddress: '127.0.0.1',
            userAgent: 'Vitest',
            correlationId: 'corr-large',
            retentionExpiresAt: null,
            retentionPolicyVersion: 1,
            changes: [
              {
                fieldKey: 'entitlements',
                fieldLabel: 'Entitlements',
                previousValue: '{"Features.BranchManagement":true}',
                newValue:
                  '{"Features.BranchManagement":true,"Features.ServiceManagement":true,"Features.StaffManagement":true}',
                valueType: 'json',
                isSensitive: false,
              },
            ],
            metadata: null,
          },
        }),
      ),
    )

    renderWithProviders(
      <HistoryDetailDialog
        historyId="hist-large"
        open={true}
        onOpenChange={() => {}}
      />,
    )

    expect(
      await screen.findByText('Updated plan entitlements'),
    ).toBeInTheDocument()
    const dialog = screen.getByRole('dialog')
    expect(dialog.className).toContain('980px')
    expect(
      screen.getByText(/"Features\.ServiceManagement": true/),
    ).toBeInTheDocument()
  })
})
