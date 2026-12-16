import { useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import {
  CalendarClockIcon,
  CheckCircle2Icon,
  InfoIcon,
  SmartphoneIcon,
  XCircleIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import {
  fromLocalDateTimeInput,
  getSettingsErrorMessage,
} from '../utils/platform-settings-config'
import { SettingsGroup } from '#/components/settings'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
import { SegmentedControl } from '#/components/ui/segmented-control'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { Textarea } from '#/components/ui/textarea'
import { toast } from '#/components/ui/toast'
import { formatPlatformDateTime } from '#/lib/platform-format'
import { platformSettingsApi } from '../api/platform-settings-api'
import {
  platformSettingsKeys,
  useMobileAppOverview,
} from '../hooks/use-platform-settings'
import { usePublicLocalization } from '../hooks/use-public-localization'
import { PlatformTimeZoneGuardNotice } from './PlatformTimeZoneGuardNotice'
import type {
  MobilePlatform,
  MobileUpdatePolicyType,
} from '../types/platform-settings.types'

interface MobileAppSettingsWorkspaceProps {
  canManage: boolean
  canActivate: boolean
  canSchedule: boolean
}

export function MobileAppSettingsWorkspace({
  canManage,
  canActivate,
  canSchedule,
}: MobileAppSettingsWorkspaceProps) {
  const { t, i18n } = useTranslation('platformSettings')
  const queryClient = useQueryClient()
  const {
    localization,
    isLoaded,
    isFetching: isLocalizationFetching,
    isError: isLocalizationError,
    refetch: refetchLocalization,
  } = usePublicLocalization()
  const activeTimeZone = localization.defaultTimeZone
  const [platform, setPlatform] = useState<MobilePlatform>('Android')
  const overviewQuery = useMobileAppOverview(platform, true)

  const [latestVersion, setLatestVersion] = useState('1.0.0')
  const [minVersion, setMinVersion] = useState('1.0.0')
  const [buildNumber, setBuildNumber] = useState('')
  const [updatePolicy, setUpdatePolicy] = useState<MobileUpdatePolicyType>('Optional')
  const [storeUrl, setStoreUrl] = useState(
    'https://play.google.com/store/apps/details?id=com.taboor.app',
  )
  const [notesEn, setNotesEn] = useState('')
  const [notesAr, setNotesAr] = useState('')
  const [msgEn, setMsgEn] = useState('')
  const [msgAr, setMsgAr] = useState('')
  const [storeConfirmed, setStoreConfirmed] = useState(false)
  const [scheduledAt, setScheduledAt] = useState('')
  const [busy, setBusy] = useState(false)

  const refreshAll = async () => {
    await queryClient.invalidateQueries({ queryKey: platformSettingsKeys.all })
  }

  const handleCreateDraft = async () => {
    setBusy(true)
    try {
      await platformSettingsApi.createMobileReleasePolicy({
        platform,
        latestVersion,
        minimumSupportedVersion: minVersion,
        buildNumber: buildNumber ? Number(buildNumber) : null,
        updatePolicy,
        storeUrl,
        releaseNotesEn: notesEn,
        releaseNotesAr: notesAr,
        updateMessageEn: msgEn,
        updateMessageAr: msgAr,
        storeAvailabilityConfirmed: storeConfirmed,
      })
      await refreshAll()
      toast.add({ title: t('messages.saved'), type: 'success' })
    } catch (err) {
      toast.add({
        title: getSettingsErrorMessage(err, t('messages.saveError')),
        type: 'error',
      })
    } finally {
      setBusy(false)
    }
  }

  const handleActivate = async (id: string, stamp: string, confirmed: boolean) => {
    setBusy(true)
    try {
      await platformSettingsApi.activateMobileReleasePolicy(id, {
        storeAvailabilityConfirmed: confirmed || storeConfirmed,
        expectedConcurrencyStamp: stamp,
      })
      await refreshAll()
      toast.add({ title: t('mobileApp.messages.activated'), type: 'success' })
    } catch (err) {
      toast.add({
        title: getSettingsErrorMessage(err, t('messages.saveError')),
        type: 'error',
      })
    } finally {
      setBusy(false)
    }
  }

  const handleSchedule = async (id: string, stamp: string, confirmed: boolean) => {
    if (!scheduledAt || !isLoaded) return
    const parsedScheduledAt = fromLocalDateTimeInput(scheduledAt, activeTimeZone)
    if (!parsedScheduledAt) {
      toast.add({
        title: t('messages.invalidPlatformDateTime', {
          timeZone: activeTimeZone,
        }),
        type: 'error',
      })
      return
    }
    setBusy(true)
    try {
      await platformSettingsApi.scheduleMobileReleasePolicy(id, {
        scheduledAtUtc: parsedScheduledAt,
        storeAvailabilityConfirmed: confirmed || storeConfirmed,
        expectedConcurrencyStamp: stamp,
      })
      await refreshAll()
      toast.add({ title: t('mobileApp.messages.scheduled'), type: 'success' })
    } catch (err) {
      toast.add({
        title: getSettingsErrorMessage(err, t('messages.saveError')),
        type: 'error',
      })
    } finally {
      setBusy(false)
    }
  }

  const handleCancel = async (id: string, stamp: string) => {
    setBusy(true)
    try {
      await platformSettingsApi.cancelMobileReleasePolicy(id, stamp)
      await refreshAll()
      toast.add({ title: t('mobileApp.messages.canceled'), type: 'success' })
    } catch (err) {
      toast.add({
        title: getSettingsErrorMessage(err, t('messages.saveError')),
        type: 'error',
      })
    } finally {
      setBusy(false)
    }
  }

  const overview = overviewQuery.data

  return (
    <div className="space-y-5">
      <PlatformTimeZoneGuardNotice
        isError={isLocalizationError}
        isLoaded={isLoaded}
        isRetrying={isLocalizationFetching}
        onRetry={() => void refetchLocalization()}
      />
      <SegmentedControl<MobilePlatform>
        asTabs
        ariaLabel={t('mobileApp.platformSelector')}
        value={platform}
        onValueChange={(next) => {
          setPlatform(next)
          setStoreUrl(
            next === 'Android'
              ? 'https://play.google.com/store/apps/details?id=com.taboor.app'
              : 'https://apps.apple.com/app/taboor/id000000000',
          )
        }}
        options={[
          { value: 'Android', label: 'Android (Google Play)' },
          { value: 'Ios', label: 'iOS (App Store)' },
        ]}
      />

      {overview && (
        <SettingsGroup
          title={t('mobileApp.active.title', {
            platform: platform === 'Ios' ? 'iOS' : 'Android',
          })}
          description={overview.schedulingGuaranteeNotice}
        >
          <div className="space-y-3 p-5 text-xs">
            <div className="flex items-start gap-2 rounded-lg border border-amber-500/30 bg-amber-500/10 p-3 text-amber-900 dark:text-amber-200">
              <InfoIcon className="mt-0.5 size-4 shrink-0" />
              <p>{overview.storeWorkflowNotice}</p>
            </div>

            {overview.effectiveActivePolicy ? (
              <div className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-border/70 p-3">
                <div className="space-y-1">
                  <div className="flex flex-wrap items-center gap-2">
                    <SmartphoneIcon className="size-4 text-primary" />
                    <span className="font-medium text-sm">
                      v{overview.effectiveActivePolicy.latestVersion}
                    </span>
                    <Badge>{t(`mobileApp.policies.${overview.effectiveActivePolicy.updatePolicy}`)}</Badge>
                    <Badge variant="outline">
                      {t('mobileApp.labels.minVersion')}: v
                      {overview.effectiveActivePolicy.minimumSupportedVersion}
                    </Badge>
                  </div>
                  <div className="text-muted-foreground">
                    {overview.effectiveActivePolicy.storeUrl}
                  </div>
                </div>
                {overview.effectiveActivePolicy.storeConfirmedByDisplayName && (
                  <span className="text-[11px] text-muted-foreground">
                    {t('mobileApp.labels.confirmedBy')}:{' '}
                    {overview.effectiveActivePolicy.storeConfirmedByDisplayName}
                  </span>
                )}
              </div>
            ) : (
              <div className="text-muted-foreground">
                {t('mobileApp.active.none')}
              </div>
            )}
          </div>
        </SettingsGroup>
      )}

      {canManage && (
        <SettingsGroup
          title={t('mobileApp.create.title')}
          description={t('mobileApp.create.description')}
        >
          <div className="space-y-4 p-5">
            <div className="grid gap-4 sm:grid-cols-3">
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="mob-latest">
                  {t('mobileApp.fields.latestVersion')}
                </label>
                <Input
                  id="mob-latest"
                  dir="ltr"
                  value={latestVersion}
                  onChange={(e) => setLatestVersion(e.target.value)}
                />
              </div>
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="mob-min">
                  {t('mobileApp.fields.minVersion')}
                </label>
                <Input
                  id="mob-min"
                  dir="ltr"
                  value={minVersion}
                  onChange={(e) => setMinVersion(e.target.value)}
                />
              </div>
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="mob-build">
                  {t('mobileApp.fields.buildNumber')}
                </label>
                <Input
                  id="mob-build"
                  dir="ltr"
                  type="number"
                  value={buildNumber}
                  onChange={(e) => setBuildNumber(e.target.value)}
                />
              </div>
            </div>

            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-1.5">
                <label className="text-xs font-medium">
                  {t('mobileApp.fields.updatePolicy')}
                </label>
                <Select
                  value={updatePolicy}
                  onValueChange={(v) => setUpdatePolicy(v as MobileUpdatePolicyType)}
                >
                  <SelectTrigger>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="Silent">{t('mobileApp.policies.Silent')}</SelectItem>
                    <SelectItem value="Optional">{t('mobileApp.policies.Optional')}</SelectItem>
                    <SelectItem value="Mandatory">{t('mobileApp.policies.Mandatory')}</SelectItem>
                  </SelectContent>
                </Select>
              </div>
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="mob-store-url">
                  {t('mobileApp.fields.storeUrl')}
                </label>
                <Input
                  id="mob-store-url"
                  dir="ltr"
                  value={storeUrl}
                  onChange={(e) => setStoreUrl(e.target.value)}
                />
              </div>
            </div>

            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="mob-notes-en">
                  {t('mobileApp.fields.releaseNotesEn')}
                </label>
                <Textarea
                  id="mob-notes-en"
                  dir="ltr"
                  rows={2}
                  value={notesEn}
                  onChange={(e) => setNotesEn(e.target.value)}
                />
              </div>
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="mob-notes-ar">
                  {t('mobileApp.fields.releaseNotesAr')}
                </label>
                <Textarea
                  id="mob-notes-ar"
                  dir="rtl"
                  rows={2}
                  value={notesAr}
                  onChange={(e) => setNotesAr(e.target.value)}
                />
              </div>
            </div>

            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="mob-msg-en">
                  {t('mobileApp.fields.updateMessageEn')}
                </label>
                <Input
                  id="mob-msg-en"
                  value={msgEn}
                  onChange={(e) => setMsgEn(e.target.value)}
                />
              </div>
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="mob-msg-ar">
                  {t('mobileApp.fields.updateMessageAr')}
                </label>
                <Input
                  id="mob-msg-ar"
                  dir="rtl"
                  value={msgAr}
                  onChange={(e) => setMsgAr(e.target.value)}
                />
              </div>
            </div>

            <label className="flex items-center gap-2 text-xs font-medium">
              <input
                type="checkbox"
                checked={storeConfirmed}
                onChange={(e) => setStoreConfirmed(e.target.checked)}
              />
              {t('mobileApp.fields.storeConfirmed')}
            </label>

            <div className="flex flex-wrap items-center gap-3">
              <Button
                type="button"
                size="sm"
                disabled={busy}
                onClick={() => void handleCreateDraft()}
              >
                {t('mobileApp.actions.createDraft')}
              </Button>
              <Input
                type="datetime-local"
                className="w-56"
                value={scheduledAt}
                disabled={!isLoaded}
                onChange={(e) => setScheduledAt(e.target.value)}
                aria-label={`${t('mobileApp.fields.scheduledAt')} (${activeTimeZone})`}
                title={`${t('mobileApp.fields.scheduledAt')} (${activeTimeZone})`}
              />
            </div>
          </div>
        </SettingsGroup>
      )}

      {overview && overview.history.length > 0 && (
        <SettingsGroup
          title={t('mobileApp.history.title')}
          description={t('mobileApp.history.description')}
        >
          <div className="divide-y divide-border/60">
            {overview.history.map((item) => (
              <div
                key={item.id}
                className="flex flex-col gap-2 px-5 py-3 text-xs sm:flex-row sm:items-center sm:justify-between"
              >
                <div className="space-y-0.5">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="font-medium">
                      v{item.latestVersion} (min v{item.minimumSupportedVersion})
                    </span>
                    <Badge variant="outline">{t(`mobileApp.statuses.${item.status}`)}</Badge>
                    <Badge variant="secondary">{t(`mobileApp.policies.${item.updatePolicy}`)}</Badge>
                  </div>
                  <p className="text-muted-foreground">
                    {formatPlatformDateTime(item.createdAtUtc, i18n.language)}
                  </p>
                </div>

                <div className="flex flex-wrap items-center gap-2">
                  {canActivate &&
                    (item.status === 'Draft' || item.status === 'Scheduled') && (
                      <Button
                        type="button"
                        size="sm"
                        disabled={busy}
                        onClick={() =>
                          void handleActivate(
                            item.id,
                            item.concurrencyStamp,
                            item.storeAvailabilityConfirmed,
                          )
                        }
                      >
                        <CheckCircle2Icon className="me-1.5 size-3.5" />
                        {t('mobileApp.actions.activate')}
                      </Button>
                    )}

                  {canSchedule &&
                    scheduledAt &&
                    (item.status === 'Draft' || item.status === 'Scheduled') && (
                      <Button
                        type="button"
                        size="sm"
                        variant="outline"
                        disabled={busy || !isLoaded}
                        onClick={() =>
                          void handleSchedule(
                            item.id,
                            item.concurrencyStamp,
                            item.storeAvailabilityConfirmed,
                          )
                        }
                      >
                        <CalendarClockIcon className="me-1.5 size-3.5" />
                        {t('mobileApp.actions.schedule')}
                      </Button>
                    )}

                  {canSchedule &&
                    (item.status === 'Draft' || item.status === 'Scheduled') && (
                      <Button
                        type="button"
                        size="sm"
                        variant="destructive"
                        disabled={busy}
                        onClick={() =>
                          void handleCancel(item.id, item.concurrencyStamp)
                        }
                      >
                        <XCircleIcon className="me-1.5 size-3.5" />
                        {t('mobileApp.actions.cancel')}
                      </Button>
                    )}
                </div>
              </div>
            ))}
          </div>
        </SettingsGroup>
      )}
    </div>
  )
}
