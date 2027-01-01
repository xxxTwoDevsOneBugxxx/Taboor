import { beforeEach, describe, expect, it, vi } from 'vitest'
import { HttpResponse, http } from 'msw'
import { act, cleanup, fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import type * as ReactRouterModule from '@tanstack/react-router'
import i18n from '#/lib/i18n'
import { Logo } from '#/components/brand/logo'
import ShellHeader from '#/components/ShellHeader'
import {
  PageHeaderSlotProvider,
  usePageHeaderSlot,
} from '#/components/layout/PageHeaderSlot'
import { SidebarProvider } from '#/components/ui/sidebar'
import { PlatformSettingsWorkspace } from '#/feature/settings/components/PlatformSettingsWorkspace'
import {
  USER_PREFERRED_LANGUAGE_STORAGE_KEY,
  usePublicLocalizationSync,
} from '#/feature/settings/hooks/use-public-localization'
import {
  formatPlatformCurrency,
  formatPlatformDate,
  formatPlatformNumber,
  formatPlatformPercent,
  formatPlatformTime,
  getOrderedWeekDays,
} from '#/lib/platform-format'
import LoginForm from '#/feature/auth/Components/LoginForm'
import PasswordFlowForm from '#/feature/auth/Components/PasswordFlowForm'
import { parsePlatformSettingsSectionSearch } from '#/feature/settings/utils/platform-settings-config'
import type {
  PlatformSettingSectionDetail,
  PlatformSettingsOverview,
} from '#/feature/settings/types/platform-settings.types'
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
      to?: string
      children?: React.ReactNode
    }) => (
      <a href={to ?? '#'} {...rest}>
        {children}
      </a>
    ),
    useBlocker: () => ({
      status: 'idle',
      proceed: vi.fn(),
      reset: vi.fn(),
    }),
  }
})

vi.mock('#/feature/settings/components/email/EmailMonacoEditor', () => ({
  EmailMonacoEditor: ({
    value,
    onChange,
  }: {
    value?: string
    onChange?: (val: string) => void
  }) => (
    <textarea
      aria-label="Email HTML Source Editor"
      value={value ?? ''}
      onChange={(e) => onChange?.(e.target.value)}
    />
  ),
  EmailMonacoDiffViewer: ({
    original,
    modified,
  }: {
    original?: string
    modified?: string
  }) => (
    <div data-testid="monaco-diff-viewer">
      <pre>{original}</pre>
      <pre>{modified}</pre>
    </div>
  ),
}))

function TestPageHeaderHost({ children }: { children: React.ReactNode }) {
  const { register } = usePageHeaderSlot()
  return (
    <>
      <header ref={register} />
      {children}
    </>
  )
}

function renderWithPageHeader(ui: React.ReactElement) {
  return renderWithProviders(
    <PageHeaderSlotProvider>
      <TestPageHeaderHost>{ui}</TestPageHeaderHost>
    </PageHeaderSlotProvider>,
  )
}

const BASE_API = '*/api'

function buildOverview(
  overrides?: Partial<PlatformSettingsOverview>,
): PlatformSettingsOverview {
  return {
    infrastructure: {
      persistenceModel: 'SectionHeaderAndSparseOverrides',
      cacheStrategy: 'InMemorySectionCacheWithPostCommitInvalidation',
      cacheTtlSeconds: 300,
      multiInstanceImmediateConsistency: false,
      registeredSectionsCount: 2,
      activeProductionSettingsCount: 0,
      precedenceOrder: [
        'InfrastructureAndSecrets',
        'PersistedPlatformOverrides',
        'CodeDefinedDefaults',
      ],
    },
    sections: [
      {
        sectionKey: 'general',
        groupKey: 'core',
        order: 1,
        title: i18n.language === 'ar' ? 'الإعدادات العامة' : 'General Settings',
        description:
          i18n.language === 'ar'
            ? 'هوية المنصة'
            : 'Platform identity and defaults.',
        iconName: 'Building2',
        isImplemented: false,
        plannedStep: 2,
        canView: true,
        canManage: true,
        version: 0,
        concurrencyStamp: 'initial',
        overriddenCount: 0,
        updatedAtUtc: null,
        updatedByDisplayName: null,
      },
      {
        sectionKey: 'maintenance',
        groupKey: 'operations',
        order: 8,
        title: i18n.language === 'ar' ? 'وضع الصيانة' : 'Maintenance Mode',
        description: 'Maintenance controls.',
        iconName: 'Wrench',
        isImplemented: false,
        plannedStep: 9,
        canView: true,
        canManage: false,
        version: 0,
        concurrencyStamp: 'initial',
        overriddenCount: 0,
        updatedAtUtc: null,
        updatedByDisplayName: null,
      },
    ],
    ...overrides,
  }
}

function buildImplementedDetail(
  overrides?: Partial<PlatformSettingSectionDetail>,
): PlatformSettingSectionDetail {
  return {
    sectionKey: 'notifications',
    groupKey: 'communications',
    title: 'Authentication',
    description: 'Platform identity and defaults.',
    iconName: 'Building2',
    isImplemented: true,
    plannedStep: 2,
    canManage: true,
    canRestoreDefaults: true,
    version: 1,
    concurrencyStamp: 'stamp-1',
    updatedAtUtc: '2026-12-14T10:00:00Z',
    updatedByDisplayName: 'Taboor Admin',
    settings: [
      {
        key: 'general.siteName',
        sectionKey: 'general',
        valueType: 'String',
        defaultValue: 'Taboor',
        effectiveValue: 'Taboor',
        isOverridden: false,
        isEditable: true,
        isPublic: true,
        isSensitive: false,
        title: 'Site Name',
        description: 'Display name of the platform.',
        runtimeBehaviorKey: null,
        constraints: {
          required: true,
          minLength: 2,
          maxLength: 50,
          minValue: null,
          maxValue: null,
          allowedValues: null,
          requireHttpsUrl: false,
        },
        updatedAtUtc: null,
        updatedByDisplayName: null,
      },
      {
        key: 'general.supportEmail',
        sectionKey: 'general',
        valueType: 'Email',
        defaultValue: 'support@taboor.app',
        effectiveValue: 'support@taboor.app',
        isOverridden: false,
        isEditable: true,
        isPublic: true,
        isSensitive: false,
        title: 'Support Email',
        description: 'Contact address.',
        runtimeBehaviorKey: null,
        constraints: {
          required: true,
          minLength: null,
          maxLength: null,
          minValue: null,
          maxValue: null,
          allowedValues: null,
          requireHttpsUrl: false,
        },
        updatedAtUtc: null,
        updatedByDisplayName: null,
      },
      {
        key: 'general.bannerEnabled',
        sectionKey: 'general',
        valueType: 'Boolean',
        defaultValue: 'false',
        effectiveValue: 'false',
        isOverridden: false,
        isEditable: true,
        isPublic: true,
        isSensitive: false,
        title: 'Banner Enabled',
        description: 'Toggle public banner.',
        runtimeBehaviorKey: null,
        constraints: {
          required: true,
          minLength: null,
          maxLength: null,
          minValue: null,
          maxValue: null,
          allowedValues: null,
          requireHttpsUrl: false,
        },
        updatedAtUtc: null,
        updatedByDisplayName: null,
      },
    ],
    ...overrides,
  }
}

describe('PlatformSettingsWorkspace (Phase 10 Step 1)', () => {
  beforeEach(async () => {
    await act(async () => {
      await i18n.changeLanguage('en')
    })
  })

  it('parses URL section search safely', () => {
    expect(parsePlatformSettingsSectionSearch('security')).toBe('security')
    expect(parsePlatformSettingsSectionSearch('unknown')).toBe('general')
    expect(parsePlatformSettingsSectionSearch(undefined)).toBe('general')
  })

  it('handles loading, error retry, and no-permission states', async () => {
    let failFirst = true
    rolesServer.use(
      http.get(`${BASE_API}/platform/settings`, () => {
        if (failFirst) {
          failFirst = false
          return HttpResponse.json({ message: 'Server error' }, { status: 500 })
        }
        const emptyPerms = buildOverview()
        emptyPerms.sections = emptyPerms.sections.map((s) => ({
          ...s,
          canView: false,
        }))
        return HttpResponse.json({ data: emptyPerms })
      }),
    )

    renderWithProviders(
      <PlatformSettingsWorkspace
        activeSection="general"
        onSectionChange={() => {}}
      />,
    )

    expect(
      screen.getByText('Loading platform settings infrastructure...'),
    ).toBeInTheDocument()

    await waitFor(() => {
      expect(
        screen.getByText('Failed to load platform settings'),
      ).toBeInTheDocument()
    })

    await userEvent.click(screen.getByRole('button', { name: 'Retry' }))

    await waitFor(() => {
      expect(screen.getByText('Access Restricted')).toBeInTheDocument()
    })
  })

  it('renders infrastructure-stage planned sections in EN and AR RTL', async () => {
    rolesServer.use(
      http.get(`${BASE_API}/platform/settings`, () =>
        HttpResponse.json({ data: buildOverview() }),
      ),
      http.get(`${BASE_API}/platform/settings/sections/general`, () =>
        HttpResponse.json({
          data: {
            sectionKey: 'general',
            groupKey: 'core',
            title: i18n.language === 'ar' ? 'الإعدادات العامة' : 'General Settings',
            description: 'Platform identity and defaults.',
            iconName: 'Building2',
            isImplemented: false,
            plannedStep: 2,
            canManage: true,
            canRestoreDefaults: true,
            version: 0,
            concurrencyStamp: 'initial',
            updatedAtUtc: null,
            updatedByDisplayName: null,
            settings: [
              {
                key: 'email.senderNameEn',
                sectionKey: 'email',
                valueType: 'String',
                defaultValue: '',
                effectiveValue: 'Taboor',
                isOverridden: true,
                isEditable: true,
                isPublic: false,
                isSensitive: false,
                title: 'Sender Display Name (English)',
                description: 'English sender name.',
                constraints: { required: false, minLength: null, maxLength: 100, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
              },
            ],
          },
        }),
      ),
    )

    renderWithPageHeader(
      <PlatformSettingsWorkspace
        activeSection="general"
        onSectionChange={() => {}}
      />,
    )

    await waitFor(() => {
      expect(
        screen.getByText('Section Scheduled for Implementation'),
      ).toBeInTheDocument()
    })
    expect(
      screen.getByRole('heading', { name: 'Platform Settings' }),
    ).toBeInTheDocument()
    expect(
      screen.queryByText('Step 1 Infrastructure Ready'),
    ).not.toBeInTheDocument()

    await act(async () => {
      await i18n.changeLanguage('ar')
    })

    await waitFor(() => {
      expect(
        screen.getByRole('heading', { name: 'إعدادات المنصة' }),
      ).toBeInTheDocument()
      expect(
        screen.queryByText('البنية التحتية للمرحلة الأولى جاهزة'),
      ).not.toBeInTheDocument()
    })
    expect(document.documentElement.dir).toBe('rtl')
  })

  it('supports editing, validation, save, discard, 409 conflict refetch, reset, and unsaved switch guard', async () => {
    let currentDetail = buildImplementedDetail()
    let returnConflictNext = false
    let sectionChangedTo: string | null = null

    rolesServer.use(
      http.get(`${BASE_API}/platform/settings`, () =>
        HttpResponse.json({
          data: buildOverview({
            sections: buildOverview().sections.map((s) =>
              s.sectionKey === 'general'
                ? { ...s, sectionKey: 'notifications', isImplemented: true }
                : s,
            ),
          }),
        }),
      ),
      http.get(`${BASE_API}/platform/settings/sections/notifications`, () =>
        HttpResponse.json({ data: currentDetail }),
      ),
      http.put(`${BASE_API}/platform/settings/sections/notifications`, async () => {
        if (returnConflictNext) {
          returnConflictNext = false
          currentDetail = buildImplementedDetail({
            version: 2,
            concurrencyStamp: 'stamp-2',
            settings: currentDetail.settings.map((s) =>
              s.key === 'general.siteName'
                ? { ...s, effectiveValue: 'Taboor Remote', isOverridden: true }
                : s,
            ),
          })
          return HttpResponse.json(
            { message: 'Conflict' },
            { status: 409 },
          )
        }

        currentDetail = buildImplementedDetail({
          version: 2,
          concurrencyStamp: 'stamp-2',
          settings: currentDetail.settings.map((s) =>
            s.key === 'general.siteName'
              ? { ...s, effectiveValue: 'Taboor Updated', isOverridden: true }
              : s,
          ),
        })
        return HttpResponse.json({ data: currentDetail })
      }),
      http.post(`${BASE_API}/platform/settings/sections/notifications/reset`, () => {
        currentDetail = buildImplementedDetail({ version: 3, concurrencyStamp: 'stamp-3' })
        return HttpResponse.json({ data: currentDetail })
      }),
    )

    renderWithProviders(
      <PlatformSettingsWorkspace
        activeSection="notifications"
        onSectionChange={(next) => {
          sectionChangedTo = next
        }}
      />,
    )

    const siteNameInput = await screen.findByLabelText(/Site Name/i)
    await userEvent.clear(siteNameInput)
    expect(screen.getByText('This setting is required.')).toBeInTheDocument()

    // Valid edit triggers unsaved bar and section switch guard
    await userEvent.type(siteNameInput, 'Taboor Updated')
    expect(screen.getAllByText('You have unsaved changes').length).toBeGreaterThanOrEqual(1)

    // Discard restores original value
    await userEvent.click(screen.getByRole('button', { name: 'Discard Changes' }))
    expect(screen.getByLabelText(/Site Name/i)).toHaveValue('Taboor')

    await userEvent.clear(screen.getByLabelText(/Site Name/i))
    await userEvent.type(screen.getByLabelText(/Site Name/i), 'Taboor Updated')

    // Try switching sections while dirty -> guard dialog appears
    await userEvent.click(screen.getByRole('button', { name: /Maintenance Mode/i }))
    expect(screen.getByText('Discard unsaved changes?')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Stay' }))
    expect(sectionChangedTo).toBeNull()

    // Trigger 409 conflict & automatic refetch
    returnConflictNext = true
    await userEvent.click(screen.getByRole('button', { name: 'Save Changes' }))
    await waitFor(() => {
      expect(screen.getByLabelText(/Site Name/i)).toHaveValue('Taboor Remote')
    })

    // Save cleanly then restore defaults
    await userEvent.clear(screen.getByLabelText(/Site Name/i))
    await userEvent.type(screen.getByLabelText(/Site Name/i), 'Taboor Updated')
    await userEvent.click(screen.getByRole('button', { name: 'Save Changes' }))
    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Restore Defaults' })).toBeInTheDocument()
    })

    await userEvent.click(screen.getByRole('button', { name: 'Restore Defaults' }))
    const dialog = await screen.findByRole('alertdialog')
    await userEvent.click(within(dialog).getByRole('button', { name: 'Restore Defaults' }))
    await waitFor(() => {
      expect(screen.getByLabelText(/Site Name/i)).toHaveValue('Taboor')
    })

    // Discard & leave switches section cleanly
    await userEvent.type(screen.getByLabelText(/Site Name/i), ' X')
    await userEvent.click(screen.getByRole('button', { name: /Maintenance Mode/i }))
    await userEvent.click(screen.getByRole('button', { name: 'Discard & Leave' }))
    expect(sectionChangedTo).toBe('maintenance')
  })

  it('validates numeric, url, email, length, enum, checkbox, and maps server 400 errors', async () => {
    const extendedDetail = buildImplementedDetail({
      settings: [
        ...buildImplementedDetail().settings,
        {
          key: 'general.maxRetries',
          sectionKey: 'general',
          valueType: 'Integer',
          defaultValue: '3',
          effectiveValue: '3',
          isOverridden: false,
          isEditable: true,
          isPublic: false,
          isSensitive: false,
          title: 'Max Retries',
          description: 'Retry limit',
          runtimeBehaviorKey: null,
          constraints: {
            required: true,
            minLength: null,
            maxLength: null,
            minValue: 1,
            maxValue: 10,
            allowedValues: null,
            requireHttpsUrl: false,
          },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'general.supportUrl',
          sectionKey: 'general',
          valueType: 'Url',
          defaultValue: 'https://taboor.app',
          effectiveValue: 'https://taboor.app',
          isOverridden: false,
          isEditable: true,
          isPublic: true,
          isSensitive: false,
          title: 'Support URL',
          description: 'HTTPS portal',
          runtimeBehaviorKey: null,
          constraints: {
            required: true,
            minLength: null,
            maxLength: null,
            minValue: null,
            maxValue: null,
            allowedValues: null,
            requireHttpsUrl: true,
          },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'general.mode',
          sectionKey: 'general',
          valueType: 'Enum',
          defaultValue: 'Standard',
          effectiveValue: 'Standard',
          isOverridden: false,
          isEditable: false,
          isPublic: false,
          isSensitive: false,
          title: 'Mode',
          description: 'Read-only mode',
          runtimeBehaviorKey: null,
          constraints: {
            required: true,
            minLength: null,
            maxLength: null,
            minValue: null,
            maxValue: null,
            allowedValues: ['Standard', 'Strict'],
            requireHttpsUrl: false,
          },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
      ],
    })

    rolesServer.use(
      http.get(`${BASE_API}/platform/settings`, () =>
        HttpResponse.json({
          data: buildOverview({
            sections: buildOverview().sections.map((s) =>
              s.sectionKey === 'general'
                ? { ...s, sectionKey: 'notifications', isImplemented: true }
                : s,
            ),
          }),
        }),
      ),
      http.get(`${BASE_API}/platform/settings/sections/notifications`, () =>
        HttpResponse.json({ data: extendedDetail }),
      ),
      http.put(`${BASE_API}/platform/settings/sections/notifications`, () =>
        HttpResponse.json(
          { errors: { 'general.siteName': ['Server rejected name'] } },
          { status: 400 },
        ),
      ),
      http.get(`${BASE_API}/public/platform-config`, () =>
        HttpResponse.json({
          data: {
            configVersion: 1,
            generatedAtUtc: '2026-12-14T10:00:00Z',
            settings: { 'general.siteName': 'Taboor' },
          },
        }),
      ),
    )

    renderWithProviders(
      <PlatformSettingsWorkspace
        activeSection="notifications"
        onSectionChange={() => {}}
      />,
    )

    const siteNameInput = await screen.findByLabelText(/Site Name/i)
    await userEvent.clear(siteNameInput)
    await userEvent.type(siteNameInput, 'A')
    expect(screen.getByText('Must be at least 2 characters.')).toBeInTheDocument()

    const urlInput = screen.getByLabelText(/Support URL/i)
    await userEvent.clear(urlInput)
    await userEvent.type(urlInput, 'http://taboor.app')
    expect(screen.getByText('Must use HTTPS.')).toBeInTheDocument()
    await userEvent.clear(urlInput)
    await userEvent.type(urlInput, 'not-a-url')
    expect(screen.getByText('Must be a valid URL.')).toBeInTheDocument()
    await userEvent.clear(urlInput)
    await userEvent.type(urlInput, 'https://taboor.app')

    const emailInput = screen.getByLabelText(/Support Email/i)
    await userEvent.clear(emailInput)
    await userEvent.type(emailInput, 'bad-email')
    expect(screen.getByText('Must be a valid email address.')).toBeInTheDocument()
    await userEvent.clear(emailInput)
    await userEvent.type(emailInput, 'support@taboor.app')

    const retriesInput = screen.getByLabelText(/Max Retries/i)
    await userEvent.clear(retriesInput)
    await userEvent.type(retriesInput, '99')
    expect(screen.getByText('Must not exceed 10.')).toBeInTheDocument()
    await userEvent.clear(retriesInput)
    await userEvent.type(retriesInput, '3')

    await userEvent.click(screen.getByRole('checkbox', { name: /Banner Enabled/i }))
    await userEvent.clear(siteNameInput)
    await userEvent.type(siteNameInput, 'Valid Name')

    await userEvent.click(screen.getByRole('button', { name: 'Save Changes' }))
    await waitFor(() => {
      expect(screen.getByText('Server rejected name')).toBeInTheDocument()
    })

    const { platformSettingsApi } = await import(
      '#/feature/settings/api/platform-settings-api'
    )
    const pub = await platformSettingsApi.getPublicConfig()
    expect(pub.settings['general.siteName']).toBe('Taboor')
  })

  it('renders Step 2 General Settings groups, validates phone/HTML, uploads assets, confirms restore, and renders runtime Logo branding', async () => {
    const buildGeneralDetail = (overridden = false): PlatformSettingSectionDetail => ({
      sectionKey: 'general',
      groupKey: 'core',
      title: 'General Settings',
      description: 'Platform identity and branding.',
      iconName: 'Building2',
      isImplemented: true,
      plannedStep: 2,
      canManage: true,
      canRestoreDefaults: true,
      version: overridden ? 2 : 1,
      concurrencyStamp: overridden ? 'gen-2' : 'gen-1',
      updatedAtUtc: '2026-12-14T12:00:00Z',
      updatedByDisplayName: 'Taboor Admin',
      settings: [
        {
          key: 'general.platformNameEn',
          sectionKey: 'general',
          valueType: 'String',
          defaultValue: 'Taboor',
          effectiveValue: overridden ? 'Taboor Enterprise' : 'Taboor',
          isOverridden: overridden,
          isEditable: true,
          isPublic: true,
          isSensitive: false,
          title: 'Platform Name (English)',
          description: 'EN name',
          runtimeBehaviorKey: null,
          constraints: {
            required: true,
            minLength: 2,
            maxLength: 100,
            minValue: null,
            maxValue: null,
            allowedValues: null,
            requireHttpsUrl: false,
          },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'general.platformNameAr',
          sectionKey: 'general',
          valueType: 'String',
          defaultValue: 'طابور',
          effectiveValue: overridden ? 'طابور بلس' : 'طابور',
          isOverridden: overridden,
          isEditable: true,
          isPublic: true,
          isSensitive: false,
          title: 'Platform Name (Arabic)',
          description: 'AR name',
          runtimeBehaviorKey: null,
          constraints: {
            required: true,
            minLength: 2,
            maxLength: 100,
            minValue: null,
            maxValue: null,
            allowedValues: null,
            requireHttpsUrl: false,
          },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'general.lightLogoAsset',
          sectionKey: 'general',
          valueType: 'String',
          defaultValue: null,
          effectiveValue: overridden ? 'light-logo-123.png' : null,
          isOverridden: overridden,
          isEditable: true,
          isPublic: true,
          isSensitive: false,
          title: 'Light Mode Logo',
          description: 'Light logo',
          runtimeBehaviorKey: null,
          constraints: {
            required: false,
            minLength: null,
            maxLength: 150,
            minValue: null,
            maxValue: null,
            allowedValues: null,
            requireHttpsUrl: false,
          },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'general.darkLogoAsset',
          sectionKey: 'general',
          valueType: 'String',
          defaultValue: null,
          effectiveValue: null,
          isOverridden: false,
          isEditable: true,
          isPublic: true,
          isSensitive: false,
          title: 'Dark Mode Logo',
          description: 'Dark logo',
          runtimeBehaviorKey: null,
          constraints: {
            required: false,
            minLength: null,
            maxLength: 150,
            minValue: null,
            maxValue: null,
            allowedValues: null,
            requireHttpsUrl: false,
          },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'general.faviconAsset',
          sectionKey: 'general',
          valueType: 'String',
          defaultValue: null,
          effectiveValue: null,
          isOverridden: false,
          isEditable: true,
          isPublic: true,
          isSensitive: false,
          title: 'Favicon',
          description: 'Favicon',
          runtimeBehaviorKey: null,
          constraints: {
            required: false,
            minLength: null,
            maxLength: 150,
            minValue: null,
            maxValue: null,
            allowedValues: null,
            requireHttpsUrl: false,
          },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'general.contactPhone',
          sectionKey: 'general',
          valueType: 'String',
          defaultValue: null,
          effectiveValue: null,
          isOverridden: false,
          isEditable: true,
          isPublic: true,
          isSensitive: false,
          title: 'Contact Phone Number',
          description: 'Phone',
          runtimeBehaviorKey: null,
          constraints: {
            required: false,
            minLength: null,
            maxLength: 30,
            minValue: null,
            maxValue: null,
            allowedValues: null,
            requireHttpsUrl: false,
          },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
      ],
    })

    let detail = buildGeneralDetail(false)

    rolesServer.use(
      http.get(`${BASE_API}/platform/settings`, () =>
        HttpResponse.json({
          data: buildOverview({
            sections: buildOverview().sections.map((s) =>
              s.sectionKey === 'general' ? { ...s, isImplemented: true } : s,
            ),
          }),
        }),
      ),
      http.get(`${BASE_API}/platform/settings/sections/general`, () =>
        HttpResponse.json({ data: detail }),
      ),
      http.post(`${BASE_API}/platform/settings/general/assets/lightLogo`, () =>
        HttpResponse.json({
          data: {
            stagingAssetId: 'staging:light-1.png',
            previewUrl: '/api/platform/settings/general/assets/staging/light-1.png',
            fileName: 'light-1.png',
            contentType: 'image/png',
            sizeBytes: 1200,
            width: 128,
            height: 128,
          },
        }),
      ),
      http.put(`${BASE_API}/platform/settings/sections/general`, () => {
        detail = buildGeneralDetail(true)
        return HttpResponse.json({ data: detail })
      }),
      http.post(`${BASE_API}/platform/settings/sections/general/reset`, () => {
        detail = buildGeneralDetail(false)
        return HttpResponse.json({ data: detail })
      }),
      http.get(`${BASE_API}/public/platform-config`, () =>
        HttpResponse.json({
          data: {
            configVersion: 2,
            generatedAtUtc: '2026-12-14T12:00:00Z',
            settings: {},
            branding: {
              platformNameEn: 'Taboor Enterprise',
              platformNameAr: 'طابور بلس',
              platformDescriptionEn: 'Custom desc',
              platformDescriptionAr: 'وصف مخصص',
              lightLogoUrl: '/api/public/platform-branding/assets/light-logo-123.png?v=2',
              darkLogoUrl: null,
              faviconUrl: '/api/public/platform-branding/assets/fav-1.ico?v=2',
              supportEmail: 'help@taboor.app',
              businessEmail: null,
              contactPhone: '+44 20 7946 0958',
              whatsappNumber: null,
              officialWebsite: 'https://taboor.app',
              socialLinks: {
                facebookUrl: null,
                instagramUrl: null,
                linkedinUrl: null,
                xUrl: null,
                youtubeUrl: null,
                tiktokUrl: null,
              },
              companyAddressEn: null,
              companyAddressAr: null,
              copyrightTextEn: '© 2026 Taboor Enterprise',
              copyrightTextAr: '© 2026 طابور بلس',
            },
          },
        }),
      ),
    )

    renderWithProviders(
      <>
        <Logo />
        <PlatformSettingsWorkspace
          activeSection="general"
          onSectionChange={() => {}}
        />
      </>,
    )

    const nameEnInput = await screen.findByLabelText(/Platform Name \(English\)/i)
    await userEvent.clear(nameEnInput)
    await userEvent.type(nameEnInput, '<script>bad</script>')
    expect(
      screen.getByText('HTML tags and script schemes are not allowed.'),
    ).toBeInTheDocument()

    const phoneInput = screen.getByLabelText(/Contact Phone Number/i)
    await userEvent.type(phoneInput, 'not-a-phone')
    expect(
      screen.getByText('Please enter a valid Egyptian or international phone number.'),
    ).toBeInTheDocument()

    await userEvent.clear(phoneInput)
    await userEvent.type(phoneInput, '+44 20 7946 0958')
    await userEvent.clear(nameEnInput)
    await userEvent.type(nameEnInput, 'Taboor Enterprise')

    // Stage light logo upload
    const lightFileInput = document.getElementById('general.lightLogoAsset') as HTMLInputElement
    const file = new File([new Uint8Array([137, 80, 78, 71])], 'light.png', { type: 'image/png' })
    await userEvent.upload(lightFileInput, file)
    await waitFor(() => {
      expect(screen.getByText('Unsaved preview')).toBeInTheDocument()
    })

    // Save changes & verify Restore Defaults confirmation dialog
    await userEvent.click(screen.getByRole('button', { name: 'Save Changes' }))
    const restoreBtn = await screen.findByRole('button', { name: 'Restore Defaults' })
    await userEvent.click(restoreBtn)
    expect(
      screen.getByText('Restore General Settings to Defaults?'),
    ).toBeInTheDocument()

    const restoreDialog = await screen.findByRole('alertdialog')
    await userEvent.click(
      within(restoreDialog).getByRole('button', { name: 'Restore Defaults' }),
    )
    await waitFor(() => {
      expect(screen.getByLabelText(/Platform Name \(English\)/i)).toHaveValue('Taboor')
    })

    // Runtime Logo renders configured custom name and falls back cleanly on image error
    expect(screen.getByText('Taboor Enterprise')).toBeInTheDocument()
    const logoImg = screen.getByAltText('Taboor Enterprise')
    fireEvent.error(logoImg)
    await waitFor(() => {
      expect(screen.queryByAltText('Taboor Enterprise')).not.toBeInTheDocument()
    })
  })

  it('formats dates, times, numbers, percentages, and currencies per platform localization settings', () => {
    const sampleDate = '2026-07-15T02:30:00Z'
    const arabicIndicCfg = {
      defaultLanguage: 'ar',
      enabledLanguages: ['ar', 'en'],
      defaultCountry: 'EG',
      defaultTimeZone: 'America/New_York',
      defaultCurrency: 'EGP',
      dateFormat: 'YYYY-MM-DD' as const,
      timeFormat: '24h' as const,
      firstDayOfWeek: 'Sunday',
      numeralSystem: 'ArabicIndic' as const,
    }

    const formattedDate = formatPlatformDate(sampleDate, 'ar', arabicIndicCfg)
    const formattedTime = formatPlatformTime(sampleDate, 'ar', arabicIndicCfg)
    const formattedNum = formatPlatformNumber(1234.5, 'ar', arabicIndicCfg, {
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
    })
    const formattedPct = formatPlatformPercent(94.5, 'ar', arabicIndicCfg, 1)
    const formattedCurr = formatPlatformCurrency(1250, 'ar', arabicIndicCfg)

    expect(formattedDate).toContain('٢٠٢٦')
    expect(formattedDate).toContain('١٤')
    expect(formattedTime).toContain('٢٢')
    expect(formattedNum).toContain('١')
    expect(formattedPct).toContain('٩٤')
    expect(formattedCurr).toContain('ج.م.')
  })

  it('renders Localization & Regional editor with searchable country/timezone, live preview, and save/reset', async () => {
    const baseOverview = buildOverview()
    const locSettings: PlatformSettingSectionDetail['settings'] = [
      {
        key: 'localization.defaultLanguage',
        sectionKey: 'localization',
        valueType: 'Enum',
        defaultValue: 'en',
        effectiveValue: 'en',
        isOverridden: false,
        isEditable: true,
        isPublic: true,
        isSensitive: false,
        title: 'Default Platform Language',
        description: 'Default language',
        runtimeBehaviorKey: null,
        constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: ['ar', 'en'], requireHttpsUrl: false },
        updatedAtUtc: null,
        updatedByDisplayName: null,
      },
      {
        key: 'localization.enabledLanguages',
        sectionKey: 'localization',
        valueType: 'StringList',
        defaultValue: '["ar","en"]',
        effectiveValue: '["ar","en"]',
        isOverridden: false,
        isEditable: true,
        isPublic: true,
        isSensitive: false,
        title: 'Enabled Platform Languages',
        description: 'Enabled languages',
        runtimeBehaviorKey: null,
        constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
        updatedAtUtc: null,
        updatedByDisplayName: null,
      },
      {
        key: 'localization.defaultCountry',
        sectionKey: 'localization',
        valueType: 'String',
        defaultValue: 'EG',
        effectiveValue: 'EG',
        isOverridden: false,
        isEditable: true,
        isPublic: true,
        isSensitive: false,
        title: 'Default Country',
        description: 'Default ISO country',
        runtimeBehaviorKey: null,
        constraints: { required: true, minLength: 2, maxLength: 2, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
        updatedAtUtc: null,
        updatedByDisplayName: null,
      },
      {
        key: 'localization.defaultTimeZone',
        sectionKey: 'localization',
        valueType: 'String',
        defaultValue: 'Africa/Cairo',
        effectiveValue: 'Africa/Cairo',
        isOverridden: false,
        isEditable: true,
        isPublic: true,
        isSensitive: false,
        title: 'Default Time Zone',
        description: 'Default IANA timezone',
        runtimeBehaviorKey: null,
        constraints: { required: true, minLength: 1, maxLength: 100, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
        updatedAtUtc: null,
        updatedByDisplayName: null,
      },
      {
        key: 'localization.defaultCurrency',
        sectionKey: 'localization',
        valueType: 'Enum',
        defaultValue: 'EGP',
        effectiveValue: 'EGP',
        isOverridden: false,
        isEditable: true,
        isPublic: true,
        isSensitive: false,
        title: 'Default Currency',
        description: 'Default currency',
        runtimeBehaviorKey: null,
        constraints: { required: true, minLength: 3, maxLength: 3, minValue: null, maxValue: null, allowedValues: ['EGP'], requireHttpsUrl: false },
        updatedAtUtc: null,
        updatedByDisplayName: null,
      },
      {
        key: 'localization.dateFormat',
        sectionKey: 'localization',
        valueType: 'Enum',
        defaultValue: 'DD/MM/YYYY',
        effectiveValue: 'DD/MM/YYYY',
        isOverridden: false,
        isEditable: true,
        isPublic: true,
        isSensitive: false,
        title: 'Date Format',
        description: 'Display date format',
        runtimeBehaviorKey: null,
        constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: ['DD/MM/YYYY', 'MM/DD/YYYY', 'YYYY-MM-DD', 'DD MMM YYYY'], requireHttpsUrl: false },
        updatedAtUtc: null,
        updatedByDisplayName: null,
      },
      {
        key: 'localization.timeFormat',
        sectionKey: 'localization',
        valueType: 'Enum',
        defaultValue: '12h',
        effectiveValue: '12h',
        isOverridden: false,
        isEditable: true,
        isPublic: true,
        isSensitive: false,
        title: 'Time Format',
        description: '12h or 24h',
        runtimeBehaviorKey: null,
        constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: ['12h', '24h'], requireHttpsUrl: false },
        updatedAtUtc: null,
        updatedByDisplayName: null,
      },
      {
        key: 'localization.firstDayOfWeek',
        sectionKey: 'localization',
        valueType: 'Enum',
        defaultValue: 'Saturday',
        effectiveValue: 'Saturday',
        isOverridden: false,
        isEditable: true,
        isPublic: true,
        isSensitive: false,
        title: 'First Day of Week',
        description: 'First day of week',
        runtimeBehaviorKey: null,
        constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: ['Saturday', 'Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday'], requireHttpsUrl: false },
        updatedAtUtc: null,
        updatedByDisplayName: null,
      },
      {
        key: 'localization.numeralSystem',
        sectionKey: 'localization',
        valueType: 'Enum',
        defaultValue: 'Western',
        effectiveValue: 'Western',
        isOverridden: false,
        isEditable: true,
        isPublic: true,
        isSensitive: false,
        title: 'Numeral System',
        description: 'Western or ArabicIndic',
        runtimeBehaviorKey: null,
        constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: ['Western', 'ArabicIndic'], requireHttpsUrl: false },
        updatedAtUtc: null,
        updatedByDisplayName: null,
      },
    ]

    let locDetail: PlatformSettingSectionDetail = {
      sectionKey: 'localization',
      groupKey: 'core',
      title: 'Localization & Regional Settings',
      description: 'Configure languages, timezone, and formatting.',
      iconName: 'Globe',
      isImplemented: true,
      plannedStep: 3,
      canManage: true,
      canRestoreDefaults: true,
      version: 1,
      concurrencyStamp: 'loc-stamp-1',
      updatedAtUtc: null,
      updatedByDisplayName: null,
      settings: locSettings,
    }

    rolesServer.use(
      http.get(`${BASE_API}/platform/settings`, () =>
        HttpResponse.json({
          data: buildOverview({
            sections: baseOverview.sections.map((s) =>
              s.sectionKey === 'general'
                ? { ...s, sectionKey: 'localization', isImplemented: true }
                : s,
            ),
          }),
        }),
      ),
      http.get(`${BASE_API}/platform/settings/sections/localization`, () =>
        HttpResponse.json({ data: locDetail }),
      ),
      http.put(`${BASE_API}/platform/settings/sections/localization`, async ({ request }) => {
        const body = (await request.json()) as { values: Record<string, string | null> }
        locDetail = {
          ...locDetail,
          version: 2,
          concurrencyStamp: 'loc-stamp-2',
          settings: locDetail.settings.map((s) =>
            Object.prototype.hasOwnProperty.call(body.values, s.key)
              ? { ...s, effectiveValue: body.values[s.key], isOverridden: true }
              : s,
          ),
        }
        return HttpResponse.json({ data: locDetail })
      }),
    )

    renderWithProviders(
      <PlatformSettingsWorkspace
        activeSection="localization"
        onSectionChange={() => {}}
      />,
    )

    expect(await screen.findByText('Language Settings')).toBeInTheDocument()
    expect(screen.getByText('Regional Settings')).toBeInTheDocument()
    expect(screen.getByText('Date & Time Formatting')).toBeInTheDocument()
    expect(screen.getByText('Number Formatting')).toBeInTheDocument()
    expect(screen.getByText('Live Formatting Preview')).toBeInTheDocument()

    // Searchable Country combobox selects SA
    const countryTrigger = screen.getByRole('combobox', { name: /Default Country/i })
    await userEvent.click(countryTrigger)
    const countrySearch = await screen.findByPlaceholderText('Search country code or name...')
    await userEvent.type(countrySearch, 'Saudi')
    await userEvent.click(screen.getByRole('button', { name: /SA/i }))

    // Searchable Timezone combobox selects Asia/Riyadh
    const tzTrigger = screen.getByRole('combobox', { name: /Default Time Zone/i })
    await userEvent.click(tzTrigger)
    const tzSearch = await screen.findByPlaceholderText('Search IANA time zone...')
    await userEvent.type(tzSearch, 'Riyadh')
    await userEvent.click(screen.getByRole('button', { name: /Asia\/Riyadh/i }))

    expect(screen.getByText(/Time Zone: Asia\/Riyadh/i)).toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: 'Save Changes' }))
    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Restore Defaults' })).toBeInTheDocument()
    })
  })

  it('falls back safely when stored user language is disabled without erasing preference and hides header switcher', async () => {
    window.localStorage.setItem(USER_PREFERRED_LANGUAGE_STORAGE_KEY, 'ar')
    await act(async () => {
      await i18n.changeLanguage('ar')
    })

    rolesServer.use(
      http.get(`${BASE_API}/public/platform-config`, () =>
        HttpResponse.json({
          data: {
            configVersion: 3,
            generatedAtUtc: '2026-12-14T10:00:00Z',
            settings: {},
            localization: {
              defaultLanguage: 'en',
              enabledLanguages: ['en'],
              defaultCountry: 'EG',
              defaultTimeZone: 'Africa/Cairo',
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

    function LocalizationSyncProbe() {
      usePublicLocalizationSync()
      return <ShellHeader />
    }

    renderWithProviders(
      <SidebarProvider>
        <PageHeaderSlotProvider>
          <LocalizationSyncProbe />
        </PageHeaderSlotProvider>
      </SidebarProvider>,
    )

    await waitFor(() => {
      expect(i18n.language).toBe('en')
    })
    // Stored preference preserved in localStorage
    expect(window.localStorage.getItem(USER_PREFERRED_LANGUAGE_STORAGE_KEY)).toBe('ar')
    // Header language toggle hidden when only 1 language is enabled
    expect(screen.queryByRole('button', { name: /التبديل إلى العربية|Switch to English/i })).not.toBeInTheDocument()

    window.localStorage.removeItem(USER_PREFERRED_LANGUAGE_STORAGE_KEY)
  })

  it('renders Step 4 Authentication Settings editor, provider statuses, accessibility warnings, high-impact confirmation, and restore defaults', async () => {
    await act(async () => {
      await i18n.changeLanguage('en')
    })

    let authDetail: PlatformSettingSectionDetail = {
      sectionKey: 'authentication',
      groupKey: 'accessSecurity',
      title: 'Authentication',
      description: 'Registration, sign-in methods, OTP, and recovery.',
      iconName: 'KeyRound',
      isImplemented: true,
      plannedStep: 4,
      canManage: true,
      canRestoreDefaults: true,
      version: 1,
      concurrencyStamp: 'auth-stamp-1',
      updatedAtUtc: null,
      updatedByDisplayName: null,
      settings: [
        {
          key: 'authentication.customerRegistrationEnabled',
          sectionKey: 'authentication',
          valueType: 'Boolean',
          defaultValue: 'true',
          effectiveValue: 'true',
          isOverridden: false,
          isEditable: true,
          isPublic: true,
          isSensitive: false,
          title: 'Public Customer Registration',
          description: 'Allow new customer accounts.',
          runtimeBehaviorKey: null,
          constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'authentication.businessRegistrationEnabled',
          sectionKey: 'authentication',
          valueType: 'Boolean',
          defaultValue: 'true',
          effectiveValue: 'true',
          isOverridden: false,
          isEditable: true,
          isPublic: true,
          isSensitive: false,
          title: 'Public Business Registration',
          description: 'Allow self-service business sign-up.',
          runtimeBehaviorKey: null,
          constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'authentication.invitationRegistrationEnabled',
          sectionKey: 'authentication',
          valueType: 'Boolean',
          defaultValue: 'true',
          effectiveValue: 'true',
          isOverridden: false,
          isEditable: true,
          isPublic: false,
          isSensitive: false,
          title: 'Invitation-Based Registration',
          description: 'Allow issuing new invitations.',
          runtimeBehaviorKey: null,
          constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'authentication.emailPasswordEnabled',
          sectionKey: 'authentication',
          valueType: 'Boolean',
          defaultValue: 'true',
          effectiveValue: 'true',
          isOverridden: false,
          isEditable: true,
          isPublic: true,
          isSensitive: false,
          title: 'Email & Password Sign-In',
          description: 'Allow standard password sign-in.',
          runtimeBehaviorKey: null,
          constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'authentication.googleEnabled',
          sectionKey: 'authentication',
          valueType: 'Boolean',
          defaultValue: 'true',
          effectiveValue: 'true',
          isOverridden: false,
          isEditable: true,
          isPublic: true,
          isSensitive: false,
          title: 'Google Sign-In',
          description: 'Allow Google OAuth.',
          runtimeBehaviorKey: null,
          constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'authentication.facebookEnabled',
          sectionKey: 'authentication',
          valueType: 'Boolean',
          defaultValue: 'true',
          effectiveValue: 'true',
          isOverridden: false,
          isEditable: true,
          isPublic: true,
          isSensitive: false,
          title: 'Facebook Sign-In',
          description: 'Allow Facebook OAuth.',
          runtimeBehaviorKey: null,
          constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'authentication.emailVerificationRequired',
          sectionKey: 'authentication',
          valueType: 'Boolean',
          defaultValue: 'true',
          effectiveValue: 'true',
          isOverridden: false,
          isEditable: true,
          isPublic: true,
          isSensitive: false,
          title: 'Require Email Verification',
          description: 'Require OTP verification.',
          runtimeBehaviorKey: null,
          constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'authentication.otpExpiryMinutes',
          sectionKey: 'authentication',
          valueType: 'Integer',
          defaultValue: '10',
          effectiveValue: '10',
          isOverridden: false,
          isEditable: true,
          isPublic: false,
          isSensitive: false,
          title: 'OTP Expiration (Minutes)',
          description: 'OTP expiry.',
          runtimeBehaviorKey: null,
          constraints: { required: true, minLength: null, maxLength: null, minValue: 1, maxValue: 30, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'authentication.otpResendCooldownSeconds',
          sectionKey: 'authentication',
          valueType: 'Integer',
          defaultValue: '0',
          effectiveValue: '0',
          isOverridden: false,
          isEditable: true,
          isPublic: true,
          isSensitive: false,
          title: 'OTP Resend Cooldown (Seconds)',
          description: 'Cooldown.',
          runtimeBehaviorKey: null,
          constraints: { required: true, minLength: null, maxLength: null, minValue: 0, maxValue: 600, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'authentication.otpMaxVerificationAttempts',
          sectionKey: 'authentication',
          valueType: 'Integer',
          defaultValue: '0',
          effectiveValue: '0',
          isOverridden: false,
          isEditable: true,
          isPublic: false,
          isSensitive: false,
          title: 'Maximum OTP Verification Attempts',
          description: 'Attempt limit.',
          runtimeBehaviorKey: null,
          constraints: { required: true, minLength: null, maxLength: null, minValue: 0, maxValue: 20, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'authentication.otpVerifiedWindowMinutes',
          sectionKey: 'authentication',
          valueType: 'Integer',
          defaultValue: '30',
          effectiveValue: '30',
          isOverridden: false,
          isEditable: true,
          isPublic: false,
          isSensitive: false,
          title: 'Verified OTP Validity Window (Minutes)',
          description: 'Verified window.',
          runtimeBehaviorKey: null,
          constraints: { required: true, minLength: null, maxLength: null, minValue: 5, maxValue: 120, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'authentication.invitationExpiryHours',
          sectionKey: 'authentication',
          valueType: 'Integer',
          defaultValue: '48',
          effectiveValue: '48',
          isOverridden: false,
          isEditable: true,
          isPublic: false,
          isSensitive: false,
          title: 'Invitation Expiration (Hours)',
          description: 'Invite lifetime.',
          runtimeBehaviorKey: null,
          constraints: { required: true, minLength: null, maxLength: null, minValue: 1, maxValue: 720, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'authentication.passwordResetExpiryMinutes',
          sectionKey: 'authentication',
          valueType: 'Integer',
          defaultValue: '60',
          effectiveValue: '60',
          isOverridden: false,
          isEditable: true,
          isPublic: false,
          isSensitive: false,
          title: 'Admin Password Reset Expiration (Minutes)',
          description: 'Admin reset lifetime.',
          runtimeBehaviorKey: null,
          constraints: { required: true, minLength: null, maxLength: null, minValue: 5, maxValue: 1440, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'authentication.emailChangeExpiryHours',
          sectionKey: 'authentication',
          valueType: 'Integer',
          defaultValue: '24',
          effectiveValue: '24',
          isOverridden: false,
          isEditable: true,
          isPublic: false,
          isSensitive: false,
          title: 'Email Change Verification Expiration (Hours)',
          description: 'Email change lifetime.',
          runtimeBehaviorKey: null,
          constraints: { required: true, minLength: null, maxLength: null, minValue: 1, maxValue: 168, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
      ],
    }

    rolesServer.use(
      http.get(`${BASE_API}/platform/settings`, () =>
        HttpResponse.json({
          data: buildOverview({
            sections: [
              {
                sectionKey: 'authentication',
                groupKey: 'accessSecurity',
                order: 3,
                title: 'Authentication',
                description: 'Registration, sign-in methods, OTP, and recovery.',
                iconName: 'KeyRound',
                isImplemented: true,
                plannedStep: 4,
                canView: true,
                canManage: true,
                version: authDetail.version,
                concurrencyStamp: authDetail.concurrencyStamp,
                overriddenCount: 0,
                updatedAtUtc: null,
                updatedByDisplayName: null,
              },
            ],
          }),
        }),
      ),
      http.get(`${BASE_API}/platform/settings/sections/authentication`, () =>
        HttpResponse.json({ data: authDetail }),
      ),
      http.get(`${BASE_API}/platform/settings/authentication/status`, () =>
        HttpResponse.json({
          data: {
            providers: [
              { providerKey: 'emailPassword', isSupported: true, isWebConfigured: true, isMobileConfigured: true, isEnabled: true, effectiveStatus: 'Available' },
              { providerKey: 'google', isSupported: true, isWebConfigured: false, isMobileConfigured: true, isEnabled: true, effectiveStatus: 'Available' },
              { providerKey: 'facebook', isSupported: true, isWebConfigured: false, isMobileConfigured: false, isEnabled: true, effectiveStatus: 'NotConfigured' },
              { providerKey: 'apple', isSupported: false, isWebConfigured: false, isMobileConfigured: false, isEnabled: false, effectiveStatus: 'NotSupported' },
            ],
            phoneVerificationSupported: false,
            accessibility: {
              totalActiveUsers: 12,
              usersWithPassword: 12,
              usersWithGoogle: 2,
              usersWithFacebook: 0,
              passwordOnlyUsers: 10,
              googleOnlyUsers: 0,
              facebookOnlyUsers: 0,
              activeAdminsCount: 2,
              activeAdminsWithPassword: 2,
              activeAdminsWithGoogle: 1,
              activeAdminsWithFacebook: 0,
            },
          },
        }),
      ),
      http.put(`${BASE_API}/platform/settings/sections/authentication`, async ({ request }) => {
        const body = (await request.json()) as { values: Record<string, string | null> }
        authDetail = {
          ...authDetail,
          version: 2,
          concurrencyStamp: 'auth-stamp-2',
          settings: authDetail.settings.map((s) =>
            Object.prototype.hasOwnProperty.call(body.values, s.key)
              ? { ...s, effectiveValue: body.values[s.key] ?? s.defaultValue, isOverridden: true }
              : s,
          ),
        }
        return HttpResponse.json({ data: authDetail })
      }),
    )

    renderWithPageHeader(
      <PlatformSettingsWorkspace
        activeSection="authentication"
        onSectionChange={() => {}}
      />,
    )

    await waitFor(() => {
      expect(screen.getByText('Registration Policies')).toBeInTheDocument()
    })
    expect(screen.getByText('Apple Sign-In')).toBeInTheDocument()
    expect(screen.getByText('Phone Verification (SMS)')).toBeInTheDocument()
    expect(screen.getAllByText('Not Supported').length).toBeGreaterThanOrEqual(2)
    expect(screen.getByText(/Password-only accounts: 10/i)).toBeInTheDocument()

    // Toggle Email & Password off -> shows accessibility warning & requires high-impact confirmation
    await userEvent.click(screen.getByRole('switch', { name: 'Email & Password Sign-In' }))
    expect(screen.getAllByText(/10 active user\(s\) currently have only password sign-in/i).length).toBeGreaterThanOrEqual(1)

    await userEvent.click(screen.getByRole('button', { name: 'Save Changes' }))
    await waitFor(() => {
      expect(screen.getByText('Confirm High-Impact Authentication Change')).toBeInTheDocument()
    })
    await userEvent.click(screen.getByRole('button', { name: 'Apply Authentication Changes' }))
    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Restore Defaults' })).toBeInTheDocument()
    })
  })

  it('reflects public authentication configuration in LoginForm and OTP resend cooldown in PasswordFlowForm', async () => {
    await act(async () => {
      await i18n.changeLanguage('en')
    })

    rolesServer.use(
      http.get(`${BASE_API}/public/platform-config`, () =>
        HttpResponse.json({
          data: {
            configVersion: 4,
            generatedAtUtc: '2026-12-14T10:00:00Z',
            settings: {},
            authentication: {
              customerRegistrationEnabled: false,
              businessRegistrationEnabled: true,
              businessRegistrationAvailable: false,
              emailPasswordEnabled: false,
              googleEnabled: false,
              facebookEnabled: false,
              appleEnabled: false,
              emailVerificationRequired: true,
              otpResendCooldownSeconds: 45,
            },
          },
        }),
      ),
      http.post(`${BASE_API}/Auth/forgot-password`, () =>
        HttpResponse.json(
          { message: 'Please wait 45 seconds before requesting another verification code.' },
          { status: 429, headers: { 'Retry-After': '45' } },
        ),
      ),
    )

    renderWithProviders(<LoginForm />)
    await waitFor(() => {
      expect(
        screen.getByText(/Standard email and password sign-in is currently disabled/i),
      ).toBeInTheDocument()
    })

    if (typeof document.elementFromPoint !== 'function') {
      document.elementFromPoint = () => null
    }
    const view = renderWithProviders(<PasswordFlowForm mode="set" initialEmail="admin@taboor.com" />)
    const resendBtn = screen.getByRole('button', { name: /Code expired\? Request a new code/i })
    await userEvent.click(resendBtn)
    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Resend available in 45s/i })).toBeDisabled()
    })
    view.unmount()
    cleanup()
  })

  it('orders weekdays according to configured firstDayOfWeek in getOrderedWeekDays', () => {
    expect(getOrderedWeekDays('Saturday')[0]).toBe('Saturday')
    expect(getOrderedWeekDays('Sunday')[0]).toBe('Sunday')
    expect(getOrderedWeekDays('Monday')).toEqual([
      'Monday',
      'Tuesday',
      'Wednesday',
      'Thursday',
      'Friday',
      'Saturday',
      'Sunday',
    ])
  })

  it('renders Step 5 Security Settings groups, validates cross-field bounds, confirms high-impact saves, and updates public password checklist', async () => {
    await act(async () => {
      await i18n.changeLanguage('en')
    })

    const buildSecurityDetail = (overridden = false): PlatformSettingSectionDetail => ({
      sectionKey: 'security',
      groupKey: 'accessSecurity',
      title: 'Security & Sessions',
      description: 'Password policy, lockout, token lifetimes, sessions, and notifications.',
      iconName: 'ShieldCheck',
      isImplemented: true,
      plannedStep: 5,
      canManage: true,
      canRestoreDefaults: true,
      version: overridden ? 2 : 1,
      concurrencyStamp: overridden ? 'sec-2' : 'sec-1',
      updatedAtUtc: '2026-12-14T16:00:00Z',
      updatedByDisplayName: 'Taboor Admin',
      settings: [
        {
          key: 'security.passwordMinLength',
          sectionKey: 'security',
          valueType: 'Integer',
          defaultValue: '8',
          effectiveValue: overridden ? '10' : '8',
          isOverridden: overridden,
          isEditable: true,
          isPublic: true,
          isSensitive: false,
          title: 'Minimum Password Length',
          description: 'Minimum characters',
          runtimeBehaviorKey: 'Security.PasswordMinLength',
          constraints: { required: true, minLength: null, maxLength: null, minValue: 6, maxValue: 64, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'security.passwordMaxLength',
          sectionKey: 'security',
          valueType: 'Integer',
          defaultValue: '128',
          effectiveValue: '128',
          isOverridden: false,
          isEditable: true,
          isPublic: true,
          isSensitive: false,
          title: 'Maximum Password Length',
          description: 'Maximum characters',
          runtimeBehaviorKey: 'Security.PasswordMaxLength',
          constraints: { required: true, minLength: null, maxLength: null, minValue: 32, maxValue: 256, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'security.passwordRequireUppercase',
          sectionKey: 'security',
          valueType: 'Boolean',
          defaultValue: 'true',
          effectiveValue: 'true',
          isOverridden: false,
          isEditable: true,
          isPublic: true,
          isSensitive: false,
          title: 'Require Uppercase Letter',
          description: 'Require uppercase',
          runtimeBehaviorKey: 'Security.PasswordRequireUppercase',
          constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'security.passwordRequireLowercase',
          sectionKey: 'security',
          valueType: 'Boolean',
          defaultValue: 'false',
          effectiveValue: 'false',
          isOverridden: false,
          isEditable: true,
          isPublic: true,
          isSensitive: false,
          title: 'Require Lowercase Letter',
          description: 'Require lowercase',
          runtimeBehaviorKey: 'Security.PasswordRequireLowercase',
          constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'security.passwordRequireDigit',
          sectionKey: 'security',
          valueType: 'Boolean',
          defaultValue: 'true',
          effectiveValue: 'true',
          isOverridden: false,
          isEditable: true,
          isPublic: true,
          isSensitive: false,
          title: 'Require Digit',
          description: 'Require digit',
          runtimeBehaviorKey: 'Security.PasswordRequireDigit',
          constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'security.passwordRequireNonAlphanumeric',
          sectionKey: 'security',
          valueType: 'Boolean',
          defaultValue: 'false',
          effectiveValue: 'false',
          isOverridden: false,
          isEditable: true,
          isPublic: true,
          isSensitive: false,
          title: 'Require Special Character',
          description: 'Require symbol',
          runtimeBehaviorKey: 'Security.PasswordRequireNonAlphanumeric',
          constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'security.accountLockoutEnabled',
          sectionKey: 'security',
          valueType: 'Boolean',
          defaultValue: 'true',
          effectiveValue: 'true',
          isOverridden: false,
          isEditable: true,
          isPublic: false,
          isSensitive: false,
          title: 'Enable Account Lockout',
          description: 'Lockout',
          runtimeBehaviorKey: 'Security.AccountLockoutEnabled',
          constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'security.refreshTokenExpiryDays',
          sectionKey: 'security',
          valueType: 'Integer',
          defaultValue: '7',
          effectiveValue: '7',
          isOverridden: false,
          isEditable: true,
          isPublic: false,
          isSensitive: false,
          title: 'Refresh Token Lifetime (Days)',
          description: 'Refresh days',
          runtimeBehaviorKey: 'Security.RefreshTokenExpiryDays',
          constraints: { required: true, minLength: null, maxLength: null, minValue: 1, maxValue: 90, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'security.rememberMeExpiryDays',
          sectionKey: 'security',
          valueType: 'Integer',
          defaultValue: '30',
          effectiveValue: '30',
          isOverridden: false,
          isEditable: true,
          isPublic: false,
          isSensitive: false,
          title: 'Remember Me Lifetime (Days)',
          description: 'Remember days',
          runtimeBehaviorKey: 'Security.RememberMeExpiryDays',
          constraints: { required: true, minLength: null, maxLength: null, minValue: 1, maxValue: 365, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
        {
          key: 'security.maxConcurrentSessions',
          sectionKey: 'security',
          valueType: 'Integer',
          defaultValue: null,
          effectiveValue: null,
          isOverridden: false,
          isEditable: true,
          isPublic: false,
          isSensitive: false,
          title: 'Max Concurrent Active Sessions',
          description: 'Unlimited when blank',
          runtimeBehaviorKey: 'Security.MaxConcurrentSessions',
          constraints: { required: false, minLength: null, maxLength: null, minValue: 1, maxValue: 50, allowedValues: null, requireHttpsUrl: false },
          updatedAtUtc: null,
          updatedByDisplayName: null,
        },
      ],
    })

    let savedReason: string | null = null
    let isSaved = false

    rolesServer.use(
      http.get(`${BASE_API}/platform/settings`, () =>
        HttpResponse.json({
          data: buildOverview({
            sections: [
              ...buildOverview().sections.filter(
                (s) =>
                  ![
                    'announcements',
                    'maintenance',
                    'legal',
                    'systemHealth',
                    'mobileApp',
                  ].includes(s.sectionKey),
              ),
              {
                sectionKey: 'security',
                groupKey: 'accessSecurity',
                order: 5,
                title: 'Security & Sessions',
                description: 'Password policy, lockout, token lifetimes, sessions, and notifications.',
                iconName: 'ShieldCheck',
                isImplemented: true,
                plannedStep: 5,
                canView: true,
                canManage: true,
                version: isSaved ? 2 : 1,
                concurrencyStamp: isSaved ? 'sec-2' : 'sec-1',
                overriddenCount: isSaved ? 1 : 0,
                updatedAtUtc: '2026-12-14T16:00:00Z',
                updatedByDisplayName: 'Taboor Admin',
              },
            ],
          }),
        }),
      ),
      http.get(`${BASE_API}/platform/settings/sections/security`, () =>
        HttpResponse.json({ data: buildSecurityDetail(isSaved) }),
      ),
      http.put(`${BASE_API}/platform/settings/sections/security`, async ({ request }) => {
        const body = (await request.json()) as { reason?: string | null }
        savedReason = body.reason ?? null
        isSaved = true
        return HttpResponse.json({ data: buildSecurityDetail(true) })
      }),
    )

    renderWithProviders(
      <PlatformSettingsWorkspace
        activeSection="security"
        onSectionChange={() => {}}
      />,
    )

    const minLenInput = await screen.findByLabelText(/Minimum Password Length/i)
    expect(screen.getByText('Security Policy Summary')).toBeInTheDocument()
    expect(screen.getByText('Always Enforced')).toBeInTheDocument()

    // Cross-field validation: RememberMe < RefreshToken
    const refreshInput = screen.getByLabelText(/Refresh Token Lifetime/i)
    const rememberInput = screen.getByLabelText(/Remember Me Lifetime/i)
    await userEvent.clear(refreshInput)
    await userEvent.type(refreshInput, '45')
    expect(
      screen.getByText('Remember Me lifetime cannot be shorter than standard Refresh Token lifetime.'),
    ).toBeInTheDocument()
    await userEvent.clear(rememberInput)
    await userEvent.type(rememberInput, '60')

    await userEvent.clear(minLenInput)
    await userEvent.type(minLenInput, '10')

    await userEvent.click(screen.getByRole('button', { name: 'Save Changes' }))
    expect(await screen.findByText('Confirm Security Policy Changes')).toBeInTheDocument()
    const reasonInput = screen.getByPlaceholderText(/Explain why this authentication policy is changing/i)
    await userEvent.type(reasonInput, 'Tighten security baseline')
    await userEvent.click(screen.getByRole('button', { name: 'Apply Security Changes' }))

    await waitFor(() => {
      expect(savedReason).toBe('Tighten security baseline')
    })
  })

  it('supports Step 6 Email Settings, SMTP test connection, Template Editor, Publish, Test Send, and Delivery Logs', async () => {
    const emailSectionDetail: PlatformSettingSectionDetail = {
      sectionKey: 'email',
      groupKey: 'communications',
      title: 'Email & Templates',
      description: 'Sender identity, SMTP status, templates, and delivery logs.',
      iconName: 'Mail',
      isImplemented: true,
      plannedStep: 6,
      canManage: true,
      canRestoreDefaults: true,
      version: 1,
      concurrencyStamp: 'email-stamp-1',
      updatedAtUtc: '2026-12-14T10:00:00Z',
      updatedByDisplayName: 'Taboor Admin',
      settings: [
        {
          key: 'email.senderNameEn',
          sectionKey: 'email',
          valueType: 'String',
          defaultValue: '',
          effectiveValue: 'Taboor',
          isOverridden: true,
          isEditable: true,
          isPublic: false,
          isSensitive: false,
          title: 'Sender Display Name (English)',
          description: 'English sender name.',
          runtimeBehaviorKey: 'EmailSender.DisplayNameEn',
          updatedAtUtc: null,
          updatedByDisplayName: null,
          constraints: { required: false, minLength: null, maxLength: 100, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
        },
        {
          key: 'email.senderNameAr',
          sectionKey: 'email',
          valueType: 'String',
          defaultValue: '',
          effectiveValue: 'طابور',
          isOverridden: true,
          isEditable: true,
          isPublic: false,
          isSensitive: false,
          title: 'Sender Display Name (Arabic)',
          description: 'Arabic sender name.',
          runtimeBehaviorKey: 'EmailSender.DisplayNameAr',
          updatedAtUtc: null,
          updatedByDisplayName: null,
          constraints: { required: false, minLength: null, maxLength: 100, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
        },
        {
          key: 'email.senderEmail',
          sectionKey: 'email',
          valueType: 'Email',
          defaultValue: '',
          effectiveValue: 'noreply@taboor.app',
          isOverridden: true,
          isEditable: true,
          isPublic: false,
          isSensitive: false,
          title: 'Sender Email Address',
          description: 'From email address.',
          runtimeBehaviorKey: 'EmailSender.FromEmail',
          updatedAtUtc: null,
          updatedByDisplayName: null,
          constraints: { required: false, minLength: null, maxLength: 256, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
        },
        {
          key: 'email.replyToEmail',
          sectionKey: 'email',
          valueType: 'Email',
          defaultValue: '',
          effectiveValue: 'support@taboor.app',
          isOverridden: true,
          isEditable: true,
          isPublic: false,
          isSensitive: false,
          title: 'Reply-To Email Address',
          description: 'Reply-To email address.',
          runtimeBehaviorKey: 'EmailSender.ReplyTo',
          updatedAtUtc: null,
          updatedByDisplayName: null,
          constraints: { required: false, minLength: null, maxLength: 256, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
        },
      ],
    }

    let draftSubjectEn = 'Verify your email - {{PlatformName}}'
    let draftHtmlEn = '<p>Code: <strong>{{OtpCode}}</strong> valid for {{ExpiryMinutes}} min</p>'
    const publishedVersion = null as number | null
    let connectionTested = false
    let testEmailSentTo: string | null = null

    rolesServer.use(
      http.get(`${BASE_API}/platform/settings`, () =>
        HttpResponse.json({
          data: buildOverview({
            sections: [
              ...buildOverview().sections.filter(
                (s) =>
                  ![
                    'announcements',
                    'maintenance',
                    'legal',
                    'systemHealth',
                    'mobileApp',
                  ].includes(s.sectionKey),
              ),
              {
                sectionKey: 'email',
                groupKey: 'communications',
                order: 6,
                title: 'Email & Templates',
                description: 'Email config & templates.',
                iconName: 'Mail',
                isImplemented: true,
                plannedStep: 6,
                canView: true,
                canManage: true,
                version: 1,
                concurrencyStamp: 'email-stamp-1',
                overriddenCount: 4,
                updatedAtUtc: '2026-12-14T10:00:00Z',
                updatedByDisplayName: 'Taboor Admin',
              },
            ],
          }),
        }),
      ),
      http.get(`${BASE_API}/platform/settings/sections/email`, () =>
        HttpResponse.json({ data: emailSectionDetail }),
      ),
      http.get(`${BASE_API}/platform/settings/email/status`, () =>
        HttpResponse.json({
          data: {
            isConfigured: true,
            providerName: 'GoogleSMTP',
            host: 'smtp.gmail.com',
            port: 587,
            securityMode: 'StartTls',
            credentialsConfigured: true,
            maskedUsername: 'ta***@gmail.com',
            effectiveSenderNameEn: 'Taboor',
            effectiveSenderNameAr: 'طابور',
            effectiveSenderEmail: 'noreply@taboor.app',
            replyToEmail: 'support@taboor.app',
            senderDiffersFromSmtpMailbox: true,
            effectiveStatus: connectionTested ? 'ConnectionVerified' : 'Configured',
            lastSuccessfulSubmissionUtc: null,
            lastFailedSubmissionUtc: null,
            registeredTemplatesCount: 9,
            customPublishedTemplatesCount: publishedVersion ? 1 : 0,
            draftTemplatesCount: 1,
          },
        }),
      ),
      http.post(`${BASE_API}/platform/settings/email/test-connection`, () => {
        connectionTested = true
        return HttpResponse.json({
          data: {
            success: true,
            status: 'ConnectionVerified',
            message: 'SMTP connection verified.',
            host: 'smtp.gmail.com',
            port: 587,
            securityMode: 'StartTls',
            testedAtUtc: '2026-12-14T12:00:00Z',
            durationMs: 42,
          },
        })
      }),
      http.get(`${BASE_API}/platform/settings/email/templates`, () =>
        HttpResponse.json({
          data: [
            {
              templateKey: 'auth.verification_otp',
              category: 'AccountAndAuth',
              title: 'Email Verification OTP',
              description: 'Sends a 6-digit verification code.',
              triggerOperation: 'SendVerificationCodeCommandHandler',
              contractVersion: 1,
              isSecurityCritical: true,
              supportsCustomization: true,
              effectiveStatus: publishedVersion ? 'Published' : 'Default',
              activeVersionNumber: publishedVersion,
              hasDraft: true,
              hasContractWarning: false,
              lastUpdatedAtUtc: '2026-12-14T10:00:00Z',
              lastUpdatedByDisplayName: 'Taboor Admin',
              lastPublishedAtUtc: null,
              lastPublishedByDisplayName: null,
            },
          ],
        }),
      ),
      http.get(`${BASE_API}/platform/settings/email/templates/auth.verification_otp`, () =>
        HttpResponse.json({
          data: {
            templateKey: 'auth.verification_otp',
            category: 'AccountAndAuth',
            title: 'Email Verification OTP',
            description: 'Sends a 6-digit verification code.',
            triggerOperation: 'SendVerificationCodeCommandHandler',
            contractVersion: 1,
            isSecurityCritical: true,
            supportsCustomization: true,
            effectiveStatus: publishedVersion ? 'Published' : 'Default',
            defaultSubjectEn: 'Verify your email - {{PlatformName}}',
            defaultHtmlEn: '<p>Code: <strong>{{OtpCode}}</strong> valid for {{ExpiryMinutes}} min</p>',
            defaultSubjectAr: 'تحقق من بريدك - {{PlatformName}}',
            defaultHtmlAr: '<p>الرمز: <strong>{{OtpCode}}</strong> صالح لمدة {{ExpiryMinutes}} دقيقة</p>',
            draft: {
              subjectEn: draftSubjectEn,
              htmlEn: draftHtmlEn,
              visualBlocksEnJson: null,
              subjectAr: 'تحقق من بريدك - {{PlatformName}}',
              htmlAr: '<p>الرمز: <strong>{{OtpCode}}</strong> صالح لمدة {{ExpiryMinutes}} دقيقة</p>',
              visualBlocksArJson: null,
              contractVersion: 1,
              updatedAtUtc: '2026-12-14T10:00:00Z',
              updatedByDisplayName: 'Taboor Admin',
              concurrencyStamp: 'draft-stamp-1',
            },
            published: publishedVersion
              ? {
                  versionId: 'v-1',
                  versionNumber: publishedVersion,
                  contractVersion: 1,
                  subjectEn: draftSubjectEn,
                  htmlEn: draftHtmlEn,
                  visualBlocksEnJson: null,
                  subjectAr: 'تحقق من بريدك - {{PlatformName}}',
                  htmlAr: '<p>الرمز: <strong>{{OtpCode}}</strong> صالح لمدة {{ExpiryMinutes}} دقيقة</p>',
                  visualBlocksArJson: null,
                  publicationNote: 'Publish v1',
                  publishedAtUtc: '2026-12-14T12:00:00Z',
                  publishedByDisplayName: 'Taboor Admin',
                }
              : null,
            variables: [
              {
                name: 'OtpCode',
                type: 'SensitiveText',
                required: true,
                isSensitive: true,
                description: 'Verification code',
                sampleValue: '482910',
              },
              {
                name: 'ExpiryMinutes',
                type: 'Integer',
                required: true,
                isSensitive: false,
                description: 'Expiry minutes',
                sampleValue: '10',
              },
            ],
            draftValidation: { isValid: true, errors: [], warnings: [] },
          },
        }),
      ),
      http.put(`${BASE_API}/platform/settings/email/templates/auth.verification_otp/draft`, async ({ request }) => {
        const body = (await request.json()) as { subjectEn?: string; htmlEn?: string }
        draftSubjectEn = body.subjectEn ?? draftSubjectEn
        draftHtmlEn = body.htmlEn ?? draftHtmlEn
        return HttpResponse.json({
          data: {
            templateKey: 'auth.verification_otp',
            category: 'AccountAndAuth',
            title: 'Email Verification OTP',
            description: 'Sends a 6-digit verification code.',
            triggerOperation: 'SendVerificationCodeCommandHandler',
            contractVersion: 1,
            isSecurityCritical: true,
            supportsCustomization: true,
            effectiveStatus: 'Draft',
            defaultSubjectEn: 'Verify your email - {{PlatformName}}',
            defaultHtmlEn: '<p>Code: <strong>{{OtpCode}}</strong> valid for {{ExpiryMinutes}} min</p>',
            defaultSubjectAr: 'تحقق من بريدك - {{PlatformName}}',
            defaultHtmlAr: '<p>الرمز: <strong>{{OtpCode}}</strong> صالح لمدة {{ExpiryMinutes}} دقيقة</p>',
            draft: {
              subjectEn: draftSubjectEn,
              htmlEn: draftHtmlEn,
              visualBlocksEnJson: null,
              subjectAr: 'تحقق من بريدك - {{PlatformName}}',
              htmlAr: '<p>الرمز: <strong>{{OtpCode}}</strong> صالح لمدة {{ExpiryMinutes}} دقيقة</p>',
              visualBlocksArJson: null,
              contractVersion: 1,
              updatedAtUtc: '2026-12-14T10:05:00Z',
              updatedByDisplayName: 'Taboor Admin',
              concurrencyStamp: 'draft-stamp-2',
            },
            published: null,
            variables: [],
            draftValidation: { isValid: true, errors: [], warnings: [] },
          },
        })
      }),
      http.post(`${BASE_API}/platform/settings/email/templates/auth.verification_otp/preview`, () =>
        HttpResponse.json({
          data: {
            templateKey: 'auth.verification_otp',
            language: 'en',
            sourceMode: 'draft',
            subject: 'Verify your email - Taboor',
            sanitizedHtml: '<p>Code: <strong>482910</strong> valid for 10 min</p>',
            plainText: 'Code: 482910 valid for 10 min',
            validation: {
              isValid: true,
              errors: [],
              warnings: [
                {
                  severity: 'Warning',
                  code: 'Email.Warning.LongSubject',
                  message: 'Subject exceeds 78 characters.',
                  language: 'en',
                  field: 'subject',
                  lineNumber: 2,
                  columnNumber: 4,
                  suggestedFix: null,
                },
              ],
            },
          },
        }),
      ),
      http.post(`${BASE_API}/platform/settings/email/templates/auth.verification_otp/send-test`, async ({ request }) => {
        const body = (await request.json()) as { recipientEmail: string }
        testEmailSentTo = body.recipientEmail
        return HttpResponse.json({
          data: {
            id: 'log-test-1',
            templateKey: 'auth.verification_otp',
            templateTitle: 'Email Verification OTP',
            effectiveVersionNumber: null,
            isDefaultTemplate: true,
            usedFallback: false,
            fallbackReason: null,
            language: 'en',
            deliveryPurpose: 'Test',
            isTest: true,
            recipientDisplay: body.recipientEmail,
            recipientMasked: false,
            status: 'Submitted',
            attemptCount: 1,
            failureCategory: null,
            safeFailureSummary: null,
            correlationId: 'corr-1',
            createdAtUtc: '2026-12-14T12:00:00Z',
            submittedAtUtc: '2026-12-14T12:00:00Z',
          },
        })
      }),
      http.get(`${BASE_API}/platform/settings/email/delivery-logs`, () =>
        HttpResponse.json({
          data: {
            items: [
              {
                id: 'log-1',
                templateKey: 'auth.verification_otp',
                templateTitle: 'Email Verification OTP',
                effectiveVersionNumber: null,
                isDefaultTemplate: true,
                usedFallback: false,
                fallbackReason: null,
                language: 'en',
                deliveryPurpose: 'Verification',
                isTest: false,
                recipientDisplay: 'u***@example.com',
                recipientMasked: true,
                status: 'Submitted',
                attemptCount: 1,
                failureCategory: null,
                safeFailureSummary: null,
                correlationId: 'corr-log-1',
                createdAtUtc: '2026-12-14T12:00:00Z',
                submittedAtUtc: '2026-12-14T12:00:00Z',
              },
            ],
            totalCount: 1,
            pageNumber: 1,
            pageSize: 20,
          },
        }),
      ),
    )

    renderWithProviders(
      <PlatformSettingsWorkspace
        activeSection="email"
        onSectionChange={() => {}}
      />,
    )

    // 1. Config tab & SMTP test connection
    expect(await screen.findByDisplayValue('noreply@taboor.app')).toBeInTheDocument()
    expect(await screen.findByText(/smtp\.gmail\.com/)).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: /Test Connection/i }))
    await waitFor(() => {
      expect(connectionTested).toBe(true)
    })

    // 2. Templates tab -> open editor -> preview -> test send
    await userEvent.click(screen.getByRole('tab', { name: /Email Templates/i }))
    expect(await screen.findByText('Email Verification OTP')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: /^Edit$/i }))

    const previewFrame = await screen.findByTitle(/Preview/i)
    expect(previewFrame).toBeInTheDocument()
    expect(previewFrame).toHaveAttribute('sandbox', '')
    expect(previewFrame.getAttribute('srcdoc')).toContain("default-src 'none'")
    const { buildIsolatedPreviewSrcDoc } = await import(
      '#/feature/settings/components/email/EmailLivePreviewFrame'
    )
    expect(buildIsolatedPreviewSrcDoc('<html><head></head><body>Hi</body></html>')).toContain(
      "form-action 'none'",
    )
    await userEvent.click(screen.getByRole('button', { name: /Send Test/i }))
    const recipientInput = await screen.findByPlaceholderText(/admin@taboor\.com/i)
    await userEvent.clear(recipientInput)
    await userEvent.type(recipientInput, 'qa@taboor.app')
    const dialog = screen.getByRole('dialog')
    await userEvent.click(within(dialog).getByRole('button', { name: /Send Test/i }))
    await waitFor(() => {
      expect(testEmailSentTo).toBe('qa@taboor.app')
    })
    await userEvent.click(within(dialog).getByRole('button', { name: /Cancel/i }))
    await waitFor(() => {
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    })

    // 3. Back to catalog -> Delivery Logs tab with masked recipient
    await userEvent.click(await screen.findByRole('button', { name: /Back to Catalog/i }))
    await userEvent.click(screen.getByRole('tab', { name: /Delivery Logs/i }))
    expect(await screen.findByText('u***@example.com')).toBeInTheDocument()
  })

  it('covers Email Visual Block Editor, Source Mode, Preview viewports, Publish, History Diff/Restore, and Delivery Log filters', async () => {
    let publishedVersion: number | null = null
    let restoredVersionId: string | null = null
    let activatedDefault = false

    const makeDetail = () => ({
      templateKey: 'auth.verification_otp',
      category: 'AccountAndAuth',
      title: 'Email Verification OTP',
      description: 'Sends a 6-digit verification code.',
      triggerOperation: 'SendVerificationCodeCommandHandler',
      contractVersion: 1,
      isSecurityCritical: true,
      supportsCustomization: true,
      effectiveStatus: publishedVersion ? 'Published' : 'Draft',
      defaultSubjectEn: 'Verify your email - {{PlatformName}}',
      defaultHtmlEn: '<p>Code: <strong>{{OtpCode}}</strong> valid for {{ExpiryMinutes}} min</p>',
      defaultSubjectAr: 'تحقق من بريدك - {{PlatformName}}',
      defaultHtmlAr: '<p>الرمز: <strong>{{OtpCode}}</strong> صالح لمدة {{ExpiryMinutes}} دقيقة</p>',
      draft: {
        subjectEn: 'Verify your email - {{PlatformName}}',
        htmlEn: '<h1>Hello</h1><p>Code: <strong>{{OtpCode}}</strong> valid for {{ExpiryMinutes}} min</p>',
        visualBlocksEnJson: null,
        subjectAr: 'تحقق من بريدك - {{PlatformName}}',
        htmlAr: '<p>الرمز: <strong>{{OtpCode}}</strong> صالح لمدة {{ExpiryMinutes}} دقيقة</p>',
        visualBlocksArJson: null,
        contractVersion: 1,
        updatedAtUtc: '2026-12-14T10:00:00Z',
        updatedByDisplayName: 'Taboor Admin',
        concurrencyStamp: 'draft-stamp-1',
      },
      published: publishedVersion
        ? {
            versionId: 'v-1',
            versionNumber: publishedVersion,
            contractVersion: 1,
            subjectEn: 'Verify your email - {{PlatformName}}',
            htmlEn: '<p>Code: <strong>{{OtpCode}}</strong> valid for {{ExpiryMinutes}} min</p>',
            visualBlocksEnJson: null,
            subjectAr: 'تحقق من بريدك - {{PlatformName}}',
            htmlAr: '<p>الرمز: <strong>{{OtpCode}}</strong> صالح لمدة {{ExpiryMinutes}} دقيقة</p>',
            visualBlocksArJson: null,
            publicationNote: 'Publish v1',
            publishedAtUtc: '2026-12-14T12:00:00Z',
            publishedByDisplayName: 'Taboor Admin',
          }
        : null,
      variables: [
        {
          name: 'OtpCode',
          type: 'SensitiveText',
          required: true,
          isSensitive: true,
          description: 'Verification code',
          sampleValue: '482910',
        },
        {
          name: 'ExpiryMinutes',
          type: 'Integer',
          required: true,
          isSensitive: false,
          description: 'Expiry minutes',
          sampleValue: '10',
        },
      ],
      draftValidation: { isValid: true, errors: [], warnings: [] },
    })

    rolesServer.use(
      http.get(`${BASE_API}/platform/settings`, () =>
        HttpResponse.json({
          data: buildOverview({
            sections: [
              ...buildOverview().sections.filter(
                (s) =>
                  ![
                    'announcements',
                    'maintenance',
                    'legal',
                    'systemHealth',
                    'mobileApp',
                  ].includes(s.sectionKey),
              ),
              {
                sectionKey: 'email',
                groupKey: 'communications',
                order: 6,
                title: 'Email & Templates',
                description: 'Email config & templates.',
                iconName: 'Mail',
                isImplemented: true,
                plannedStep: 6,
                canView: true,
                canManage: true,
                version: 1,
                concurrencyStamp: 'email-stamp-1',
                overriddenCount: 0,
                updatedAtUtc: '2026-12-14T10:00:00Z',
                updatedByDisplayName: 'Taboor Admin',
              },
            ],
          }),
        }),
      ),
      http.get(`${BASE_API}/platform/settings/sections/email`, () =>
        HttpResponse.json({
          data: {
            sectionKey: 'email',
            groupKey: 'communications',
            title: 'Email & Templates',
            description: 'Email config & templates.',
            iconName: 'Mail',
            isImplemented: true,
            plannedStep: 6,
            canManage: true,
            canRestoreDefaults: true,
            version: 1,
            concurrencyStamp: 'email-stamp-1',
            updatedAtUtc: '2026-12-14T10:00:00Z',
            updatedByDisplayName: 'Taboor Admin',
            settings: [
              {
                key: 'email.senderNameEn',
                sectionKey: 'email',
                valueType: 'String',
                defaultValue: '',
                effectiveValue: 'Taboor',
                isOverridden: true,
                isEditable: true,
                isPublic: false,
                isSensitive: false,
                title: 'Sender Display Name (English)',
                description: 'English sender name.',
                constraints: { required: false, minLength: null, maxLength: 100, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
              },
            ],
          },
        }),
      ),
      http.get(`${BASE_API}/platform/settings/email/status`, () =>
        HttpResponse.json({
          data: {
            isConfigured: true,
            providerName: 'GoogleSMTP',
            host: 'smtp.gmail.com',
            port: 587,
            securityMode: 'StartTls',
            credentialsConfigured: true,
            maskedUsername: 'ta***@gmail.com',
            effectiveSenderNameEn: 'Taboor',
            effectiveSenderNameAr: 'طابور',
            effectiveSenderEmail: 'taboor15@gmail.com',
            replyToEmail: null,
            senderDiffersFromSmtpMailbox: false,
            effectiveStatus: 'Configured',
            lastSuccessfulSubmissionUtc: null,
            lastFailedSubmissionUtc: null,
            registeredTemplatesCount: 9,
            customPublishedTemplatesCount: publishedVersion ? 1 : 0,
            draftTemplatesCount: 1,
          },
        }),
      ),
      http.get(`${BASE_API}/platform/settings/email/templates`, () =>
        HttpResponse.json({
          data: [
            {
              templateKey: 'auth.verification_otp',
              category: 'AccountAndAuth',
              title: 'Email Verification OTP',
              description: 'Sends a 6-digit verification code.',
              triggerOperation: 'SendVerificationCodeCommandHandler',
              contractVersion: 1,
              isSecurityCritical: true,
              supportsCustomization: true,
              effectiveStatus: publishedVersion ? 'Published' : 'Draft',
              activeVersionNumber: publishedVersion,
              hasDraft: true,
              hasContractWarning: false,
              lastUpdatedAtUtc: '2026-12-14T10:00:00Z',
              lastUpdatedByDisplayName: 'Taboor Admin',
              lastPublishedAtUtc: null,
              lastPublishedByDisplayName: null,
            },
          ],
        }),
      ),
      http.get(`${BASE_API}/platform/settings/email/templates/auth.verification_otp`, () =>
        HttpResponse.json({ data: makeDetail() }),
      ),
      http.put(`${BASE_API}/platform/settings/email/templates/auth.verification_otp/draft`, () =>
        HttpResponse.json({ data: makeDetail() }),
      ),
      http.post(`${BASE_API}/platform/settings/email/templates/auth.verification_otp/publish`, () => {
        publishedVersion = 1
        return HttpResponse.json({ data: makeDetail() })
      }),
      http.post(`${BASE_API}/platform/settings/email/templates/auth.verification_otp/restore-default-draft`, () =>
        HttpResponse.json({ data: makeDetail() }),
      ),
      http.post(`${BASE_API}/platform/settings/email/templates/auth.verification_otp/activate-default`, () => {
        activatedDefault = true
        publishedVersion = null
        return HttpResponse.json({ data: makeDetail() })
      }),
      http.get(`${BASE_API}/platform/settings/email/templates/auth.verification_otp/versions`, () =>
        HttpResponse.json({
          data: [
            {
              id: 'ver-1',
              versionNumber: 1,
              contractVersion: 1,
              isActive: true,
              subjectEn: 'Verify v1',
              subjectAr: 'تحقق 1',
              publicationNote: 'Initial custom release',
              publishedAtUtc: '2026-12-14T12:00:00Z',
              publishedByDisplayName: 'Taboor Admin',
            },
          ],
        }),
      ),
      http.get(`${BASE_API}/platform/settings/email/templates/auth.verification_otp/versions/ver-1`, () =>
        HttpResponse.json({
          data: {
            id: 'ver-1',
            templateKey: 'auth.verification_otp',
            versionNumber: 1,
            contractVersion: 1,
            isActive: true,
            subjectEn: 'Verify v1',
            htmlEn: '<p>Version 1 HTML {{OtpCode}} {{ExpiryMinutes}}</p>',
            visualBlocksEnJson: null,
            subjectAr: 'تحقق 1',
            htmlAr: '<p>نسخة 1 {{OtpCode}} {{ExpiryMinutes}}</p>',
            visualBlocksArJson: null,
            publicationNote: 'Initial custom release',
            publishedAtUtc: '2026-12-14T12:00:00Z',
            publishedByDisplayName: 'Taboor Admin',
          },
        }),
      ),
      http.post(`${BASE_API}/platform/settings/email/templates/auth.verification_otp/versions/ver-1/restore-draft`, () => {
        restoredVersionId = 'ver-1'
        return HttpResponse.json({ data: makeDetail() })
      }),
      http.post(`${BASE_API}/platform/settings/email/templates/auth.verification_otp/preview`, () =>
        HttpResponse.json({
          data: {
            templateKey: 'auth.verification_otp',
            language: 'en',
            sourceMode: 'draft',
            subject: 'Verify your email - Taboor',
            sanitizedHtml: '<p>Code: <strong>482910</strong> valid for 10 min</p>',
            plainText: 'Code: 482910 valid for 10 min',
            validation: {
              isValid: true,
              errors: [],
              warnings: [
                {
                  severity: 'Warning',
                  code: 'Email.Warning.LongSubject',
                  message: 'Subject exceeds 78 characters.',
                  language: 'en',
                  field: 'subject',
                  lineNumber: 2,
                  columnNumber: 4,
                  suggestedFix: null,
                },
              ],
            },
          },
        }),
      ),
      http.get(`${BASE_API}/platform/settings/email/delivery-logs`, () =>
        HttpResponse.json({
          data: {
            items: [
              {
                id: 'log-1',
                templateKey: 'auth.verification_otp',
                templateTitle: 'Email Verification OTP',
                effectiveVersionNumber: 1,
                isDefaultTemplate: false,
                usedFallback: true,
                fallbackReason: 'Invalid custom version',
                language: 'en',
                deliveryPurpose: 'Verification',
                isTest: false,
                recipientDisplay: 'user@example.com',
                recipientMasked: false,
                status: 'Failed',
                attemptCount: 2,
                failureCategory: 'SmtpUnavailable',
                safeFailureSummary: 'Connection timed out',
                correlationId: 'corr-fail-1',
                createdAtUtc: '2026-12-14T12:00:00Z',
                submittedAtUtc: null,
              },
            ],
            totalCount: 1,
            pageNumber: 1,
            pageSize: 20,
          },
        }),
      ),
    )

    renderWithProviders(
      <PlatformSettingsWorkspace
        activeSection="email"
        onSectionChange={() => {}}
      />,
    )

    await userEvent.click(await screen.findByRole('tab', { name: /Email Templates/i }))
    await userEvent.click(await screen.findByRole('button', { name: /^Edit$/i }))

    // Switch preview modes (Mobile 375px, Plain Text, Desktop 620px)
    const previewFrame = await screen.findByTitle(/Preview/i)
    expect(previewFrame).toBeInTheDocument()
    expect(previewFrame).toHaveAttribute('sandbox', '')
    expect(previewFrame.getAttribute('srcdoc')).toContain("default-src 'none'")
    const { buildIsolatedPreviewSrcDoc } = await import(
      '#/feature/settings/components/email/EmailLivePreviewFrame'
    )
    expect(buildIsolatedPreviewSrcDoc('<html><head></head><body>Hi</body></html>')).toContain(
      "form-action 'none'",
    )
    await userEvent.click(screen.getByRole('button', { name: /375px/i }))
    await userEvent.click(screen.getByRole('button', { name: /Plain Text/i }))
    expect(await screen.findByText(/Code: 482910 valid for 10 min/i)).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: /620px/i }))

    // Click diagnostic warning to reveal affected line in editor
    await userEvent.click(await screen.findByText(/Subject exceeds 78 characters/i))

    // Starts in Source mode for source-only HTML; switch to Visual -> Convert to Visual Blocks -> add block
    expect(await screen.findByLabelText('Email HTML Source Editor')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: /^Visual$/i }))
    await userEvent.click(await screen.findByRole('button', { name: /Convert to Visual Blocks/i }))
    const convertDialog = await screen.findByRole('alertdialog')
    await userEvent.click(within(convertDialog).getByRole('button', { name: /Replace with Visual Blocks/i }))
    await userEvent.click(await screen.findByRole('button', { name: /\+ Heading/i }))
    await userEvent.click(screen.getByRole('button', { name: /\+ Paragraph/i }))
    await userEvent.click(screen.getByRole('button', { name: /\+ Button/i }))
    const btnUrlInput = screen.getByDisplayValue('{{OfficialWebsite}}')
    await userEvent.clear(btnUrlInput)
    await userEvent.type(btnUrlInput, 'https://taboor.app/go')
    await userEvent.click(screen.getByRole('button', { name: /\+ Image/i }))
    await userEvent.click(screen.getByRole('button', { name: /\+ Divider/i }))
    await userEvent.click(screen.getByRole('button', { name: /\+ Spacer/i }))
    await userEvent.click(screen.getByRole('button', { name: /\+ Logo/i }))
    await userEvent.click(screen.getByRole('button', { name: /\+ Footer/i }))
    const footerInput = screen.getByDisplayValue('{{CopyrightText}}')
    await userEvent.clear(footerInput)
    await userEvent.type(footerInput, 'Custom Footer')
    await userEvent.click(screen.getByRole('button', { name: /\+OtpCode/i }))
    await userEvent.click(screen.getByRole('button', { name: /^Undo$/i }))
    await userEvent.click(screen.getByRole('button', { name: /^Redo$/i }))
    const moveUpBtns = screen.getAllByRole('button', { name: /Move Up/i })
    await userEvent.click(moveUpBtns[moveUpBtns.length - 1])
    const moveDownBtns = screen.getAllByRole('button', { name: /Move Down/i })
    await userEvent.click(moveDownBtns[0])
    const removeBtns = screen.getAllByRole('button', { name: /Remove Block/i })
    await userEvent.click(removeBtns[removeBtns.length - 1])
    const insertVarBtns = screen.getAllByRole('button', { name: /^\+$/ })
    await userEvent.click(insertVarBtns[0])
    await userEvent.click(screen.getByRole('button', { name: /العربية/i }))
    await userEvent.click(screen.getByRole('button', { name: /English/i }))
    await userEvent.click(screen.getByRole('button', { name: /Load Default into Draft/i }))
    await userEvent.click(screen.getByRole('button', { name: /^Split$/i }))

    // Save Draft + Publish
    await userEvent.click(screen.getByRole('button', { name: /Save Draft/i }))
    await userEvent.click(screen.getByRole('button', { name: /^Publish$/i }))
    const publishDialog = await screen.findByRole('alertdialog')
    await userEvent.click(within(publishDialog).getByRole('button', { name: /Publish/i }))
    await waitFor(() => {
      expect(publishedVersion).toBe(1)
    })

    // Version History -> select version -> Restore Version to Draft
    await userEvent.click(screen.getByRole('button', { name: /Version History/i }))
    const historyDialog = await screen.findByRole('dialog')
    await userEvent.click(await within(historyDialog).findByText(/Initial custom release/i))
    await userEvent.click(await within(historyDialog).findByRole('button', { name: /العربية/i }))
    await userEvent.click(await within(historyDialog).findByRole('button', { name: /Copy Version to Draft/i }))
    await waitFor(() => {
      expect(restoredVersionId).toBe('ver-1')
    })

    // Activate Bundled Default
    await userEvent.click(screen.getByRole('button', { name: /Revert Live to Bundled Default/i }))
    const defaultDialog = await screen.findByRole('alertdialog')
    await userEvent.click(within(defaultDialog).getByRole('button', { name: /Revert Live to Bundled Default/i }))
    await waitFor(() => {
      expect(activatedDefault).toBe(true)
    })

    // Delivery logs search & failure badge & detail dialog
    await userEvent.click(screen.getByRole('button', { name: /Back to Catalog/i }))
    await userEvent.click(screen.getByRole('tab', { name: /Delivery Logs/i }))
    expect(await screen.findByText('user@example.com')).toBeInTheDocument()
    expect(screen.getByText(/Fallback/i)).toBeInTheDocument()
    const logSearch = screen.getByPlaceholderText(/Search/i)
    await userEvent.type(logSearch, 'user@example.com')
    await userEvent.click(screen.getByRole('button', { name: /Details/i }))
    const logDialog = await screen.findByRole('dialog')
    expect(within(logDialog).getByText(/Connection timed out/i)).toBeInTheDocument()
    await userEvent.click(within(logDialog).getByRole('button', { name: /Close/i }))
    await userEvent.clear(logSearch)
  }, 15_000)

  it('renders Step 7 Notification Settings with mandatory flow protection, event policies, and Push unavailable notice', async () => {
    rolesServer.use(
      http.get(`${BASE_API}/platform/settings`, () =>
        HttpResponse.json({
          data: buildOverview({
            sections: [
              ...buildOverview().sections.filter(
                (s) =>
                  ![
                    'announcements',
                    'maintenance',
                    'legal',
                    'systemHealth',
                    'mobileApp',
                  ].includes(s.sectionKey),
              ),
              {
                sectionKey: 'notifications',
                groupKey: 'communications',
                order: 6,
                title: 'Notifications',
                description: 'Global and event notification channel policies.',
                iconName: 'BellRing',
                isImplemented: true,
                plannedStep: 7,
                canView: true,
                canManage: true,
                version: 1,
                concurrencyStamp: 'notif-stamp-1',
                overriddenCount: 0,
                updatedAtUtc: null,
                updatedByDisplayName: null,
              },
            ],
          }),
        }),
      ),
      http.get(`${BASE_API}/platform/settings/sections/notifications`, () =>
        HttpResponse.json({
          data: {
            sectionKey: 'notifications',
            groupKey: 'communications',
            title: 'Notifications',
            description: 'Global and event notification channel policies.',
            iconName: 'BellRing',
            isImplemented: true,
            plannedStep: 7,
            canView: true,
            canManage: true,
            canRestoreDefaults: true,
            version: 1,
            concurrencyStamp: 'notif-stamp-1',
            updatedAtUtc: null,
            updatedByDisplayName: null,
            settings: [
              {
                key: 'notifications.inAppEnabled',
                sectionKey: 'notifications',
                valueType: 'Boolean',
                title: 'Optional In-App Notifications',
                description: 'Global optional in-app switch.',
                defaultValue: 'true',
                effectiveValue: 'true',
                isOverridden: false,
                isPublic: false,
                isEditable: true,
                isSensitive: false,
                runtimeBehaviorKey: 'Notifications.InAppEnabled',
                constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
                updatedAtUtc: null,
                updatedByDisplayName: null,
              },
              {
                key: 'notifications.emailEnabled',
                sectionKey: 'notifications',
                valueType: 'Boolean',
                title: 'Optional Email Notifications',
                description: 'Global optional email switch.',
                defaultValue: 'true',
                effectiveValue: 'true',
                isOverridden: false,
                isPublic: false,
                isEditable: true,
                isSensitive: false,
                runtimeBehaviorKey: 'Notifications.EmailEnabled',
                constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
                updatedAtUtc: null,
                updatedByDisplayName: null,
              },
              {
                key: 'notifications.eventPoliciesJson',
                sectionKey: 'notifications',
                valueType: 'String',
                title: 'Per-Event Channel Policies',
                description: 'Event overrides.',
                defaultValue: '{}',
                effectiveValue: '{}',
                isOverridden: false,
                isPublic: false,
                isEditable: true,
                isSensitive: false,
                runtimeBehaviorKey: 'Notifications.EventPoliciesJson',
                constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: null, requireHttpsUrl: false },
                updatedAtUtc: null,
                updatedByDisplayName: null,
              },
            ],
          },
        }),
      ),
      http.get(`${BASE_API}/platform/settings/notifications/status`, () =>
        HttpResponse.json({
          data: {
            globalInAppEnabled: true,
            globalEmailEnabled: true,
            smtpConfigured: true,
            pushAvailable: false,
            pushStatusReason: 'Push notifications are deferred until native mobile integration',
            mandatoryOperationalFlows: ['Verification OTP codes', 'Account security alerts'],
            events: [
              {
                eventType: 'Security.PasswordChanged',
                category: 'Security',
                title: 'Account Password Updated',
                description: 'Alerts on password change.',
                producer: 'Security Runtime Service',
                audience: 'Affected account user',
                isMandatory: true,
                configuredInAppEnabled: true,
                configuredEmailEnabled: true,
                inApp: { supported: true, enabled: true, effectiveAvailable: true, reasonCode: 'Mandatory', reasonLabel: 'Mandatory security policy' },
                email: { supported: true, enabled: true, effectiveAvailable: true, reasonCode: 'Mandatory', reasonLabel: 'Mandatory security policy' },
                push: { supported: false, enabled: false, effectiveAvailable: false, reasonCode: 'PushDeferred', reasonLabel: 'Deferred' },
              },
              {
                eventType: 'support.ticket_created',
                category: 'Support',
                title: 'Support Ticket Opened',
                description: 'Notifies participants.',
                producer: 'Support Ticket Workflow',
                audience: 'Ticket participants',
                isMandatory: false,
                configuredInAppEnabled: true,
                configuredEmailEnabled: true,
                inApp: { supported: true, enabled: true, effectiveAvailable: true, reasonCode: 'Enabled', reasonLabel: 'Enabled' },
                email: { supported: true, enabled: true, effectiveAvailable: true, reasonCode: 'Enabled', reasonLabel: 'Enabled' },
                push: { supported: false, enabled: false, effectiveAvailable: false, reasonCode: 'PushDeferred', reasonLabel: 'Deferred' },
              },
            ],
          },
        }),
      ),
    )

    renderWithProviders(
      <PlatformSettingsWorkspace
        activeSection="notifications"
        onSectionChange={() => {}}
      />,
    )

    expect(await screen.findByText(/Global Optional Channels/i)).toBeInTheDocument()
    expect(screen.getByText(/Unavailable \(Future\)/i)).toBeInTheDocument()
    expect(screen.getByText('Account Password Updated')).toBeInTheDocument()
    expect(screen.getByText('Support Ticket Opened')).toBeInTheDocument()

    // Mandatory event switches are disabled
    const mandatoryInAppSwitch = screen.getByRole('switch', { name: /Account Password Updated - In-App/i })
    expect(mandatoryInAppSwitch).toBeDisabled()

    // Optional event switch can be toggled and makes save bar dirty
    const optionalEmailSwitch = screen.getByRole('switch', { name: /Support Ticket Opened - Email/i })
    expect(optionalEmailSwitch).not.toBeDisabled()
    await userEvent.click(optionalEmailSwitch)
    expect(screen.getByText(/You have unsaved changes/i)).toBeInTheDocument()
  })

  it('renders Step 8 Announcements, Step 9 Maintenance, Step 10 Legal, Step 11 System Health, and Step 12 Mobile App workspaces', async () => {
    rolesServer.use(
      http.get(`${BASE_API}/platform/settings`, () =>
        HttpResponse.json({
          data: buildOverview({
            sections: [
              ...buildOverview().sections.filter(
                (s) =>
                  ![
                    'announcements',
                    'maintenance',
                    'legal',
                    'systemHealth',
                    'mobileApp',
                  ].includes(s.sectionKey),
              ),
              {
                sectionKey: 'announcements',
                groupKey: 'communications',
                order: 7,
                title: 'Announcements',
                description: 'Platform announcements.',
                iconName: 'Megaphone',
                isImplemented: true,
                plannedStep: 8,
                canView: true,
                canManage: true,
                version: 1,
                concurrencyStamp: 'ann-1',
                overriddenCount: 0,
                updatedAtUtc: null,
                updatedByDisplayName: null,
              },
              {
                sectionKey: 'maintenance',
                groupKey: 'operations',
                order: 8,
                title: 'Maintenance Mode',
                description: 'Maintenance controls.',
                iconName: 'Wrench',
                isImplemented: true,
                plannedStep: 9,
                canView: true,
                canManage: true,
                version: 1,
                concurrencyStamp: 'maint-1',
                overriddenCount: 0,
                updatedAtUtc: null,
                updatedByDisplayName: null,
              },
              {
                sectionKey: 'legal',
                groupKey: 'operations',
                order: 9,
                title: 'Legal Documents',
                description: 'Legal agreements.',
                iconName: 'FileText',
                isImplemented: true,
                plannedStep: 10,
                canView: true,
                canManage: true,
                version: 1,
                concurrencyStamp: 'legal-1',
                overriddenCount: 0,
                updatedAtUtc: null,
                updatedByDisplayName: null,
              },
              {
                sectionKey: 'systemHealth',
                groupKey: 'operations',
                order: 10,
                title: 'System Health',
                description: 'Diagnostics.',
                iconName: 'Activity',
                isImplemented: true,
                plannedStep: 11,
                canView: true,
                canManage: true,
                version: 1,
                concurrencyStamp: 'health-1',
                overriddenCount: 0,
                updatedAtUtc: null,
                updatedByDisplayName: null,
              },
              {
                sectionKey: 'mobileApp',
                groupKey: 'operations',
                order: 11,
                title: 'Mobile App',
                description: 'Release policies.',
                iconName: 'Smartphone',
                isImplemented: true,
                plannedStep: 12,
                canView: true,
                canManage: true,
                version: 1,
                concurrencyStamp: 'mob-1',
                overriddenCount: 0,
                updatedAtUtc: null,
                updatedByDisplayName: null,
              },
            ],
          }),
        }),
      ),
      http.get(`${BASE_API}/platform/settings/sections/:key`, ({ params }) =>
        HttpResponse.json({
          data: {
            sectionKey: String(params.key),
            groupKey: 'operations',
            title: String(params.key),
            description: 'Section description',
            iconName: 'Settings',
            isImplemented: true,
            plannedStep: 8,
            canView: true,
            canManage: true,
            canRestoreDefaults: true,
            version: 1,
            concurrencyStamp: 's-1',
            updatedAtUtc: null,
            updatedByDisplayName: null,
            settings:
              params.key === 'maintenance'
                ? [
                    {
                      key: 'maintenance.mode',
                      sectionKey: 'maintenance',
                      valueType: 'Enum',
                      title: 'Maintenance Mode',
                      description: 'Mode',
                      defaultValue: 'None',
                      effectiveValue: 'None',
                      isOverridden: false,
                      isPublic: true,
                      isEditable: true,
                      isSensitive: false,
                      runtimeBehaviorKey: 'Maintenance.Mode',
                      constraints: { required: true, minLength: null, maxLength: null, minValue: null, maxValue: null, allowedValues: ['None', 'ReadOnly'], requireHttpsUrl: false },
                      updatedAtUtc: null,
                      updatedByDisplayName: null,
                    },
                  ]
                : [],
          },
        }),
      ),
      http.get(`${BASE_API}/platform/settings/announcements`, () =>
        HttpResponse.json({
          data: {
            items: [
              {
                id: 'ann-1',
                titleEn: 'Platform Upgrade',
                titleAr: 'ترقية المنصة',
                targetAudience: 'AllUsers',
                sendInApp: true,
                sendEmail: false,
                status: 'Draft',
                scheduledAtUtc: null,
                publishedAtUtc: null,
                expiresAtUtc: null,
                estimatedRecipientCount: 42,
                targetRecipientCount: 0,
                inAppDeliveredCount: 0,
                emailQueuedCount: 0,
                emailSuppressedCount: 0,
                updatedAtUtc: '2026-12-15T18:00:00Z',
                concurrencyStamp: 'a-1',
              },
            ],
            totalCount: 1,
            pageNumber: 1,
            pageSize: 20,
          },
        }),
      ),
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
          ],
        }),
      ),
      http.get(`${BASE_API}/platform/settings/legal/TermsOfService`, () =>
        HttpResponse.json({
          data: {
            category: 'TermsOfService',
            slug: 'terms-of-service',
            activeVersionNumber: 1,
            activeVersion: null,
            draftTitleEn: 'Terms EN',
            draftTitleAr: 'الشروط',
            draftHtmlEn: '<p>Terms</p>',
            draftHtmlAr: '<p>الشروط</p>',
            draftRevisionType: 'Minor',
            draftEffectiveAtUtc: null,
            draftSummary: null,
            publicUrlPath: '/api/public/legal/terms-of-service',
            updatedAtUtc: '2026-12-15T18:00:00Z',
            updatedByDisplayName: null,
            concurrencyStamp: 'l-1',
            legalReviewNotice: 'Owner legal review required before publication.',
          },
        }),
      ),
      http.get(`${BASE_API}/platform/settings/legal/TermsOfService/versions`, () =>
        HttpResponse.json({ data: [] }),
      ),
      http.get(`${BASE_API}/platform/settings/system-health`, () =>
        HttpResponse.json({
          data: {
            overallStatus: 'Healthy',
            generatedAtUtc: '2026-12-15T18:00:00Z',
            applicationVersion: '1.0.0.0',
            runtimeVersion: '.NET 10.0.0',
            environmentName: 'Testing',
            processUptimeSeconds: 120,
            workingSetMb: 128,
            managedMemoryMb: 42,
            totalRequestsObserved: 15,
            serverErrorCount: 0,
            averageRequestLatencyMs: 4.5,
            components: [
              {
                key: 'database',
                name: 'Database',
                status: 'Healthy',
                summary: 'Connected (2 ms)',
                latencyMs: 2,
                checkedAtUtc: '2026-12-15T18:00:00Z',
                details: {},
              },
            ],
            hostingLimitationsNotice: 'Measurements reflect the current IIS worker process.',
          },
        }),
      ),
      http.get(`${BASE_API}/platform/settings/mobile-app/:platform`, ({ params }) =>
        HttpResponse.json({
          data: {
            platform: String(params.platform),
            effectiveActivePolicy: null,
            history: [],
            schedulingGuaranteeNotice: 'Evaluated at request time.',
            storeWorkflowNotice: 'Confirm store availability first.',
          },
        }),
      ),
    )

    // Step 8 Announcements
    const { rerender } = renderWithProviders(
      <PlatformSettingsWorkspace activeSection="announcements" onSectionChange={() => {}} />,
    )
    expect(
      await screen.findByText('Platform Upgrade', {}, { timeout: 3000 }),
    ).toBeInTheDocument()

    // Step 9 Maintenance
    rerender(<PlatformSettingsWorkspace activeSection="maintenance" onSectionChange={() => {}} />)
    expect(await screen.findByText(/Normal Operation/i)).toBeInTheDocument()

    // Step 10 Legal
    rerender(<PlatformSettingsWorkspace activeSection="legal" onSectionChange={() => {}} />)
    expect(await screen.findByDisplayValue('Terms EN')).toBeInTheDocument()

    // Step 11 System Health
    rerender(<PlatformSettingsWorkspace activeSection="systemHealth" onSectionChange={() => {}} />)
    expect(await screen.findByText('Connected (2 ms)')).toBeInTheDocument()

    // Step 12 Mobile App
    rerender(<PlatformSettingsWorkspace activeSection="mobileApp" onSectionChange={() => {}} />)
    expect(
      (await screen.findAllByText(/Confirm store availability first/i)).length,
    ).toBeGreaterThan(0)
  })
})
