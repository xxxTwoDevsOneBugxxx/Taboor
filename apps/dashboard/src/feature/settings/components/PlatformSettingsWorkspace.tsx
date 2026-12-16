import { useEffect, useMemo, useState } from 'react'
import { isAxiosError } from 'axios'
import {
  CheckCircle2Icon,
  LockIcon,
  RotateCcwIcon,
  SettingsIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import PageHeader from '#/components/layout/PageHeader'
import {
  SettingsContextPanel,
  SettingsGroup,
  SettingsMobileNavigation,
  SettingsNavigation,
  SettingsRow,
  SettingsSaveBar,
  SettingsSection,
  SettingsUnitInput,
  SettingsUnsavedChangesGuard,
  SettingsWorkspace,
} from '#/components/settings'
import type { SettingsNavGroup } from '#/components/settings'
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from '#/components/ui/alert-dialog'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Checkbox } from '#/components/ui/checkbox'
import { Input } from '#/components/ui/input'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { toast } from '#/components/ui/toast'
import { AuthenticationSettingsContextSummary } from './AuthenticationSettingsContextSummary'
import {
  AUTH_SETTING_KEYS,
  AuthenticationSettingsEditor,
} from './AuthenticationSettingsEditor'
import { GeneralSettingsContextSummary } from './GeneralSettingsContextSummary'
import { GeneralSettingsEditor } from './GeneralSettingsEditor'
import { LocalizationSettingsContextSummary } from './LocalizationSettingsContextSummary'
import { LocalizationSettingsEditor } from './LocalizationSettingsEditor'
import { SecuritySettingsContextSummary } from './SecuritySettingsContextSummary'
import {
  SECURITY_SETTING_KEYS,
  SecuritySettingsEditor,
} from './SecuritySettingsEditor'
import { AnnouncementsWorkspace } from './AnnouncementsWorkspace'
import { EmailSettingsContextSummary } from './email/EmailSettingsContextSummary'
import { LegalDocumentsWorkspace } from './LegalDocumentsWorkspace'
import { MaintenanceSettingsEditor } from './MaintenanceSettingsEditor'
import { MobileAppSettingsWorkspace } from './MobileAppSettingsWorkspace'
import { SystemHealthWorkspace } from './SystemHealthWorkspace'
import { EmailSettingsWorkspace } from './email/EmailSettingsWorkspace'
import { NotificationSettingsContextSummary } from './NotificationSettingsContextSummary'
import { NotificationSettingsEditor } from './NotificationSettingsEditor'
import {
  useAuthenticationSettingsStatus,
  useEmailServiceStatus,
  useNotificationSettingsStatus,
  usePlatformSettingSection,
  usePlatformSettingsOverview,
  useResetPlatformSettingSection,
  useUpdatePlatformSettingSection,
} from '../hooks/use-platform-settings'
import { usePublicLocalization } from '../hooks/use-public-localization'
import type {
  PlatformSettingItem,
  PlatformSettingSectionDetail,
  PlatformSettingsGroupKey,
  PlatformSettingsSectionId,
} from '../types/platform-settings.types'
import {
  buildDraftFromSettings,
  computeDirtySettings,
  getPlatformSettingsIcon,
} from '../utils/platform-settings-config'

interface PlatformSettingsWorkspaceProps {
  activeSection: PlatformSettingsSectionId
  onSectionChange: (nextSection: PlatformSettingsSectionId) => void
}

const GROUP_ORDER: readonly PlatformSettingsGroupKey[] = [
  'core',
  'accessSecurity',
  'communications',
  'operations',
]

export function PlatformSettingsWorkspace({
  activeSection,
  onSectionChange,
}: PlatformSettingsWorkspaceProps) {
  const { t, i18n } = useTranslation('platformSettings')
  const [mobileNavOpen, setMobileNavOpen] = useState(false)
  const [pendingSection, setPendingSection] =
    useState<PlatformSettingsSectionId | null>(null)
  const [confirmedTargetSection, setConfirmedTargetSection] =
    useState<PlatformSettingsSectionId | null>(null)
  const [draft, setDraft] = useState<Record<string, string>>({})
  const [serverErrors, setServerErrors] = useState<Record<string, string>>({})
  const [restoreConfirmOpen, setRestoreConfirmOpen] = useState(false)
  const [highImpactConfirmOpen, setHighImpactConfirmOpen] = useState(false)
  const [highImpactReason, setHighImpactReason] = useState('')
  const [emailTab, setEmailTab] = useState<'config' | 'templates' | 'logs'>(
    'config',
  )

  const overviewQuery = usePlatformSettingsOverview()
  const overview = overviewQuery.data
  const { isLoaded: isPublicLocalizationLoaded } = usePublicLocalization()

  const viewableSections = useMemo(
    () => (overview?.sections ?? []).filter((s) => s.canView),
    [overview?.sections],
  )

  const resolvedActiveSection = useMemo<PlatformSettingsSectionId>(() => {
    if (viewableSections.some((s) => s.sectionKey === activeSection)) {
      return activeSection
    }
    return viewableSections[0]?.sectionKey ?? activeSection
  }, [activeSection, viewableSections])

  const activeSummary = useMemo(
    () =>
      viewableSections.find((s) => s.sectionKey === resolvedActiveSection) ??
      null,
    [resolvedActiveSection, viewableSections],
  )

  const sectionQuery = usePlatformSettingSection(
    resolvedActiveSection,
    Boolean(activeSummary?.canView),
  )
  const sectionDetail = sectionQuery.data

  const authStatusQuery = useAuthenticationSettingsStatus(
    resolvedActiveSection === 'authentication' && Boolean(activeSummary?.canView),
  )
  const authStatus = authStatusQuery.data ?? null

  const emailStatusQuery = useEmailServiceStatus(
    resolvedActiveSection === 'email' && Boolean(activeSummary?.canView),
  )
  const emailStatus = emailStatusQuery.data ?? null

  const notificationStatusQuery = useNotificationSettingsStatus(
    resolvedActiveSection === 'notifications' && Boolean(activeSummary?.canView),
  )
  const notificationStatus = notificationStatusQuery.data ?? null

  const updateMutation = useUpdatePlatformSettingSection(resolvedActiveSection)
  const resetMutation = useResetPlatformSettingSection(resolvedActiveSection)

  useEffect(() => {
    if (!sectionDetail) return
    setDraft(buildDraftFromSettings(sectionDetail.settings))
    setServerErrors({})
  }, [sectionDetail])

  const dirtyValues = useMemo(() => {
    if (!sectionDetail || !sectionDetail.isImplemented) return {}
    return computeDirtySettings(sectionDetail.settings, draft)
  }, [draft, sectionDetail])

  const isDirty = Object.keys(dirtyValues).length > 0

  const dirtySectionIds = useMemo(() => {
    const set = new Set<PlatformSettingsSectionId>()
    if (isDirty) {
      set.add(resolvedActiveSection)
    }
    return set
  }, [isDirty, resolvedActiveSection])

  const clientErrors = useMemo(() => {
    if (!sectionDetail || !sectionDetail.isImplemented) return {}
    const errs: Record<string, string> = {}

    for (const item of sectionDetail.settings) {
      if (!item.isEditable) continue
      const val = (draft[item.key] ?? '').trim()

      if (item.constraints.required && val === '') {
        errs[item.key] = t('messages.requiredField')
        continue
      }

      if (val === '') continue

      if (
        item.constraints.minLength !== null &&
        val.length < item.constraints.minLength
      ) {
        errs[item.key] = t('messages.minLengthError', {
          min: item.constraints.minLength,
        })
        continue
      }

      if (
        item.constraints.maxLength !== null &&
        val.length > item.constraints.maxLength
      ) {
        errs[item.key] = t('messages.maxLengthError', {
          max: item.constraints.maxLength,
        })
        continue
      }

      if (item.valueType === 'Integer' || item.valueType === 'Decimal') {
        const num = Number(val)
        if (Number.isNaN(num)) {
          errs[item.key] = t('messages.invalidNumber')
          continue
        }
        if (
          item.constraints.minValue !== null &&
          num < item.constraints.minValue
        ) {
          errs[item.key] = t('messages.minValueError', {
            min: item.constraints.minValue,
          })
          continue
        }
        if (
          item.constraints.maxValue !== null &&
          num > item.constraints.maxValue
        ) {
          errs[item.key] = t('messages.maxValueError', {
            max: item.constraints.maxValue,
          })
          continue
        }
      }

      if (item.valueType === 'Url') {
        try {
          const parsed = new URL(val)
          if (parsed.protocol !== 'http:' && parsed.protocol !== 'https:') {
            errs[item.key] = t('messages.invalidUrl')
          } else if (
            item.constraints.requireHttpsUrl &&
            parsed.protocol !== 'https:'
          ) {
            errs[item.key] = t('messages.httpsRequired')
          }
        } catch {
          errs[item.key] = t('messages.invalidUrl')
        }
      }

      if (item.valueType === 'Email') {
        const emailRegex = /^[^\s@]+@[^\s@]+\.[^\s@]+$/
        if (!emailRegex.test(val)) {
          errs[item.key] = t('messages.invalidEmail')
          continue
        }
      }

      if (
        item.key === 'general.contactPhone' ||
        item.key === 'general.whatsappNumber'
      ) {
        const digits = val.replace(/\D/g, '').length
        if (digits < 7 || digits > 15 || !/^\+?[0-9\s\-().]{7,30}$/.test(val)) {
          errs[item.key] = t('messages.invalidPhone')
          continue
        }
      }

      if (
        item.valueType === 'String' &&
        (val.includes('<') ||
          val.includes('>') ||
          /javascript:/i.test(val) ||
          /data:/i.test(val))
      ) {
        errs[item.key] = t('messages.htmlNotAllowed')
      }
    }

    if (sectionDetail.sectionKey === 'security') {
      const minLen = Number(draft[SECURITY_SETTING_KEYS.passwordMinLength] ?? 8)
      const maxLen = Number(draft[SECURITY_SETTING_KEYS.passwordMaxLength] ?? 128)
      if (!Number.isNaN(minLen) && !Number.isNaN(maxLen) && minLen > maxLen) {
        errs[SECURITY_SETTING_KEYS.passwordMinLength] = t(
          'security.validation.minGreaterThanMax',
        )
      }

      const refreshDays = Number(
        draft[SECURITY_SETTING_KEYS.refreshTokenExpiryDays] ?? 7,
      )
      const rememberDays = Number(
        draft[SECURITY_SETTING_KEYS.rememberMeExpiryDays] ?? 30,
      )
      if (
        !Number.isNaN(refreshDays) &&
        !Number.isNaN(rememberDays) &&
        rememberDays < refreshDays
      ) {
        errs[SECURITY_SETTING_KEYS.rememberMeExpiryDays] = t(
          'security.validation.rememberMeShorterThanRefresh',
        )
      }
    }

    return errs
  }, [draft, sectionDetail, t])

  const mergedErrors = useMemo(
    () => ({ ...serverErrors, ...clientErrors }),
    [clientErrors, serverErrors],
  )
  const hasValidationError = Object.keys(mergedErrors).length > 0

  const navGroups = useMemo<
    SettingsNavGroup<PlatformSettingsSectionId>[]
  >(() => {
    return GROUP_ORDER.map((groupKey) => ({
      id: groupKey,
      label: t(`groups.${groupKey}`),
      items: viewableSections
        .filter((s) => s.groupKey === groupKey)
        .map((s) => ({
          id: s.sectionKey,
          label: s.title,
          icon: getPlatformSettingsIcon(s.iconName),
          badge: !s.isImplemented ? s.plannedStep : undefined,
        })),
    })).filter((g) => g.items.length > 0)
  }, [t, viewableSections])

  const handleSelectSection = (nextSection: PlatformSettingsSectionId) => {
    if (nextSection === resolvedActiveSection) return
    if (isDirty) {
      setPendingSection(nextSection)
      return
    }
    onSectionChange(nextSection)
  }

  useEffect(() => {
    if (confirmedTargetSection && !isDirty) {
      const target = confirmedTargetSection
      setConfirmedTargetSection(null)
      onSectionChange(target)
    }
  }, [confirmedTargetSection, isDirty, onSectionChange])

  const handleDiscard = () => {
    if (!sectionDetail) return
    setDraft(buildDraftFromSettings(sectionDetail.settings))
    setServerErrors({})
  }

  const isHighImpactChange = useMemo(() => {
    if (resolvedActiveSection === 'authentication') {
      const watchedKeys = [
        AUTH_SETTING_KEYS.customerRegistrationEnabled,
        AUTH_SETTING_KEYS.businessRegistrationEnabled,
        AUTH_SETTING_KEYS.invitationRegistrationEnabled,
        AUTH_SETTING_KEYS.emailPasswordEnabled,
        AUTH_SETTING_KEYS.googleEnabled,
        AUTH_SETTING_KEYS.facebookEnabled,
        AUTH_SETTING_KEYS.emailVerificationRequired,
      ]
      return watchedKeys.some((k) => k in dirtyValues)
    }

    if (resolvedActiveSection === 'security') {
      const watchedKeys = [
        SECURITY_SETTING_KEYS.passwordMinLength,
        SECURITY_SETTING_KEYS.passwordMaxLength,
        SECURITY_SETTING_KEYS.passwordRequireUppercase,
        SECURITY_SETTING_KEYS.passwordRequireLowercase,
        SECURITY_SETTING_KEYS.passwordRequireDigit,
        SECURITY_SETTING_KEYS.passwordRequireNonAlphanumeric,
        SECURITY_SETTING_KEYS.passwordRejectCommonPasswords,
        SECURITY_SETTING_KEYS.passwordHistoryCount,
        SECURITY_SETTING_KEYS.accountLockoutEnabled,
        SECURITY_SETTING_KEYS.maxFailedLoginAttempts,
        SECURITY_SETTING_KEYS.accountLockoutMinutes,
        SECURITY_SETTING_KEYS.accessTokenExpiryMinutes,
        SECURITY_SETTING_KEYS.refreshTokenExpiryDays,
        SECURITY_SETTING_KEYS.rememberMeExpiryDays,
        SECURITY_SETTING_KEYS.maxConcurrentSessions,
      ]
      return watchedKeys.some((k) => k in dirtyValues)
    }

    return false
  }, [dirtyValues, resolvedActiveSection])

  const isMaintenanceTimeZoneBlocked =
    sectionDetail?.sectionKey === 'maintenance' && !isPublicLocalizationLoaded

  const executeSave = async (reason?: string | null) => {
    if (
      !sectionDetail ||
      !isDirty ||
      hasValidationError ||
      isMaintenanceTimeZoneBlocked
    ) {
      return
    }
    setServerErrors({})

    try {
      await updateMutation.mutateAsync({
        values: dirtyValues,
        expectedConcurrencyStamp: sectionDetail.concurrencyStamp,
        reason: reason?.trim() ? reason.trim() : null,
      })
      toast.add({ title: t('messages.saved'), type: 'success' })
    } catch (error) {
      if (isAxiosError(error) && error.response?.status === 409) {
        toast.add({ title: t('messages.conflictError'), type: 'error' })
        await sectionQuery.refetch()
        return
      }

      const apiErrors = isAxiosError(error)
        ? (error.response?.data?.errors as Record<string, string[]> | undefined)
        : undefined
      if (apiErrors) {
        const mapped: Record<string, string> = {}
        for (const [k, msgs] of Object.entries(apiErrors)) {
          if (msgs.length > 0) mapped[k] = msgs[0]
        }
        setServerErrors(mapped)
      }

      toast.add({ title: t('messages.saveError'), type: 'error' })
    }
  }

  const handleSave = async () => {
    if (
      !sectionDetail ||
      !isDirty ||
      hasValidationError ||
      isMaintenanceTimeZoneBlocked
    ) {
      return
    }
    if (isHighImpactChange) {
      setHighImpactReason('')
      setHighImpactConfirmOpen(true)
      return
    }
    await executeSave()
  }

  const handleResetDefaults = async () => {
    if (!sectionDetail) return
    try {
      await resetMutation.mutateAsync({
        expectedConcurrencyStamp: sectionDetail.concurrencyStamp,
      })
      toast.add({ title: t('messages.restored'), type: 'success' })
    } catch (error) {
      if (isAxiosError(error) && error.response?.status === 409) {
        toast.add({ title: t('messages.conflictError'), type: 'error' })
        await sectionQuery.refetch()
        return
      }
      toast.add({ title: t('messages.saveError'), type: 'error' })
    }
  }

  if (overviewQuery.isLoading) {
    return (
      <div className="space-y-6">
        <PageHeader
          title={t('pageTitle')}
          description={t('pageDescription')}
        />
        <div
          className="rounded-xl border border-border/70 bg-card p-8 text-center text-sm text-muted-foreground"
          role="status"
        >
          {t('states.loading')}
        </div>
      </div>
    )
  }

  if (overviewQuery.isError || !overview) {
    return (
      <div className="space-y-6">
        <PageHeader
          title={t('pageTitle')}
          description={t('pageDescription')}
        />
        <div className="rounded-xl border border-destructive/30 bg-card p-8 text-center">
          <h2 className="text-base font-semibold text-foreground">
            {t('states.loadErrorTitle')}
          </h2>
          <p className="mt-1 text-sm text-muted-foreground">
            {t('states.loadErrorDescription')}
          </p>
          <Button
            type="button"
            variant="outline"
            size="sm"
            className="mt-4"
            onClick={() => void overviewQuery.refetch()}
          >
            {t('states.retry')}
          </Button>
        </div>
      </div>
    )
  }

  if (viewableSections.length === 0) {
    return (
      <div className="space-y-6">
        <PageHeader
          title={t('pageTitle')}
          description={t('pageDescription')}
        />
        <div className="rounded-xl border border-border/70 bg-card p-8 text-center">
          <LockIcon className="mx-auto h-6 w-6 text-muted-foreground" />
          <h2 className="mt-3 text-base font-semibold text-foreground">
            {t('states.noPermissionTitle')}
          </h2>
          <p className="mt-1 text-sm text-muted-foreground">
            {t('states.noPermissionDescription')}
          </p>
        </div>
      </div>
    )
  }

  const ActiveIcon = activeSummary
    ? getPlatformSettingsIcon(activeSummary.iconName)
    : SettingsIcon

  return (
    <div className="flex flex-col gap-4 lg:h-[calc(100svh-8.75rem)] lg:overflow-hidden">
      <PageHeader
        title={t('pageTitle')}
        description={t('pageDescription')}
      />

      <SettingsWorkspace
        className="min-h-0 flex-1"
        footer={
          sectionDetail &&
          sectionDetail.isImplemented &&
          sectionDetail.settings.length > 0 ? (
            <SettingsSaveBar
              isDirty={isDirty}
              isSaving={updateMutation.isPending}
              canEdit={sectionDetail.canManage}
              hasValidationError={
                hasValidationError || isMaintenanceTimeZoneBlocked
              }
              onSave={() => void handleSave()}
              onDiscard={handleDiscard}
              saveLabel={t('actions.saveChanges')}
              savingLabel={t('actions.saving')}
              discardLabel={t('actions.discardChanges')}
              unsavedLabel={t('actions.unsavedChanges')}
              readOnlyLabel={
                !sectionDetail.canManage
                  ? t('actions.readOnlyNotice')
                  : undefined
              }
            />
          ) : undefined
        }
        navigation={
          <SettingsNavigation
            groups={navGroups}
            activeId={resolvedActiveSection}
            onSelect={handleSelectSection}
            dirtySectionIds={dirtySectionIds}
          />
        }
        mobileNavigation={
          <SettingsMobileNavigation
            title={t('mobileNavTitle')}
            groups={navGroups}
            activeId={resolvedActiveSection}
            onSelect={handleSelectSection}
            dirtySectionIds={dirtySectionIds}
            open={mobileNavOpen}
            onOpenChange={setMobileNavOpen}
            side={i18n.dir() === 'rtl' ? 'right' : 'left'}
          />
        }
        contextPanel={
          sectionDetail && sectionDetail.sectionKey === 'general' && sectionDetail.isImplemented ? (
            <GeneralSettingsContextSummary
              detail={sectionDetail}
              draft={draft}
              isDirty={isDirty}
            />
          ) : sectionDetail && sectionDetail.sectionKey === 'localization' && sectionDetail.isImplemented ? (
            <LocalizationSettingsContextSummary
              detail={sectionDetail}
              draft={draft}
              isDirty={isDirty}
            />
          ) : sectionDetail && sectionDetail.sectionKey === 'authentication' && sectionDetail.isImplemented ? (
            <AuthenticationSettingsContextSummary
              detail={sectionDetail}
              draft={draft}
              isDirty={isDirty}
              status={authStatus}
            />
          ) : sectionDetail && sectionDetail.sectionKey === 'security' && sectionDetail.isImplemented ? (
            <SecuritySettingsContextSummary
              detail={sectionDetail}
              draft={draft}
              isDirty={isDirty}
            />
          ) : sectionDetail &&
            sectionDetail.sectionKey === 'email' &&
            sectionDetail.isImplemented &&
            emailTab === 'config' ? (
            <EmailSettingsContextSummary
              detail={sectionDetail}
              draft={draft}
              isDirty={isDirty}
              status={emailStatus}
            />
          ) : sectionDetail &&
            sectionDetail.sectionKey === 'notifications' &&
            sectionDetail.isImplemented ? (
            <NotificationSettingsContextSummary
              draft={draft}
              status={notificationStatus}
            />
          ) : sectionDetail &&
            sectionDetail.sectionKey === 'email' &&
            sectionDetail.isImplemented ? undefined : (
            <SettingsContextPanel
              aboutTitle={t('context.aboutTitle')}
              aboutDescription={t('context.aboutDescription')}
              policiesTitle={t('context.policiesTitle')}
              policies={[
                {
                  label: t('context.persistenceModelLabel'),
                },
                {
                  label: t('context.cacheStrategyLabel', {
                    seconds: overview.infrastructure.cacheTtlSeconds,
                  }),
                },
                {
                  label: t('context.precedenceLabel'),
                },
                {
                  label: t('context.registeredSectionsLabel', {
                    count: overview.infrastructure.registeredSectionsCount,
                  }),
                },
                {
                  label: t('context.activeSettingsLabel', {
                    count: overview.infrastructure.activeProductionSettingsCount,
                  }),
                  isDraft: isDirty,
                },
              ]}
              hasDraftChanges={isDirty}
              unsavedBadgeLabel={t('actions.unsavedChanges')}
              notesTitle={t('context.notesTitle')}
              notes={[
                t('context.note1'),
                t('context.note2'),
                t('context.note3'),
              ]}
            />
          )
        }
      >
        {sectionQuery.isLoading ? (
          <div
            className="rounded-xl border border-border/70 bg-card p-8 text-center text-sm text-muted-foreground"
            role="status"
          >
            {t('states.loading')}
          </div>
        ) : sectionQuery.isError || !sectionDetail ? (
          <div className="rounded-xl border border-destructive/30 bg-card p-8 text-center">
            <h2 className="text-base font-semibold text-foreground">
              {t('states.loadErrorTitle')}
            </h2>
            <p className="mt-1 text-sm text-muted-foreground">
              {t('states.loadErrorDescription')}
            </p>
            <Button
              type="button"
              variant="outline"
              size="sm"
              className="mt-4"
              onClick={() => void sectionQuery.refetch()}
            >
              {t('states.retry')}
            </Button>
          </div>
        ) : (
          <SettingsSection
            title={sectionDetail.title}
            description={sectionDetail.description}
            icon={ActiveIcon}
            width={
              sectionDetail.sectionKey === 'email' && emailTab !== 'config'
                ? 'wide'
                : 'form'
            }
            actions={
              <div className="flex flex-wrap items-center gap-2">
                <Badge variant={sectionDetail.isImplemented ? 'default' : 'secondary'}>
                  {sectionDetail.isImplemented
                    ? t('badges.implemented')
                    : t('badges.plannedStep', {
                        step: sectionDetail.plannedStep,
                      })}
                </Badge>
                <Badge variant="outline">
                  {t('meta.version', { version: sectionDetail.version })}
                </Badge>
                {sectionDetail.isImplemented &&
                  sectionDetail.canRestoreDefaults &&
                  sectionDetail.settings.some((s) => s.isOverridden) && (
                    <Button
                      type="button"
                      variant="outline"
                      size="sm"
                      disabled={resetMutation.isPending}
                      onClick={() => setRestoreConfirmOpen(true)}
                    >
                      <RotateCcwIcon className="me-1.5 h-3.5 w-3.5" />
                      {t('actions.restoreDefaults')}
                    </Button>
                  )}
              </div>
            }
          >
            {!sectionDetail.isImplemented ? (
              <PlannedSectionInfrastructureCard
                detail={sectionDetail}
              />
            ) : sectionDetail.settings.length === 0 &&
              !['announcements', 'legal', 'systemHealth', 'mobileApp'].includes(
                sectionDetail.sectionKey,
              ) ? (
              <SettingsGroup>
                <div className="p-6 text-sm text-muted-foreground">
                  {t('states.noSettings')}
                </div>
              </SettingsGroup>
            ) : (
              <>
                {sectionDetail.sectionKey === 'general' ? (
                  <GeneralSettingsEditor
                    settings={sectionDetail.settings}
                    draft={draft}
                    errors={mergedErrors}
                    sectionVersion={sectionDetail.version}
                    onChange={(key, nextVal) => {
                      setDraft((prev) => ({ ...prev, [key]: nextVal }))
                      if (serverErrors[key]) {
                        setServerErrors((prev) => {
                          const copy = { ...prev }
                          delete copy[key]
                          return copy
                        })
                      }
                    }}
                  />
                ) : sectionDetail.sectionKey === 'localization' ? (
                  <LocalizationSettingsEditor
                    settings={sectionDetail.settings}
                    draft={draft}
                    errors={mergedErrors}
                    onChange={(key, nextVal) => {
                      setDraft((prev) => ({ ...prev, [key]: nextVal }))
                      if (serverErrors[key]) {
                        setServerErrors((prev) => {
                          const copy = { ...prev }
                          delete copy[key]
                          return copy
                        })
                      }
                    }}
                  />
                ) : sectionDetail.sectionKey === 'authentication' ? (
                  <AuthenticationSettingsEditor
                    settings={sectionDetail.settings}
                    draft={draft}
                    errors={mergedErrors}
                    status={authStatus}
                    onChange={(key, nextVal) => {
                      setDraft((prev) => ({ ...prev, [key]: nextVal }))
                      if (serverErrors[key]) {
                        setServerErrors((prev) => {
                          const copy = { ...prev }
                          delete copy[key]
                          return copy
                        })
                      }
                    }}
                  />
                ) : sectionDetail.sectionKey === 'security' ? (
                  <SecuritySettingsEditor
                    settings={sectionDetail.settings}
                    draft={draft}
                    errors={mergedErrors}
                    onChange={(key, nextVal) => {
                      setDraft((prev) => ({ ...prev, [key]: nextVal }))
                      if (serverErrors[key]) {
                        setServerErrors((prev) => {
                          const copy = { ...prev }
                          delete copy[key]
                          return copy
                        })
                      }
                    }}
                  />
                ) : sectionDetail.sectionKey === 'notifications' &&
                  sectionDetail.settings.some((s) =>
                    s.key.startsWith('notifications.'),
                  ) ? (
                  <NotificationSettingsEditor
                    settings={sectionDetail.settings}
                    draft={draft}
                    errors={mergedErrors}
                    status={notificationStatus}
                    onChange={(key, nextVal) => {
                      setDraft((prev) => ({ ...prev, [key]: nextVal }))
                      if (serverErrors[key]) {
                        setServerErrors((prev) => {
                          const copy = { ...prev }
                          delete copy[key]
                          return copy
                        })
                      }
                    }}
                  />
                ) : sectionDetail.sectionKey === 'announcements' ? (
                  <AnnouncementsWorkspace
                    canManage={sectionDetail.canManage}
                    canPublish={sectionDetail.canManage}
                    canSchedule={sectionDetail.canManage}
                  />
                ) : sectionDetail.sectionKey === 'maintenance' ? (
                  <MaintenanceSettingsEditor
                    settings={sectionDetail.settings}
                    draft={draft}
                    errors={mergedErrors}
                    onChange={(key, nextVal) => {
                      setDraft((prev) => ({ ...prev, [key]: nextVal }))
                      if (serverErrors[key]) {
                        setServerErrors((prev) => {
                          const copy = { ...prev }
                          delete copy[key]
                          return copy
                        })
                      }
                    }}
                  />
                ) : sectionDetail.sectionKey === 'legal' ? (
                  <LegalDocumentsWorkspace
                    canManage={sectionDetail.canManage}
                    canPublish={sectionDetail.canManage}
                    canRestore={sectionDetail.canRestoreDefaults}
                  />
                ) : sectionDetail.sectionKey === 'systemHealth' ? (
                  <SystemHealthWorkspace canRunDiagnostics={sectionDetail.canManage} />
                ) : sectionDetail.sectionKey === 'mobileApp' ? (
                  <MobileAppSettingsWorkspace
                    canManage={sectionDetail.canManage}
                    canActivate={sectionDetail.canManage}
                    canSchedule={sectionDetail.canRestoreDefaults}
                  />
                ) : sectionDetail.sectionKey === 'email' ? (
                  <EmailSettingsWorkspace
                    settings={sectionDetail.settings}
                    draft={draft}
                    errors={mergedErrors}
                    canManage={sectionDetail.canManage}
                    canRestoreDefaults={sectionDetail.canRestoreDefaults}
                    status={emailStatus}
                    activeTab={emailTab}
                    onTabChange={setEmailTab}
                    onChange={(key, nextVal) => {
                      setDraft((prev) => ({ ...prev, [key]: nextVal }))
                      if (serverErrors[key]) {
                        setServerErrors((prev) => {
                          const copy = { ...prev }
                          delete copy[key]
                          return copy
                        })
                      }
                    }}
                  />
                ) : (
                  <SettingsGroup divided>
                    {sectionDetail.settings.map((item) => (
                      <SettingRowEditor
                        key={item.key}
                        item={item}
                        value={draft[item.key] ?? ''}
                        error={mergedErrors[item.key] ?? null}
                        onChange={(nextVal) => {
                          setDraft((prev) => ({ ...prev, [item.key]: nextVal }))
                          if (serverErrors[item.key]) {
                            setServerErrors((prev) => {
                              const copy = { ...prev }
                              delete copy[item.key]
                              return copy
                            })
                          }
                        }}
                      />
                    ))}
                  </SettingsGroup>
                )}
              </>
            )}
          </SettingsSection>
        )}
      </SettingsWorkspace>

      <SettingsUnsavedChangesGuard
        hasUnsavedChanges={isDirty}
        title={t('unsavedDialog.title')}
        description={t('unsavedDialog.description')}
        stayLabel={t('unsavedDialog.stay')}
        leaveLabel={t('unsavedDialog.leave')}
        pendingSectionOpen={pendingSection !== null}
        onConfirmPendingSection={() => {
          const target = pendingSection
          setPendingSection(null)
          handleDiscard()
          if (target) setConfirmedTargetSection(target)
        }}
        onCancelPendingSection={() => setPendingSection(null)}
      />

      <AlertDialog
        open={restoreConfirmOpen}
        onOpenChange={setRestoreConfirmOpen}
      >
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>
              {resolvedActiveSection === 'general'
                ? t('restoreDialog.title')
                : resolvedActiveSection === 'localization'
                  ? t('localization.restoreDialog.title')
                  : resolvedActiveSection === 'authentication'
                    ? t('authentication.restoreDialog.title')
                    : resolvedActiveSection === 'security'
                      ? t('security.restoreDialog.title')
                      : t('restoreDialog.genericTitle', {
                          section: sectionDetail?.title ?? resolvedActiveSection,
                        })}
            </AlertDialogTitle>
            <AlertDialogDescription>
              {resolvedActiveSection === 'general'
                ? t('restoreDialog.description')
                : resolvedActiveSection === 'localization'
                  ? t('localization.restoreDialog.description')
                  : resolvedActiveSection === 'authentication'
                    ? t('authentication.restoreDialog.description')
                    : resolvedActiveSection === 'security'
                      ? t('security.restoreDialog.description')
                      : t('restoreDialog.genericDescription', {
                          section: sectionDetail?.title ?? resolvedActiveSection,
                        })}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>{t('restoreDialog.cancel')}</AlertDialogCancel>
            <AlertDialogAction
              onClick={() => {
                setRestoreConfirmOpen(false)
                void handleResetDefaults()
              }}
            >
              {t('restoreDialog.confirm')}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
      <AlertDialog
        open={highImpactConfirmOpen}
        onOpenChange={setHighImpactConfirmOpen}
      >
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>
              {resolvedActiveSection === 'security'
                ? t('security.confirmDialog.title')
                : t('authentication.confirmDialog.title')}
            </AlertDialogTitle>
            <AlertDialogDescription>
              {resolvedActiveSection === 'security'
                ? t('security.confirmDialog.description')
                : t('authentication.confirmDialog.description')}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <div className="space-y-2 py-1">
            <label
              htmlFor="auth-high-impact-reason"
              className="text-xs font-medium text-foreground"
            >
              {t('authentication.confirmDialog.reasonLabel')}
            </label>
            <Input
              id="auth-high-impact-reason"
              value={highImpactReason}
              onChange={(e) => setHighImpactReason(e.target.value)}
              placeholder={t('authentication.confirmDialog.reasonPlaceholder')}
              maxLength={500}
            />
          </div>
          <AlertDialogFooter>
            <AlertDialogCancel>
              {t('authentication.confirmDialog.cancel')}
            </AlertDialogCancel>
            <AlertDialogAction
              onClick={() => {
                setHighImpactConfirmOpen(false)
                void executeSave(highImpactReason)
              }}
            >
              {resolvedActiveSection === 'security'
                ? t('security.confirmDialog.confirm')
                : t('authentication.confirmDialog.confirm')}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </div>
  )
}

function PlannedSectionInfrastructureCard({
  detail,
}: {
  detail: PlatformSettingSectionDetail
}) {
  const { t } = useTranslation('platformSettings')
  const guarantees = [
    t('states.pendingGuaranteeRegistry'),
    t('states.pendingGuaranteeConcurrency', {
      stamp: detail.concurrencyStamp,
    }),
    t('states.pendingGuaranteePermissions'),
    t('states.pendingGuaranteeAudit'),
    t('states.pendingGuaranteeCache'),
  ]

  return (
    <SettingsGroup
      title={t('states.pendingTitle')}
      description={t('states.pendingDescription', {
        step: detail.plannedStep,
      })}
    >
      <div className="space-y-3 p-5">
        <div className="text-xs font-medium uppercase tracking-wide text-muted-foreground">
          {t('states.pendingDetailsTitle')}
        </div>
        <ul className="space-y-2 text-sm text-foreground">
          {guarantees.map((line) => (
            <li key={line} className="flex items-start gap-2">
              <CheckCircle2Icon className="mt-0.5 h-4 w-4 shrink-0 text-primary" />
              <span>{line}</span>
            </li>
          ))}
        </ul>
      </div>
    </SettingsGroup>
  )
}

function SettingRowEditor({
  item,
  value,
  error,
  onChange,
}: {
  item: PlatformSettingItem
  value: string
  error: string | null
  onChange: (value: string) => void
}) {
  const { t } = useTranslation('platformSettings')

  return (
    <SettingsRow
      title={item.title}
      htmlFor={item.key}
      description={item.description}
      required={item.constraints.required}
      error={error}
    >
      <div className="flex flex-col items-end gap-1.5">
        {item.valueType === 'Boolean' ? (
          <Checkbox
            id={item.key}
            checked={value === 'true'}
            disabled={!item.isEditable}
            onCheckedChange={(checked) =>
              onChange(checked === true ? 'true' : 'false')
            }
          />
        ) : item.valueType === 'Enum' && item.constraints.allowedValues ? (
          <Select
            value={value}
            disabled={!item.isEditable}
            onValueChange={(nextVal) => onChange(nextVal ?? '')}
          >
            <SelectTrigger id={item.key} className="w-full sm:w-64">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              {item.constraints.allowedValues.map((opt) => (
                <SelectItem key={opt} value={opt}>
                  {opt}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        ) : item.valueType === 'Integer' || item.valueType === 'Decimal' ? (
          <SettingsUnitInput
            id={item.key}
            value={Number(value || 0)}
            onChange={onChange}
            unit={item.valueType}
            min={item.constraints.minValue ?? undefined}
            max={item.constraints.maxValue ?? undefined}
            disabled={!item.isEditable}
            invalid={Boolean(error)}
            ariaLabel={item.title}
          />
        ) : (
          <Input
            id={item.key}
            type={item.valueType === 'Email' ? 'email' : 'text'}
            dir={
              item.valueType === 'Url' || item.valueType === 'Email'
                ? 'ltr'
                : undefined
            }
            value={value}
            disabled={!item.isEditable}
            onChange={(e) => onChange(e.target.value)}
            className="w-full sm:w-72"
          />
        )}
        <div className="flex items-center gap-2 text-xs text-muted-foreground">
          {item.isOverridden && (
            <Badge variant="outline" className="h-5 px-1.5 text-[11px]">
              {t('badges.overridden')}
            </Badge>
          )}
          {!item.isEditable && (
            <Badge variant="secondary" className="h-5 px-1.5 text-[11px]">
              {t('badges.readOnly')}
            </Badge>
          )}
          {item.defaultValue !== null && (
            <span>
              {t('meta.defaultValue', { value: item.defaultValue })}
            </span>
          )}
        </div>
      </div>
    </SettingsRow>
  )
}
