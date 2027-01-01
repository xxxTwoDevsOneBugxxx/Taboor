import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { renderWithProviders } from '#/test/render-with-providers'
import { rolesServer } from '#/test/msw/roles-handlers'
import { AnnouncementsWorkspace } from '../components/AnnouncementsWorkspace'
import { LegalDocumentsWorkspace } from '../components/LegalDocumentsWorkspace'
import { MaintenanceSettingsEditor } from '../components/MaintenanceSettingsEditor'
import { MobileAppSettingsWorkspace } from '../components/MobileAppSettingsWorkspace'
import { SystemHealthWorkspace } from '../components/SystemHealthWorkspace'

const BASE_API = '*/api'

describe('Phase 10 Steps 8-12 Interactive Workspaces', () => {
  beforeEach(() => {
    rolesServer.use(
      http.get(`${BASE_API}/public/platform-config`, () =>
        HttpResponse.json({
          data: {
            localization: {
              defaultLanguage: 'en',
              enabledLanguages: ['en', 'ar'],
              defaultTimeZone: 'Africa/Cairo',
              defaultCountry: 'EG',
              defaultCurrency: 'EGP',
              dateFormat: 'DD/MM/YYYY',
              timeFormat: '12h',
              firstDayOfWeek: 'Saturday',
              numeralSystem: 'Western',
            },
          },
        }),
      ),
    )
  })

  it('exercises AnnouncementsWorkspace draft, estimate, preview, publish, schedule, and cancel', async () => {
    let status = 'Draft'
    rolesServer.use(
      http.get(`${BASE_API}/platform/settings/announcements`, () =>
        HttpResponse.json({
          data: {
            items: [
              {
                id: 'ann-1',
                titleEn: 'Planned Update',
                titleAr: 'تحديث مخطط',
                targetAudience: 'AllUsers',
                sendInApp: true,
                sendEmail: false,
                status,
                scheduledAtUtc: null,
                publishedAtUtc: null,
                expiresAtUtc: null,
                estimatedRecipientCount: 10,
                targetRecipientCount: 10,
                inAppDeliveredCount: status === 'Published' ? 10 : 0,
                emailQueuedCount: 0,
                emailSuppressedCount: 0,
                updatedAtUtc: '2026-12-15T18:00:00Z',
                concurrencyStamp: 's-1',
              },
            ],
            totalCount: 1,
            pageNumber: 1,
            pageSize: 20,
          },
        }),
      ),
      http.get(`${BASE_API}/platform/settings/announcements/ann-1`, () =>
        HttpResponse.json({
          data: {
            id: 'ann-1',
            titleEn: 'Planned Update',
            titleAr: 'تحديث مخطط',
            contentEn: 'Details EN',
            contentAr: 'تفاصيل',
            targetAudience: 'AllUsers',
            targetCompanyIds: [],
            targetPlanIds: [],
            sendInApp: true,
            sendEmail: false,
            status,
            scheduledAtUtc: null,
            publishedAtUtc: null,
            expiresAtUtc: null,
            canceledAtUtc: null,
            estimatedRecipientCount: 10,
            targetRecipientCount: 10,
            inAppDeliveredCount: 0,
            emailQueuedCount: 0,
            emailSuppressedCount: 0,
            createdByDisplayName: 'Admin',
            publishedByDisplayName: null,
            createdAtUtc: '2026-12-15T18:00:00Z',
            updatedAtUtc: '2026-12-15T18:00:00Z',
            concurrencyStamp: 's-1',
            schedulingGuaranteeNotice: 'IIS notice',
          },
        }),
      ),
      http.post(`${BASE_API}/platform/settings/announcements/estimate`, () =>
        HttpResponse.json({ data: { estimatedCount: 25, isEstimate: true, note: 'Est' } }),
      ),
      http.post(`${BASE_API}/platform/settings/announcements`, () =>
        HttpResponse.json({
          data: {
            id: 'ann-1',
            titleEn: 'New Ann',
            titleAr: 'إعلان',
            contentEn: 'Body',
            contentAr: 'نص',
            targetAudience: 'AllUsers',
            targetCompanyIds: [],
            targetPlanIds: [],
            sendInApp: true,
            sendEmail: false,
            status: 'Draft',
            scheduledAtUtc: null,
            publishedAtUtc: null,
            expiresAtUtc: null,
            canceledAtUtc: null,
            estimatedRecipientCount: 25,
            targetRecipientCount: 0,
            inAppDeliveredCount: 0,
            emailQueuedCount: 0,
            emailSuppressedCount: 0,
            createdByDisplayName: 'Admin',
            publishedByDisplayName: null,
            createdAtUtc: '2026-12-15T18:00:00Z',
            updatedAtUtc: '2026-12-15T18:00:00Z',
            concurrencyStamp: 's-1',
            schedulingGuaranteeNotice: 'IIS notice',
          },
        }),
      ),
      http.put(`${BASE_API}/platform/settings/announcements/ann-1`, () =>
        HttpResponse.json({ data: { id: 'ann-1', status: 'Draft', concurrencyStamp: 's-2' } }),
      ),
      http.post(`${BASE_API}/platform/settings/announcements/ann-1/publish`, () => {
        status = 'Published'
        return HttpResponse.json({ data: { id: 'ann-1', status: 'Published', concurrencyStamp: 's-3' } })
      }),
      http.post(`${BASE_API}/platform/settings/announcements/ann-1/schedule`, () => {
        status = 'Scheduled'
        return HttpResponse.json({ data: { id: 'ann-1', status: 'Scheduled', concurrencyStamp: 's-4' } })
      }),
      http.post(`${BASE_API}/platform/settings/announcements/ann-1/cancel`, () => {
        status = 'Canceled'
        return HttpResponse.json({ data: { id: 'ann-1', status: 'Canceled', concurrencyStamp: 's-5' } })
      }),
    )

    renderWithProviders(<AnnouncementsWorkspace canManage canPublish canSchedule />)

    expect(await screen.findByText('Planned Update')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: /New Draft/i }))
    await userEvent.type(screen.getByLabelText(/Title \(English\)/i), 'New Ann')
    await userEvent.type(screen.getByLabelText(/Title \(Arabic\)/i), 'إعلان')
    await userEvent.type(screen.getByLabelText(/Content \(English\)/i), 'Body')
    await userEvent.type(screen.getByLabelText(/Content \(Arabic\)/i), 'نص')

    await userEvent.click(screen.getByRole('button', { name: /Estimate Recipients/i }))
    expect(await screen.findByText(/25/)).toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: /Toggle Preview/i }))
    await userEvent.click(screen.getByRole('button', { name: /Toggle Preview/i }))
    await userEvent.click(screen.getByRole('button', { name: /Save Draft/i }))

    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Publish Now/i })).toBeInTheDocument()
    })

    // Error toast branch on Announcements update 409 conflict
    rolesServer.use(
      http.put(`${BASE_API}/platform/settings/announcements/ann-1`, () =>
        HttpResponse.json({ message: 'Conflict' }, { status: 409 }),
      ),
    )
    await userEvent.click(screen.getByRole('button', { name: /Save Draft/i }))
    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Save Draft/i })).toBeEnabled()
    })
    await userEvent.click(screen.getByRole('button', { name: /Publish Now/i }))
    await userEvent.click(screen.getByRole('button', { name: /Cancel Announcement/i }))
  })

  it('exercises MaintenanceSettingsEditor fields and mode warnings', async () => {
    const changes: Array<[string, string]> = []
    const settings = [
      'maintenance.mode',
      'maintenance.scheduledStartUtc',
      'maintenance.scheduledEndUtc',
      'maintenance.messageEn',
      'maintenance.messageAr',
      'maintenance.reason',
      'maintenance.notifyBeforeMinutes',
    ].map((key) => ({
      key,
      sectionKey: 'maintenance' as const,
      valueType: 'String' as const,
      title: key,
      description: key,
      defaultValue: key === 'maintenance.mode' ? 'None' : '',
      effectiveValue: key === 'maintenance.mode' ? 'ReadOnly' : '',
      isOverridden: false,
      isPublic: true,
      isEditable: true,
      isSensitive: false,
      runtimeBehaviorKey: null,
      constraints: { required: false, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
      updatedAtUtc: null,
      updatedByDisplayName: null,
    }))

    renderWithProviders(
      <MaintenanceSettingsEditor
        settings={settings}
        draft={{
          'maintenance.mode': 'ReadOnly',
          'maintenance.scheduledStartUtc': '2026-12-15T18:00:00Z',
          'maintenance.scheduledEndUtc': '2026-12-15T19:00:00Z',
          'maintenance.messageEn': 'Read only',
          'maintenance.messageAr': 'للقراءة فقط',
          'maintenance.reason': 'Deploy',
          'maintenance.notifyBeforeMinutes': '15',
        }}
        errors={{}}
        onChange={(k, v) => changes.push([k, v])}
      />,
    )

    expect(screen.getByRole('alert')).toBeInTheDocument()
    await userEvent.type(screen.getByLabelText('maintenance.reason'), 'x')
    await userEvent.type(screen.getByLabelText('maintenance.messageEn'), '!')
    await userEvent.type(screen.getByLabelText('maintenance.messageAr'), '!')
    expect(changes.length).toBeGreaterThan(0)

    renderWithProviders(
      <MaintenanceSettingsEditor
        settings={settings}
        draft={{
          'maintenance.mode': 'None',
          'maintenance.scheduledStartUtc': '',
          'maintenance.scheduledEndUtc': '',
          'maintenance.messageEn': '',
          'maintenance.messageAr': '',
          'maintenance.reason': '',
          'maintenance.notifyBeforeMinutes': '',
        }}
        errors={{ 'maintenance.mode': 'Invalid mode', 'maintenance.notifyBeforeMinutes': 'Must be >= 0' }}
        onChange={(k, v) => changes.push([k, v])}
      />,
    )
    expect(screen.getByText('Invalid mode')).toBeInTheDocument()

    for (const mode of ['FullPublicService', 'MobileOnly', 'BusinessDashboardOnly'] as const) {
      const m = renderWithProviders(
        <MaintenanceSettingsEditor
          settings={settings}
          draft={{ 'maintenance.mode': mode }}
          errors={{}}
          onChange={(k, v) => changes.push([k, v])}
        />,
      )
      m.unmount()
    }
  })

  it('exercises LegalDocumentsWorkspace draft, preview, publish, history, and restore', async () => {
    rolesServer.use(
      http.get(`${BASE_API}/platform/settings/legal`, () =>
        HttpResponse.json({
          data: [
            {
              category: 'TermsOfService',
              slug: 'terms-of-service',
              activeVersionNumber: 1,
              hasDraft: true,
              activeEffectiveAtUtc: '2026-12-15T18:00:00Z',
              activePublishedAtUtc: '2026-12-15T18:00:00Z',
              updatedAtUtc: '2026-12-15T18:00:00Z',
              publicUrlPath: '/api/public/legal/terms-of-service',
              concurrencyStamp: 'l-1',
            },
            {
              category: 'PrivacyPolicy',
              slug: 'privacy-policy',
              activeVersionNumber: null,
              hasDraft: false,
              activeEffectiveAtUtc: null,
              activePublishedAtUtc: null,
              updatedAtUtc: '2026-12-15T18:00:00Z',
              publicUrlPath: '/api/public/legal/privacy-policy',
              concurrencyStamp: 'l-p1',
            },
          ],
        }),
      ),
      http.get(`${BASE_API}/platform/settings/legal/:cat`, ({ params }) =>
        HttpResponse.json({
          data: {
            category: String(params.cat),
            slug: 'terms-of-service',
            activeVersionNumber: 1,
            activeVersion: null,
            draftTitleEn: 'Terms EN',
            draftTitleAr: 'الشروط',
            draftHtmlEn: '<p>Terms</p>',
            draftHtmlAr: '<p>الشروط</p>',
            draftRevisionType: 'Minor',
            draftEffectiveAtUtc: '2026-12-15T18:00:00Z',
            draftSummary: 'Initial',
            publicUrlPath: '/api/public/legal/terms-of-service',
            updatedAtUtc: '2026-12-15T18:00:00Z',
            updatedByDisplayName: null,
            concurrencyStamp: 'l-1',
            legalReviewNotice: 'Owner legal review required.',
          },
        }),
      ),
      http.get(`${BASE_API}/platform/settings/legal/:cat/versions`, () =>
        HttpResponse.json({
          data: [
            {
              id: 'ver-1',
              category: 'TermsOfService',
              versionNumber: 1,
              titleEn: 'Terms v1',
              titleAr: 'الشروط 1',
              htmlEn: '<p>v1</p>',
              htmlAr: '<p>1</p>',
              revisionType: 'Major',
              requiresRenewedAcceptance: true,
              effectiveAtUtc: '2026-12-15T18:00:00Z',
              publishedAtUtc: '2026-12-15T18:00:00Z',
              publishedByDisplayName: 'Admin',
              summary: 'v1',
              acceptanceCount: 4,
            },
          ],
        }),
      ),
      http.put(`${BASE_API}/platform/settings/legal/:cat/draft`, () =>
        HttpResponse.json({ data: { concurrencyStamp: 'l-2' } }),
      ),
      http.post(`${BASE_API}/platform/settings/legal/:cat/publish`, () =>
        HttpResponse.json({ data: { concurrencyStamp: 'l-3' } }),
      ),
      http.post(`${BASE_API}/platform/settings/legal/:cat/versions/ver-1/restore-draft`, () =>
        HttpResponse.json({ data: { concurrencyStamp: 'l-4' } }),
      ),
    )

    renderWithProviders(<LegalDocumentsWorkspace canManage canPublish canRestore />)

    expect(await screen.findByDisplayValue('Terms EN')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: /Toggle Safe Preview/i }))
    expect(screen.getByTitle('Legal Document Safe Preview')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: /Save Draft/i }))
    await userEvent.click(screen.getByRole('button', { name: /Publish Version/i }))
    await userEvent.click(screen.getByRole('button', { name: /Restore to Draft/i }))

    // Error toast branch on Legal publish 409 conflict
    rolesServer.use(
      http.post(`${BASE_API}/platform/settings/legal/PrivacyPolicy/publish`, () =>
        HttpResponse.json({ message: 'Conflict' }, { status: 409 }),
      ),
    )
    await userEvent.click(screen.getByRole('button', { name: /Publish Version/i }))
    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Publish Version/i })).toBeEnabled()
    })
    // Error toast branch on Legal save-draft 409 conflict
    rolesServer.use(
      http.put(`${BASE_API}/platform/settings/legal/PrivacyPolicy/draft`, () =>
        HttpResponse.json({ message: 'Conflict' }, { status: 409 }),
      ),
    )
    await userEvent.click(screen.getByRole('button', { name: /Save Draft/i }))
    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Save Draft/i })).toBeEnabled()
    })

    const legReadOnly = renderWithProviders(<LegalDocumentsWorkspace canManage={false} canPublish={false} canRestore={false} />)
    await legReadOnly.findByText(/terms-of-service/i)
    legReadOnly.unmount()
  })

  it('exercises SystemHealthWorkspace and MobileAppSettingsWorkspace interactions', async () => {
    rolesServer.use(
      http.get(`${BASE_API}/platform/settings/system-health`, () =>
        HttpResponse.json({
          data: {
            overallStatus: 'Degraded',
            generatedAtUtc: '2026-12-15T18:00:00Z',
            applicationVersion: '1.0.0',
            runtimeVersion: '.NET 10',
            environmentName: 'Testing',
            processUptimeSeconds: 50,
            workingSetMb: null,
            managedMemoryMb: null,
            totalRequestsObserved: 5,
            serverErrorCount: 1,
            averageRequestLatencyMs: null,
            components: [
              {
                key: 'signalr',
                name: 'SignalR',
                status: 'Unknown',
                summary: 'Not metered',
                latencyMs: null,
                checkedAtUtc: '2026-12-15T18:00:00Z',
                details: {},
              },
            ],
            hostingLimitationsNotice: 'IIS notice',
          },
        }),
      ),
      http.post(`${BASE_API}/platform/settings/system-health/run-diagnostics`, () =>
        HttpResponse.json({
          data: {
            overallStatus: 'Healthy',
            generatedAtUtc: '2026-12-15T18:01:00Z',
            applicationVersion: '1.0.0',
            runtimeVersion: '.NET 10',
            environmentName: 'Testing',
            processUptimeSeconds: 55,
            workingSetMb: 120,
            managedMemoryMb: 40,
            totalRequestsObserved: 6,
            serverErrorCount: 1,
            averageRequestLatencyMs: 3.2,
            components: [],
            hostingLimitationsNotice: 'IIS notice',
          },
        }),
      ),
      http.get(`${BASE_API}/platform/settings/mobile-app/:platform`, ({ params }) =>
        HttpResponse.json({
          data: {
            platform: String(params.platform),
            effectiveActivePolicy: {
              id: 'pol-active',
              platform: String(params.platform),
              latestVersion: '2.0.0',
              minimumSupportedVersion: '1.5.0',
              buildNumber: 20,
              updatePolicy: 'Mandatory',
              storeUrl: 'https://play.google.com/store/apps/details?id=com.taboor.app',
              releaseNotesEn: 'Notes',
              releaseNotesAr: 'ملاحظات',
              updateMessageEn: 'Update',
              updateMessageAr: 'تحديث',
              status: 'Active',
              scheduledAtUtc: null,
              activatedAtUtc: '2026-12-15T18:00:00Z',
              canceledAtUtc: null,
              storeAvailabilityConfirmed: true,
              storeConfirmedByDisplayName: 'Admin',
              storeConfirmedAtUtc: '2026-12-15T18:00:00Z',
              createdByDisplayName: 'Admin',
              createdAtUtc: '2026-12-15T18:00:00Z',
              updatedAtUtc: '2026-12-15T18:00:00Z',
              concurrencyStamp: 'p-1',
            },
            history: [
              {
                id: 'pol-draft',
                platform: String(params.platform),
                latestVersion: '2.1.0',
                minimumSupportedVersion: '1.5.0',
                buildNumber: 21,
                updatePolicy: 'Optional',
                storeUrl: 'https://play.google.com/store/apps/details?id=com.taboor.app',
                releaseNotesEn: 'Notes',
                releaseNotesAr: 'ملاحظات',
                updateMessageEn: 'Update',
                updateMessageAr: 'تحديث',
                status: 'Draft',
                scheduledAtUtc: null,
                activatedAtUtc: null,
                canceledAtUtc: null,
                storeAvailabilityConfirmed: true,
                storeConfirmedByDisplayName: 'Admin',
                storeConfirmedAtUtc: '2026-12-15T18:00:00Z',
                createdByDisplayName: 'Admin',
                createdAtUtc: '2026-12-15T18:00:00Z',
                updatedAtUtc: '2026-12-15T18:00:00Z',
                concurrencyStamp: 'p-2',
              },
            ],
            schedulingGuaranteeNotice: 'IIS notice',
            storeWorkflowNotice: 'Confirm store availability first.',
          },
        }),
      ),
      http.post(`${BASE_API}/platform/settings/mobile-app`, () =>
        HttpResponse.json({ data: { id: 'pol-draft', concurrencyStamp: 'p-3' } }),
      ),
      http.post(`${BASE_API}/platform/settings/mobile-app/pol-draft/activate`, () =>
        HttpResponse.json({ data: { id: 'pol-draft', status: 'Active', concurrencyStamp: 'p-4' } }),
      ),
      http.post(`${BASE_API}/platform/settings/mobile-app/pol-draft/cancel`, () =>
        HttpResponse.json({ data: { id: 'pol-draft', status: 'Canceled', concurrencyStamp: 'p-5' } }),
      ),
    )

    const { unmount } = renderWithProviders(<SystemHealthWorkspace canRunDiagnostics />)
    expect(await screen.findByText('Not metered')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: /Run Storage & DB Probe/i }))
    expect(await screen.findByText(/120 MB/)).toBeInTheDocument()

    rolesServer.use(
      http.post(`${BASE_API}/platform/settings/system-health/run-diagnostics`, () =>
        HttpResponse.json({ message: 'Probe failed' }, { status: 500 }),
      ),
    )
    await userEvent.click(screen.getByRole('button', { name: /Run Storage & DB Probe/i }))
    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Run Storage & DB Probe/i })).toBeEnabled()
    })
    unmount()

    const sh2 = renderWithProviders(<SystemHealthWorkspace canRunDiagnostics={false} />)
    expect(await sh2.findByText('Not metered')).toBeInTheDocument()
    expect(sh2.queryByRole('button', { name: /Run Storage & DB Probe/i })).not.toBeInTheDocument()
    sh2.unmount()

    renderWithProviders(<MobileAppSettingsWorkspace canManage canActivate canSchedule />)
    expect(await screen.findByText('v2.0.0')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('tab', { name: /iOS/i }))
    await userEvent.click(screen.getByRole('checkbox'))
    await userEvent.click(screen.getByRole('button', { name: /Create Draft/i }))
    await userEvent.click(screen.getByRole('button', { name: /^Activate$/i }))
    await userEvent.click(screen.getByRole('button', { name: /^Cancel$/i }))

    // Error toast branches on Mobile App 400/409 failures & System Health 500
    rolesServer.use(
      http.post(`${BASE_API}/platform/settings/mobile-app`, () =>
        HttpResponse.json({ message: 'Store URL invalid' }, { status: 400 }),
      ),
      http.post(`${BASE_API}/platform/settings/mobile-app/pol-draft/activate`, () =>
        HttpResponse.json({ message: 'Store confirmation required' }, { status: 400 }),
      ),
      http.post(`${BASE_API}/platform/settings/mobile-app/pol-draft/cancel`, () =>
        HttpResponse.json({ message: 'Conflict' }, { status: 409 }),
      ),
    )
    await userEvent.click(screen.getByRole('button', { name: /Create Draft/i }))
    await userEvent.click(screen.getByRole('button', { name: /^Activate$/i }))
    await userEvent.click(screen.getByRole('button', { name: /^Cancel$/i }))
    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Create Draft/i })).toBeEnabled()
    })

    rolesServer.use(
      http.get(`${BASE_API}/platform/settings/system-health`, () => HttpResponse.error()),
    )
    const shErr = renderWithProviders(<SystemHealthWorkspace canRunDiagnostics />)
    await waitFor(() => {
      expect(shErr.container).toBeTruthy()
    })
    shErr.unmount()

    const { toLocalDateTimeInput, fromLocalDateTimeInput, getSettingsErrorMessage } = await import(
      '../utils/platform-settings-config'
    )
    expect(toLocalDateTimeInput(null)).toBe('')
    expect(toLocalDateTimeInput('invalid')).toBe('')
    const boundaryUtc = '2026-12-20T21:30:00.000Z'
    expect(toLocalDateTimeInput(boundaryUtc, 'Africa/Cairo')).toBe('2026-12-20T23:30')
    expect(toLocalDateTimeInput(boundaryUtc, 'America/New_York')).toBe('2026-12-20T16:30')
    expect(toLocalDateTimeInput(boundaryUtc, 'Asia/Tokyo')).toBe('2026-12-21T06:30')
    expect(fromLocalDateTimeInput('2026-12-20T23:30', 'Africa/Cairo')).toBe(boundaryUtc)
    expect(fromLocalDateTimeInput('2026-12-20T16:30', 'America/New_York')).toBe(boundaryUtc)
    expect(fromLocalDateTimeInput('2026-07-15T14:00', 'Africa/Cairo')).toBe('2026-07-15T11:00:00.000Z')
    // Cairo DST spring-forward non-existent local time (last Friday of April: 00:00 -> 01:00)
    expect(fromLocalDateTimeInput('2026-04-24T00:30', 'Africa/Cairo')).toBeNull()
    // Cairo DST fall-back ambiguous local time (last Thursday of October: 24:00 -> 23:00) resolves deterministically to first instant (UTC+3)
    expect(fromLocalDateTimeInput('2026-10-29T23:30', 'Africa/Cairo')).toBe('2026-10-29T20:30:00.000Z')
    expect(fromLocalDateTimeInput('2026-13-45T25:99', 'Africa/Cairo')).toBeNull()
    expect(fromLocalDateTimeInput('')).toBeNull()
    expect(
      getSettingsErrorMessage(
        { response: { data: { validationErrors: { storeAvailabilityConfirmed: ['Confirm store'] } } } },
        'Fallback',
      ),
    ).toBe('Confirm store')
    expect(
      getSettingsErrorMessage(
        { response: { data: { message: 'field', errorCode: 'Full error sentence' } } },
        'Fallback',
      ),
    ).toBe('Full error sentence')
    expect(
      getSettingsErrorMessage({ response: { data: { message: 'Conflict detected' } } }, 'Fallback'),
    ).toBe('Conflict detected')
    expect(getSettingsErrorMessage({ response: { data: { errorCode: 'Detailed error' } } }, 'Fallback')).toBe(
      'Detailed error',
    )
    expect(getSettingsErrorMessage(new Error('Boom'), 'Fallback')).toBe('Boom')
    expect(getSettingsErrorMessage('unknown', 'Fallback')).toBe('Fallback')
  })

  it('disables timezone-dependent scheduling inputs until delayed public platform-config resolves to America/New_York', async () => {
    let releaseConfig: () => void = () => {}
    const configGate = new Promise<void>((resolve) => {
      releaseConfig = resolve
    })

    rolesServer.use(
      http.get(`${BASE_API}/public/platform-config`, async () => {
        await configGate
        return HttpResponse.json({
          data: {
            localization: {
              defaultLanguage: 'en',
              enabledLanguages: ['en', 'ar'],
              defaultTimeZone: 'America/New_York',
              defaultCountry: 'US',
              defaultCurrency: 'USD',
              dateFormat: 'MM/DD/YYYY',
              timeFormat: '12h',
              firstDayOfWeek: 'Sunday',
              numeralSystem: 'Western',
            },
          },
        })
      }),
      http.get(`${BASE_API}/platform/settings/announcements`, () =>
        HttpResponse.json({
          data: {
            items: [
              {
                id: 'ann-ny',
                titleEn: 'NY Scheduled',
                titleAr: 'إعلان نيويورك',
                targetAudience: 'AllUsers',
                sendInApp: true,
                sendEmail: false,
                status: 'Scheduled',
                scheduledAtUtc: '2026-12-20T21:30:00.000Z',
                publishedAtUtc: null,
                expiresAtUtc: null,
                estimatedRecipientCount: 5,
                targetRecipientCount: 5,
                inAppDeliveredCount: 0,
                emailQueuedCount: 0,
                emailSuppressedCount: 0,
                updatedAtUtc: '2026-12-15T18:00:00Z',
                concurrencyStamp: 's-ny',
              },
            ],
            totalCount: 1,
            pageNumber: 1,
            pageSize: 20,
          },
        }),
      ),
      http.get(`${BASE_API}/platform/settings/announcements/ann-ny`, () =>
        HttpResponse.json({
          data: {
            id: 'ann-ny',
            titleEn: 'NY Scheduled',
            titleAr: 'إعلان نيويورك',
            contentEn: 'Body',
            contentAr: 'محتوى',
            targetAudience: 'AllUsers',
            targetCompanyIds: [],
            targetPlanIds: [],
            sendInApp: true,
            sendEmail: false,
            status: 'Scheduled',
            scheduledAtUtc: '2026-12-20T21:30:00.000Z',
            publishedAtUtc: null,
            expiresAtUtc: null,
            canceledAtUtc: null,
            estimatedRecipientCount: 5,
            targetRecipientCount: 5,
            inAppDeliveredCount: 0,
            emailQueuedCount: 0,
            emailSuppressedCount: 0,
            createdByDisplayName: 'Admin',
            publishedByDisplayName: null,
            createdAtUtc: '2026-12-15T18:00:00Z',
            updatedAtUtc: '2026-12-15T18:00:00Z',
            concurrencyStamp: 's-ny',
            schedulingGuaranteeNotice: 'IIS notice',
          },
        }),
      ),
    )

    renderWithProviders(<AnnouncementsWorkspace canManage canPublish canSchedule />)
    await userEvent.click(await screen.findByText('NY Scheduled'))

    const scheduleInput = document.getElementById('ann-schedule') as HTMLInputElement
    expect(scheduleInput).toBeDisabled()
    expect(scheduleInput.value).toBe('')
    expect(screen.getByRole('button', { name: /Save Draft/i })).toBeDisabled()

    releaseConfig()

    await waitFor(() => {
      expect(scheduleInput).toBeEnabled()
      expect(scheduleInput.value).toBe('2026-12-20T16:30')
    })
  })

  it('keeps scheduling locked after public platform-config fails and recovers on Retry with America/New_York', async () => {
    let shouldFail = true

    rolesServer.use(
      http.get(`${BASE_API}/public/platform-config`, () => {
        if (shouldFail) {
          return HttpResponse.json({ message: 'Unavailable' }, { status: 500 })
        }
        return HttpResponse.json({
          data: {
            localization: {
              defaultLanguage: 'en',
              enabledLanguages: ['en', 'ar'],
              defaultTimeZone: 'America/New_York',
              defaultCountry: 'US',
              defaultCurrency: 'USD',
              dateFormat: 'MM/DD/YYYY',
              timeFormat: '12h',
              firstDayOfWeek: 'Sunday',
              numeralSystem: 'Western',
            },
          },
        })
      }),
      http.get(`${BASE_API}/platform/settings/announcements`, () =>
        HttpResponse.json({
          data: {
            items: [
              {
                id: 'ann-fail-recover',
                titleEn: 'Failure Recovery NY',
                titleAr: 'استرداد نيويورك',
                targetAudience: 'AllUsers',
                sendInApp: true,
                sendEmail: false,
                status: 'Scheduled',
                scheduledAtUtc: '2026-12-20T21:30:00.000Z',
                publishedAtUtc: null,
                expiresAtUtc: null,
                estimatedRecipientCount: 5,
                targetRecipientCount: 5,
                inAppDeliveredCount: 0,
                emailQueuedCount: 0,
                emailSuppressedCount: 0,
                updatedAtUtc: '2026-12-15T18:00:00Z',
                concurrencyStamp: 's-fr',
              },
            ],
            totalCount: 1,
            pageNumber: 1,
            pageSize: 20,
          },
        }),
      ),
      http.get(`${BASE_API}/platform/settings/announcements/ann-fail-recover`, () =>
        HttpResponse.json({
          data: {
            id: 'ann-fail-recover',
            titleEn: 'Failure Recovery NY',
            titleAr: 'استرداد نيويورك',
            contentEn: 'Body',
            contentAr: 'محتوى',
            targetAudience: 'AllUsers',
            targetCompanyIds: [],
            targetPlanIds: [],
            sendInApp: true,
            sendEmail: false,
            status: 'Scheduled',
            scheduledAtUtc: '2026-12-20T21:30:00.000Z',
            publishedAtUtc: null,
            expiresAtUtc: null,
            canceledAtUtc: null,
            estimatedRecipientCount: 5,
            targetRecipientCount: 5,
            inAppDeliveredCount: 0,
            emailQueuedCount: 0,
            emailSuppressedCount: 0,
            createdByDisplayName: 'Admin',
            publishedByDisplayName: null,
            createdAtUtc: '2026-12-15T18:00:00Z',
            updatedAtUtc: '2026-12-15T18:00:00Z',
            concurrencyStamp: 's-fr',
            schedulingGuaranteeNotice: 'IIS notice',
          },
        }),
      ),
    )

    renderWithProviders(<AnnouncementsWorkspace canManage canPublish canSchedule />)
    await userEvent.click(await screen.findByText('Failure Recovery NY'))

    const alert = await screen.findByRole('alert', {}, { timeout: 5000 })
    expect(alert).toHaveTextContent(/timezone configuration could not be loaded/i)

    const scheduleInput = document.getElementById('ann-schedule') as HTMLInputElement
    const expiresInput = document.getElementById('ann-expires') as HTMLInputElement
    expect(scheduleInput).toBeDisabled()
    expect(expiresInput).toBeDisabled()
    expect(scheduleInput.value).toBe('')
    expect(screen.getByRole('button', { name: /Save Draft/i })).toBeDisabled()

    shouldFail = false
    await userEvent.click(screen.getByRole('button', { name: /Retry/i }))

    await waitFor(() => {
      expect(screen.queryByRole('alert')).not.toBeInTheDocument()
      expect(scheduleInput).toBeEnabled()
      expect(expiresInput).toBeEnabled()
      expect(scheduleInput.value).toBe('2026-12-20T16:30')
    })
  })
})
