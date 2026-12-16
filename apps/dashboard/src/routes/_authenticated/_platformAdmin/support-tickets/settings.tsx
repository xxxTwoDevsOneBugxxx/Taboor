import * as React from 'react'
import { createFileRoute } from '@tanstack/react-router'
import {
  Bell,
  Clock,
  FolderTree,
  GitBranch,
  KeyRound,
  MessageSquareText,
  Paperclip,
  Settings2,
  ShieldAlert,
  ShieldCheck,
  SlidersHorizontal,
  Star,
  UserCheck,
  Users,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import {
  SettingsMobileNavigation,
  SettingsNavigation,
  SettingsSaveBar,
  SettingsUnsavedChangesGuard,
  SettingsWorkspace
  
} from '#/components/settings'
import type {SettingsNavGroup} from '#/components/settings';
import { Card, CardContent } from '#/components/ui/card'
import { Spinner } from '#/components/ui/spinner'
import {
  useHasPlatformPermission,
  useMyPlatformPermissions,
} from '#/feature/roles/hooks/use-roles'
import { SupportAgentsSettings } from '#/feature/support/components/settings/SupportAgentsSettings'
import { SupportCannedResponsesSettings } from '#/feature/support/components/settings/SupportCannedResponsesSettings'
import { SupportCategoriesSettings } from '#/feature/support/components/settings/SupportCategoriesSettings'
import { SupportSettingsContextSummary } from '#/feature/support/components/settings/SupportSettingsContextSummary'
import { SupportSettingsForms } from '#/feature/support/components/settings/SupportSettingsForms'
import type {
  SupportSettingsFooterState,
  SupportSettingsFormsHandle,
} from '#/feature/support/components/settings/SupportSettingsForms'
import { SupportTeamsSettings } from '#/feature/support/components/settings/SupportTeamsSettings'
import {
  ALL_SUPPORT_SETTINGS_SECTIONS,
  CONFIGURATION_SECTION_IDS
  
} from '#/feature/support/components/settings/support-settings-config'
import type {SupportSettingsSectionId} from '#/feature/support/components/settings/support-settings-config';
import { useSupportSettings } from '#/feature/support/hooks/use-support'

function parseSectionSearch(raw: unknown): SupportSettingsSectionId {
  if (
    typeof raw === 'string' &&
    (ALL_SUPPORT_SETTINGS_SECTIONS as readonly string[]).includes(raw)
  ) {
    return raw as SupportSettingsSectionId
  }
  return 'general'
}

export const Route = createFileRoute(
  '/_authenticated/_platformAdmin/support-tickets/settings',
)({
  validateSearch: (search: Record<string, unknown>) => ({
    section: parseSectionSearch(search.section),
  }),
  component: SupportSettingsRoute,
})

function SupportSettingsRoute() {
  const { section } = Route.useSearch()
  const navigate = Route.useNavigate()

  const handleSectionChange = React.useCallback(
    (nextSection: SupportSettingsSectionId) => {
      void navigate({
        search: { section: nextSection },
        replace: true,
      })
    },
    [navigate],
  )

  return (
    <SupportSettingsPageContent
      section={section}
      onSectionChange={handleSectionChange}
    />
  )
}

export function SupportSettingsPageContent({
  section: controlledSection,
  onSectionChange,
}: {
  section?: SupportSettingsSectionId
  onSectionChange?: (section: SupportSettingsSectionId) => void
}) {
  const { t, i18n } = useTranslation('support')
  const { isLoading: permsLoading } = useMyPlatformPermissions()
  const canManageSettings = useHasPlatformPermission(
    'Platform.Support.ManageSettings',
  )
  const canManageTeams =
    useHasPlatformPermission('Platform.Support.ManageTeams') || canManageSettings
  const canManageAgents =
    useHasPlatformPermission('Platform.Support.ManageAgents') ||
    canManageSettings
  const canManageCategories =
    useHasPlatformPermission('Platform.Support.ManageCategories') ||
    canManageSettings
  const canManageCanned =
    useHasPlatformPermission('Platform.Support.CreateInternalNote') ||
    canManageSettings

  const canAccessPage =
    canManageSettings ||
    canManageTeams ||
    canManageAgents ||
    canManageCategories ||
    canManageCanned

  const [localSection, setLocalSection] =
    React.useState<SupportSettingsSectionId>(controlledSection ?? 'general')

  React.useEffect(() => {
    if (controlledSection) {
      setLocalSection(controlledSection)
    }
  }, [controlledSection])

  const navGroups = React.useMemo<
    SettingsNavGroup<SupportSettingsSectionId>[]
  >(() => {
    const configItems = canManageSettings
      ? [
          {
            id: 'general' as const,
            label: t('settings.sections.general'),
            icon: SlidersHorizontal,
          },
          {
            id: 'sla' as const,
            label: t('settings.sections.sla'),
            icon: ShieldCheck,
          },
          {
            id: 'working-hours' as const,
            label: t('settings.sections.working-hours'),
            icon: Clock,
          },
        ]
      : []

    const managementItems = [
      ...(canManageTeams
        ? [
            {
              id: 'teams' as const,
              label: t('settings.sections.teams'),
              icon: Users,
            },
          ]
        : []),
      ...(canManageAgents
        ? [
            {
              id: 'agents' as const,
              label: t('settings.sections.agents'),
              icon: UserCheck,
            },
          ]
        : []),
      ...(canManageCategories
        ? [
            {
              id: 'categories' as const,
              label: t('settings.sections.categories'),
              icon: FolderTree,
            },
          ]
        : []),
    ]

    const automationItems = [
      ...(canManageSettings
        ? [
            {
              id: 'assignment' as const,
              label: t('settings.sections.assignment'),
              icon: GitBranch,
            },
          ]
        : []),
      ...(canManageCanned
        ? [
            {
              id: 'canned-responses' as const,
              label: t('settings.sections.canned-responses'),
              icon: MessageSquareText,
            },
          ]
        : []),
      ...(canManageSettings
        ? [
            {
              id: 'notifications' as const,
              label: t('settings.sections.notifications'),
              icon: Bell,
            },
          ]
        : []),
    ]

    const securityItems = canManageSettings
      ? [
          {
            id: 'attachments' as const,
            label: t('settings.sections.attachments'),
            icon: Paperclip,
          },
          {
            id: 'temp-access' as const,
            label: t('settings.sections.temp-access'),
            icon: KeyRound,
          },
          {
            id: 'feedback' as const,
            label: t('settings.sections.feedback'),
            icon: Star,
          },
          {
            id: 'abuse' as const,
            label: t('settings.sections.abuse'),
            icon: Settings2,
          },
        ]
      : []

    return [
      {
        id: 'configuration',
        label: t('settings.groups.configuration'),
        items: configItems,
      },
      {
        id: 'management',
        label: t('settings.groups.management'),
        items: managementItems,
      },
      {
        id: 'automation',
        label: t('settings.groups.automation'),
        items: automationItems,
      },
      {
        id: 'security',
        label: t('settings.groups.security'),
        items: securityItems,
      },
    ].filter((g) => g.items.length > 0)
  }, [
    t,
    canManageSettings,
    canManageTeams,
    canManageAgents,
    canManageCategories,
    canManageCanned,
  ])

  const availableIds = React.useMemo(
    () => navGroups.flatMap((g) => g.items.map((item) => item.id)),
    [navGroups],
  )

  const activeSection: SupportSettingsSectionId = availableIds.includes(
    localSection,
  )
    ? localSection
    : (availableIds[0] ?? 'general')

  const [dirtySections, setDirtySections] = React.useState<
    Set<SupportSettingsSectionId>
  >(() => new Set())
  const [pendingSection, setPendingSection] =
    React.useState<SupportSettingsSectionId | null>(null)
  const [mobileNavOpen, setMobileNavOpen] = React.useState(false)
  const formsRef = React.useRef<SupportSettingsFormsHandle>(null)
  const [footerState, setFooterState] =
    React.useState<SupportSettingsFooterState | null>(null)

  const handleDirtyChange = React.useCallback(
    (id: SupportSettingsSectionId, dirty: boolean) => {
      setDirtySections((prev) => {
        const has = prev.has(id)
        if (has === dirty) return prev
        const next = new Set(prev)
        if (dirty) next.add(id)
        else next.delete(id)
        return next
      })
    },
    [],
  )

  const hasUnsavedChanges = dirtySections.size > 0

  const commitSectionSelect = (nextId: SupportSettingsSectionId) => {
    setDirtySections(new Set())
    setLocalSection(nextId)
    onSectionChange?.(nextId)
  }

  const handleSelectSection = (nextId: SupportSettingsSectionId) => {
    if (nextId === activeSection) return
    if (hasUnsavedChanges) {
      setPendingSection(nextId)
      return
    }
    commitSectionSelect(nextId)
  }

  const {
    data: settings,
    isLoading: settingsLoading,
    refetch: refetchSettings,
  } = useSupportSettings(canManageSettings)

  if (!permsLoading && !canAccessPage) {
    return (
      <Card>
        <CardContent className="flex flex-col items-center gap-3 py-12 text-center">
          <ShieldAlert className="text-muted-foreground size-10" />
          <p className="text-sm font-medium">{t('settings.title')}</p>
        </CardContent>
      </Card>
    )
  }

  const isConfigSection = CONFIGURATION_SECTION_IDS.has(activeSection)

  React.useEffect(() => {
    if (!isConfigSection) {
      setFooterState(null)
    }
  }, [isConfigSection])

  return (
    <div className="flex flex-col gap-4 lg:h-[calc(100svh-8.75rem)] lg:overflow-hidden">
      <PageHeader
        title={t('settings.title')}
        description={t('settings.description')}
      />

      <SettingsWorkspace
        className="min-h-0 flex-1"
        footer={
          isConfigSection && settings && footerState ? (
            <SettingsSaveBar
              isDirty={footerState.isDirty}
              isSaving={footerState.isSaving}
              canEdit={canManageSettings}
              hasValidationError={footerState.hasValidationError}
              onSave={() => void formsRef.current?.save()}
              onDiscard={() => formsRef.current?.discard()}
              saveLabel={t('settings.common.saveChanges')}
              savingLabel={t('settings.common.saving')}
              discardLabel={t('settings.common.discardChanges')}
              unsavedLabel={t('settings.common.unsavedChanges')}
              readOnlyLabel={t('settings.common.readOnlyHint')}
            />
          ) : undefined
        }
        navigation={
          <SettingsNavigation
            groups={navGroups}
            activeId={activeSection}
            dirtySectionIds={dirtySections}
            onSelect={handleSelectSection}
          />
        }
        mobileNavigation={
          <SettingsMobileNavigation
            groups={navGroups}
            activeId={activeSection}
            dirtySectionIds={dirtySections}
            onSelect={handleSelectSection}
            title={t('settings.common.settingsNav')}
            open={mobileNavOpen}
            onOpenChange={setMobileNavOpen}
            side={i18n.dir() === 'rtl' ? 'right' : 'left'}
          />
        }
        contextPanel={
          isConfigSection && settings ? (
            <SupportSettingsContextSummary
              sectionId={activeSection}
              persisted={settings}
              isDirty={dirtySections.has(activeSection)}
            />
          ) : undefined
        }
      >
        {isConfigSection ? (
          settingsLoading || !settings ? (
            <Card>
              <CardContent className="flex items-center justify-center py-16">
                <Spinner className="size-6" />
              </CardContent>
            </Card>
          ) : (
            <SupportSettingsForms
              formRef={formsRef}
              sectionId={activeSection}
              settings={settings}
              canEdit={canManageSettings}
              onDirtyChange={handleDirtyChange}
              onConflictRefetch={refetchSettings}
              onFooterStateChange={setFooterState}
              showInlineSaveBar={false}
            />
          )
        ) : null}

        {activeSection === 'teams' ? (
          <SupportTeamsSettings canManage={canManageTeams} />
        ) : null}

        {activeSection === 'agents' ? (
          <SupportAgentsSettings canManage={canManageAgents} />
        ) : null}

        {activeSection === 'categories' ? (
          <SupportCategoriesSettings canManage={canManageCategories} />
        ) : null}

        {activeSection === 'canned-responses' ? (
          <SupportCannedResponsesSettings canManage={canManageCanned} />
        ) : null}
      </SettingsWorkspace>

      <SettingsUnsavedChangesGuard
        hasUnsavedChanges={hasUnsavedChanges}
        title={t('settings.common.unsavedGuardTitle')}
        description={t('settings.common.unsavedGuardDesc')}
        stayLabel={t('settings.common.stayHere')}
        leaveLabel={t('settings.common.leaveAnyway')}
        pendingSectionOpen={Boolean(pendingSection)}
        onConfirmPendingSection={() => {
          if (pendingSection) {
            commitSectionSelect(pendingSection)
          }
          setPendingSection(null)
        }}
        onCancelPendingSection={() => setPendingSection(null)}
      />
    </div>
  )
}

export { SupportSettingsPageContent as SupportSettingsPage }
