import { useEffect, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import {
  CalendarClockIcon,
  EyeIcon,
  InfoIcon,
  MegaphoneIcon,
  PlusIcon,
  SendIcon,
  UsersIcon,
  XCircleIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import {
  fromLocalDateTimeInput,
  getSettingsErrorMessage,
  toLocalDateTimeInput,
} from '../utils/platform-settings-config'
import { SettingsGroup } from '#/components/settings'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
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
  usePlatformAnnouncementDetail,
  usePlatformAnnouncements,
} from '../hooks/use-platform-settings'
import { usePublicLocalization } from '../hooks/use-public-localization'
import { PlatformTimeZoneGuardNotice } from './PlatformTimeZoneGuardNotice'
import type { AnnouncementAudienceType } from '../types/platform-settings.types'

interface AnnouncementsWorkspaceProps {
  canManage: boolean
  canPublish: boolean
  canSchedule: boolean
}

const AUDIENCES: AnnouncementAudienceType[] = [
  'AllUsers',
  'Customers',
  'Companies',
  'SpecificCompanies',
  'PlanSubscribers',
  'PlatformEmployees',
]

export function AnnouncementsWorkspace({
  canManage,
  canPublish,
  canSchedule,
}: AnnouncementsWorkspaceProps) {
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
  const listQuery = usePlatformAnnouncements(true)

  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [editingNew, setEditingNew] = useState(false)
  const detailQuery = usePlatformAnnouncementDetail(selectedId)

  const [titleEn, setTitleEn] = useState('')
  const [titleAr, setTitleAr] = useState('')
  const [contentEn, setContentEn] = useState('')
  const [contentAr, setContentAr] = useState('')
  const [audience, setAudience] = useState<AnnouncementAudienceType>('AllUsers')
  const [companyIdsRaw, setCompanyIdsRaw] = useState('')
  const [planIdsRaw, setPlanIdsRaw] = useState('')
  const [sendInApp, setSendInApp] = useState(true)
  const [sendEmail, setSendEmail] = useState(false)
  const [scheduledAt, setScheduledAt] = useState('')
  const [expiresAt, setExpiresAt] = useState('')
  const [estimateCount, setEstimateCount] = useState<number | null>(null)
  const [previewLang, setPreviewLang] = useState<'en' | 'ar' | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    const detail = detailQuery.data
    if (!detail) return
    if (!isLoaded) {
      setScheduledAt('')
      setExpiresAt('')
      return
    }
    setScheduledAt(toLocalDateTimeInput(detail.scheduledAtUtc, activeTimeZone))
    setExpiresAt(toLocalDateTimeInput(detail.expiresAtUtc, activeTimeZone))
  }, [detailQuery.data, activeTimeZone, isLoaded])

  const loadIntoForm = async (id: string) => {
    setSelectedId(id)
    setEditingNew(false)
    setEstimateCount(null)
    const detail = await platformSettingsApi.getAnnouncementById(id)
    setTitleEn(detail.titleEn)
    setTitleAr(detail.titleAr)
    setContentEn(detail.contentEn)
    setContentAr(detail.contentAr)
    setAudience(detail.targetAudience)
    setCompanyIdsRaw(detail.targetCompanyIds.join(', '))
    setPlanIdsRaw(detail.targetPlanIds.join(', '))
    setSendInApp(detail.sendInApp)
    setSendEmail(detail.sendEmail)
    if (!isLoaded) {
      setScheduledAt('')
      setExpiresAt('')
    } else {
      setScheduledAt(toLocalDateTimeInput(detail.scheduledAtUtc, activeTimeZone))
      setExpiresAt(toLocalDateTimeInput(detail.expiresAtUtc, activeTimeZone))
    }
  }

  const startNewDraft = () => {
    setSelectedId(null)
    setEditingNew(true)
    setTitleEn('')
    setTitleAr('')
    setContentEn('')
    setContentAr('')
    setAudience('AllUsers')
    setCompanyIdsRaw('')
    setPlanIdsRaw('')
    setSendInApp(true)
    setSendEmail(false)
    setScheduledAt('')
    setExpiresAt('')
    setEstimateCount(null)
    setPreviewLang(null)
  }

  const parseCompanyIds = () =>
    companyIdsRaw
      .split(',')
      .map((s) => s.trim())
      .filter(Boolean)

  const parsePlanIds = () =>
    planIdsRaw
      .split(',')
      .map((s) => Number(s.trim()))
      .filter((n) => Number.isInteger(n) && n > 0)

  const refreshAll = async () => {
    await queryClient.invalidateQueries({ queryKey: platformSettingsKeys.all })
  }

  const handleEstimate = async () => {
    setBusy(true)
    try {
      const res = await platformSettingsApi.estimateAnnouncementAudience({
        targetAudience: audience,
        targetCompanyIds: audience === 'SpecificCompanies' ? parseCompanyIds() : undefined,
        targetPlanIds: audience === 'PlanSubscribers' ? parsePlanIds() : undefined,
      })
      setEstimateCount(res.estimatedCount)
    } catch {
      toast.add({ title: t('messages.saveError'), type: 'error' })
    } finally {
      setBusy(false)
    }
  }

  const handleSaveDraft = async () => {
    if (!isLoaded) return
    setBusy(true)
    try {
      const parsedExpiresAt = expiresAt
        ? fromLocalDateTimeInput(expiresAt, activeTimeZone)
        : null
      if (expiresAt && !parsedExpiresAt) {
        toast.add({
          title: t('messages.invalidPlatformDateTime', {
            timeZone: activeTimeZone,
          }),
          type: 'error',
        })
        return
      }
      const payload = {
        titleEn,
        titleAr,
        contentEn,
        contentAr,
        targetAudience: audience,
        targetCompanyIds: audience === 'SpecificCompanies' ? parseCompanyIds() : undefined,
        targetPlanIds: audience === 'PlanSubscribers' ? parsePlanIds() : undefined,
        sendInApp,
        sendEmail,
        expiresAtUtc: parsedExpiresAt,
      }
      if (selectedId && detailQuery.data) {
        await platformSettingsApi.updateAnnouncementDraft(selectedId, {
          ...payload,
          expectedConcurrencyStamp: detailQuery.data.concurrencyStamp,
        })
      } else {
        const created = await platformSettingsApi.createAnnouncementDraft(payload)
        setSelectedId(created.id)
        setEditingNew(false)
      }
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

  const handlePublishNow = async () => {
    if (!selectedId || !detailQuery.data) return
    setBusy(true)
    try {
      await platformSettingsApi.publishAnnouncement(
        selectedId,
        detailQuery.data.concurrencyStamp,
      )
      await refreshAll()
      toast.add({ title: t('announcements.messages.published'), type: 'success' })
    } catch (err) {
      toast.add({
        title: getSettingsErrorMessage(err, t('messages.saveError')),
        type: 'error',
      })
    } finally {
      setBusy(false)
    }
  }

  const handleSchedule = async () => {
    if (!selectedId || !detailQuery.data || !scheduledAt || !isLoaded) return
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
      await platformSettingsApi.scheduleAnnouncement(selectedId, {
        scheduledAtUtc: parsedScheduledAt,
        expectedConcurrencyStamp: detailQuery.data.concurrencyStamp,
      })
      await refreshAll()
      toast.add({ title: t('announcements.messages.scheduled'), type: 'success' })
    } catch (err) {
      toast.add({
        title: getSettingsErrorMessage(err, t('messages.saveError')),
        type: 'error',
      })
    } finally {
      setBusy(false)
    }
  }

  const handleCancel = async () => {
    if (!selectedId || !detailQuery.data) return
    setBusy(true)
    try {
      await platformSettingsApi.cancelAnnouncement(
        selectedId,
        detailQuery.data.concurrencyStamp,
      )
      await refreshAll()
      toast.add({ title: t('announcements.messages.canceled'), type: 'success' })
    } catch {
      toast.add({ title: t('messages.saveError'), type: 'error' })
    } finally {
      setBusy(false)
    }
  }

  const items = listQuery.data?.items ?? []
  const activeDetail = detailQuery.data
  const showEditor = editingNew || Boolean(selectedId)

  return (
    <div className="space-y-5">
      <PlatformTimeZoneGuardNotice
        isError={isLocalizationError}
        isLoaded={isLoaded}
        isRetrying={isLocalizationFetching}
        onRetry={() => void refetchLocalization()}
      />
      <SettingsGroup
        title={t('announcements.list.title')}
        description={t('announcements.list.description')}
      >
        <div className="space-y-3 p-4">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div className="flex items-center gap-2 text-xs text-muted-foreground">
              <InfoIcon className="size-4 shrink-0 text-amber-600" />
              <span>{t('announcements.iisNotice')}</span>
            </div>
            {canManage && (
              <Button type="button" size="sm" onClick={startNewDraft}>
                <PlusIcon className="me-1.5 size-3.5" />
                {t('announcements.actions.newDraft')}
              </Button>
            )}
          </div>

          <div className="divide-y divide-border/60 rounded-lg border border-border/70">
            {items.length === 0 ? (
              <div className="p-6 text-center text-xs text-muted-foreground">
                {t('announcements.list.empty')}
              </div>
            ) : (
              items.map((item) => (
                <button
                  key={item.id}
                  type="button"
                  onClick={() => void loadIntoForm(item.id)}
                  className="flex w-full flex-col gap-2 px-4 py-3 text-start transition-colors hover:bg-muted/40 sm:flex-row sm:items-center sm:justify-between"
                >
                  <div className="min-w-0 space-y-0.5">
                    <div className="flex flex-wrap items-center gap-2">
                      <MegaphoneIcon className="size-3.5 text-primary" />
                      <span className="text-sm font-medium">
                        {i18n.language.startsWith('ar') ? item.titleAr : item.titleEn}
                      </span>
                      <Badge variant="outline" className="text-[10px]">
                        {t(`announcements.status.${item.status}`, { defaultValue: item.status })}
                      </Badge>
                    </div>
                    <p className="text-xs text-muted-foreground">
                      {t(`announcements.audience.${item.targetAudience}`, {
                        defaultValue: item.targetAudience,
                      })}{' '}
                      · {t('announcements.labels.estimate')}: {item.estimatedRecipientCount}
                      {item.status === 'Published' &&
                        ` · ${t('announcements.labels.deliveredInApp')}: ${item.inAppDeliveredCount}`}
                    </p>
                  </div>
                  <span className="text-[11px] text-muted-foreground shrink-0">
                    {formatPlatformDateTime(item.updatedAtUtc, i18n.language)}
                  </span>
                </button>
              ))
            )}
          </div>
        </div>
      </SettingsGroup>

      {showEditor && (
        <SettingsGroup
          title={
            editingNew
              ? t('announcements.editor.newTitle')
              : t('announcements.editor.editTitle')
          }
          description={t('announcements.editor.description')}
        >
          <div className="space-y-4 p-5">
            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="ann-title-en">
                  {t('announcements.fields.titleEn')}
                </label>
                <Input
                  id="ann-title-en"
                  value={titleEn}
                  onChange={(e) => setTitleEn(e.target.value)}
                  disabled={!canManage}
                />
              </div>
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="ann-title-ar">
                  {t('announcements.fields.titleAr')}
                </label>
                <Input
                  id="ann-title-ar"
                  dir="rtl"
                  value={titleAr}
                  onChange={(e) => setTitleAr(e.target.value)}
                  disabled={!canManage}
                />
              </div>
            </div>

            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="ann-content-en">
                  {t('announcements.fields.contentEn')}
                </label>
                <Textarea
                  id="ann-content-en"
                  rows={4}
                  value={contentEn}
                  onChange={(e) => setContentEn(e.target.value)}
                  disabled={!canManage}
                />
              </div>
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="ann-content-ar">
                  {t('announcements.fields.contentAr')}
                </label>
                <Textarea
                  id="ann-content-ar"
                  dir="rtl"
                  rows={4}
                  value={contentAr}
                  onChange={(e) => setContentAr(e.target.value)}
                  disabled={!canManage}
                />
              </div>
            </div>

            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-1.5">
                <label className="text-xs font-medium">
                  {t('announcements.fields.audience')}
                </label>
                <Select
                  value={audience}
                  onValueChange={(v) => setAudience(v as AnnouncementAudienceType)}
                  disabled={!canManage}
                >
                  <SelectTrigger>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {AUDIENCES.map((a) => (
                      <SelectItem key={a} value={a}>
                        {t(`announcements.audience.${a}`, { defaultValue: a })}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>

              <div className="flex flex-wrap items-end gap-3">
                <label className="flex items-center gap-2 text-xs">
                  <input
                    type="checkbox"
                    checked={sendInApp}
                    onChange={(e) => setSendInApp(e.target.checked)}
                    disabled={!canManage}
                  />
                  {t('announcements.channels.inApp')}
                </label>
                <label className="flex items-center gap-2 text-xs">
                  <input
                    type="checkbox"
                    checked={sendEmail}
                    onChange={(e) => setSendEmail(e.target.checked)}
                    disabled={!canManage}
                  />
                  {t('announcements.channels.email')}
                </label>
                <Button
                  type="button"
                  size="sm"
                  variant="outline"
                  disabled={busy}
                  onClick={() => void handleEstimate()}
                >
                  <UsersIcon className="me-1.5 size-3.5" />
                  {t('announcements.actions.estimate')}
                </Button>
                {estimateCount !== null && (
                  <Badge variant="secondary">
                    {t('announcements.labels.estimate')}: {estimateCount}
                  </Badge>
                )}
              </div>
            </div>

            {audience === 'SpecificCompanies' && (
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="ann-company-ids">
                  {t('announcements.fields.companyIds')}
                </label>
                <Input
                  id="ann-company-ids"
                  value={companyIdsRaw}
                  onChange={(e) => setCompanyIdsRaw(e.target.value)}
                  placeholder="guid-1, guid-2"
                />
              </div>
            )}

            {audience === 'PlanSubscribers' && (
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="ann-plan-ids">
                  {t('announcements.fields.planIds')}
                </label>
                <Input
                  id="ann-plan-ids"
                  value={planIdsRaw}
                  onChange={(e) => setPlanIdsRaw(e.target.value)}
                  placeholder="1, 2"
                />
              </div>
            )}

            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="ann-schedule">
                  {t('announcements.fields.scheduledAt')} ({activeTimeZone})
                </label>
                <Input
                  id="ann-schedule"
                  type="datetime-local"
                  value={scheduledAt}
                  disabled={!isLoaded}
                  onChange={(e) => setScheduledAt(e.target.value)}
                />
              </div>
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="ann-expires">
                  {t('announcements.fields.expiresAt')} ({activeTimeZone})
                </label>
                <Input
                  id="ann-expires"
                  type="datetime-local"
                  value={expiresAt}
                  disabled={!isLoaded}
                  onChange={(e) => setExpiresAt(e.target.value)}
                />
              </div>
            </div>

            {previewLang && (
              <div
                dir={previewLang === 'ar' ? 'rtl' : 'ltr'}
                className="rounded-lg border border-border bg-muted/30 p-4 text-xs"
              >
                <p className="font-semibold text-sm">
                  {previewLang === 'ar' ? titleAr : titleEn}
                </p>
                <p className="mt-1 whitespace-pre-wrap text-muted-foreground">
                  {previewLang === 'ar' ? contentAr : contentEn}
                </p>
              </div>
            )}

            <div className="flex flex-wrap items-center gap-2 pt-2">
              {canManage &&
                (!activeDetail ||
                  activeDetail.status === 'Draft' ||
                  activeDetail.status === 'Scheduled') && (
                  <Button
                    type="button"
                    size="sm"
                    disabled={busy || !isLoaded}
                    onClick={() => void handleSaveDraft()}
                  >
                    {t('announcements.actions.saveDraft')}
                  </Button>
                )}

              <Button
                type="button"
                size="sm"
                variant="outline"
                onClick={() => setPreviewLang((p) => (p === 'en' ? 'ar' : p === 'ar' ? null : 'en'))}
              >
                <EyeIcon className="me-1.5 size-3.5" />
                {t('announcements.actions.preview')}
              </Button>

              {canPublish &&
                selectedId &&
                activeDetail &&
                (activeDetail.status === 'Draft' || activeDetail.status === 'Scheduled') && (
                  <Button
                    type="button"
                    size="sm"
                    variant="default"
                    disabled={busy}
                    onClick={() => void handlePublishNow()}
                  >
                    <SendIcon className="me-1.5 size-3.5" />
                    {t('announcements.actions.publishNow')}
                  </Button>
                )}

              {canSchedule &&
                selectedId &&
                activeDetail &&
                scheduledAt &&
                (activeDetail.status === 'Draft' || activeDetail.status === 'Scheduled') && (
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    disabled={busy || !isLoaded}
                    onClick={() => void handleSchedule()}
                  >
                    <CalendarClockIcon className="me-1.5 size-3.5" />
                    {t('announcements.actions.schedule')}
                  </Button>
                )}

              {canSchedule &&
                selectedId &&
                activeDetail &&
                activeDetail.status !== 'Canceled' && (
                  <Button
                    type="button"
                    size="sm"
                    variant="destructive"
                    disabled={busy}
                    onClick={() => void handleCancel()}
                  >
                    <XCircleIcon className="me-1.5 size-3.5" />
                    {t('announcements.actions.cancel')}
                  </Button>
                )}
            </div>
          </div>
        </SettingsGroup>
      )}
    </div>
  )
}
