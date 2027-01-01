import * as React from 'react'
import { isAxiosError } from 'axios'
import {
  Archive,
  Bell,
  Clock,
  EyeOff,
  FileText,
  Film,
  Gauge,
  GitBranch,
  Image,
  KeyRound,
  Mail,
  MessageSquareWarning,
  Music,
  Paperclip,
  Plus,
  ShieldAlert,
  ShieldCheck,
  SlidersHorizontal,
  Star,
  Timer,
  Trash2,
  Type,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { getOrderedWeekDays } from '#/lib/platform-format'
import {
  SettingsGroup,
  SettingsPageHeader,
  SettingsRow,
  SettingsSaveBar,
  SettingsUnitInput,
} from '#/components/settings'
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
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '#/components/ui/table'
import { toast } from '#/components/ui/toast'
import { useUpdateSupportSettings } from '../../hooks/use-support'
import type { SupportSettingsDto } from '../../types/support-types'
import {
  COMMON_TIMEZONES,
  DAY_KEYS,
  PRIORITY_ORDER,
  parseHolidaysJson,
  parseSlaTargetsJson,
  parseWorkingHoursJson,
  pickSectionSettingsFields
  
  
  
  
} from './support-settings-config'
import type {DayKey, SlaTargetsMap, SupportSettingsSectionId, WeeklyWorkingHours} from './support-settings-config';

export interface SupportSettingsFormsHandle {
  save: () => Promise<void>
  discard: () => void
}

export interface SupportSettingsFooterState {
  isDirty: boolean
  isSaving: boolean
  hasValidationError: boolean
}

interface SupportSettingsFormsProps {
  sectionId: SupportSettingsSectionId
  settings: SupportSettingsDto
  canEdit: boolean
  onDirtyChange: (sectionId: SupportSettingsSectionId, dirty: boolean) => void
  onConflictRefetch: () => Promise<unknown>
  formRef?: React.Ref<SupportSettingsFormsHandle>
  onFooterStateChange?: (state: SupportSettingsFooterState | null) => void
  showInlineSaveBar?: boolean
}

function getSectionMeta(sectionId: SupportSettingsSectionId): {
  titleKey: string
  descKey: string
  icon: React.ComponentType<{ className?: string }>
} {
  switch (sectionId) {
    case 'general':
      return {
        titleKey: 'settings.sections.general',
        descKey: 'settings.sections.generalDesc',
        icon: SlidersHorizontal,
      }
    case 'sla':
      return {
        titleKey: 'settings.sections.sla',
        descKey: 'settings.sections.slaDesc',
        icon: ShieldCheck,
      }
    case 'working-hours':
      return {
        titleKey: 'settings.sections.working-hours',
        descKey: 'settings.sections.workingHoursDesc',
        icon: Clock,
      }
    case 'assignment':
      return {
        titleKey: 'settings.sections.assignment',
        descKey: 'settings.sections.assignmentDesc',
        icon: GitBranch,
      }
    case 'notifications':
      return {
        titleKey: 'settings.sections.notifications',
        descKey: 'settings.sections.notificationsDesc',
        icon: Bell,
      }
    case 'attachments':
      return {
        titleKey: 'settings.sections.attachments',
        descKey: 'settings.sections.attachmentsDesc',
        icon: Paperclip,
      }
    case 'temp-access':
      return {
        titleKey: 'settings.sections.temp-access',
        descKey: 'settings.sections.tempAccessDesc',
        icon: KeyRound,
      }
    case 'feedback':
      return {
        titleKey: 'settings.sections.feedback',
        descKey: 'settings.sections.feedbackDesc',
        icon: Star,
      }
    case 'abuse':
      return {
        titleKey: 'settings.sections.abuse',
        descKey: 'settings.sections.abuseDesc',
        icon: ShieldAlert,
      }
    default:
      return {
        titleKey: `settings.sections.${sectionId}`,
        descKey: `settings.sections.${sectionId}Desc`,
        icon: SlidersHorizontal,
      }
  }
}

export function SupportSettingsForms({
  sectionId,
  settings,
  canEdit,
  onDirtyChange,
  onConflictRefetch,
  formRef,
  onFooterStateChange,
  showInlineSaveBar = true,
}: SupportSettingsFormsProps) {
  const { t } = useTranslation('support')
  const updateSettings = useUpdateSupportSettings()

  const [draft, setDraft] = React.useState<SupportSettingsDto>(settings)
  const [weeklyHours, setWeeklyHours] = React.useState<WeeklyWorkingHours>(() =>
    parseWorkingHoursJson(settings.workingHoursJson),
  )
  const [holidays, setHolidays] = React.useState<string[]>(() =>
    parseHolidaysJson(settings.holidaysJson),
  )
  const [newHoliday, setNewHoliday] = React.useState('')
  const [slaTargets, setSlaTargets] = React.useState<SlaTargetsMap>(() =>
    parseSlaTargetsJson(settings.slaTargetsJson),
  )

  const syncFromSettings = React.useCallback((source: SupportSettingsDto) => {
    setDraft(source)
    setWeeklyHours(parseWorkingHoursJson(source.workingHoursJson))
    setHolidays(parseHolidaysJson(source.holidaysJson))
    setSlaTargets(parseSlaTargetsJson(source.slaTargetsJson))
    setNewHoliday('')
  }, [])

  React.useEffect(() => {
    syncFromSettings(settings)
  }, [settings, sectionId, syncFromSettings])

  const normalizedDraft = React.useMemo<SupportSettingsDto>(() => {
    return {
      ...draft,
      workingHoursJson: JSON.stringify(weeklyHours),
      holidaysJson: JSON.stringify(holidays),
      slaTargetsJson: JSON.stringify(slaTargets),
    }
  }, [draft, weeklyHours, holidays, slaTargets])

  const isDirty = React.useMemo(() => {
    const baseSlice = pickSectionSettingsFields(sectionId, settings, settings)
    const draftSlice = pickSectionSettingsFields(
      sectionId,
      settings,
      normalizedDraft,
    )
    if (sectionId === 'working-hours') {
      return (
        draftSlice.timezoneId.trim() !== baseSlice.timezoneId.trim() ||
        JSON.stringify(weeklyHours) !==
          JSON.stringify(parseWorkingHoursJson(baseSlice.workingHoursJson)) ||
        JSON.stringify(holidays) !==
          JSON.stringify(parseHolidaysJson(baseSlice.holidaysJson))
      )
    }
    if (sectionId === 'sla') {
      return (
        draftSlice.slaWarningThresholdPercent !==
          baseSlice.slaWarningThresholdPercent ||
        JSON.stringify(slaTargets) !==
          JSON.stringify(parseSlaTargetsJson(baseSlice.slaTargetsJson))
      )
    }
    return JSON.stringify(draftSlice) !== JSON.stringify(baseSlice)
  }, [sectionId, settings, normalizedDraft, weeklyHours, holidays, slaTargets])

  React.useEffect(() => {
    onDirtyChange(sectionId, isDirty)
  }, [sectionId, isDirty, onDirtyChange])

  const errors = React.useMemo(() => {
    const map: Record<string, string> = {}
    const checkRange = (key: string, val: number, min: number, max: number) => {
      if (!Number.isFinite(val) || val < min || val > max) {
        map[key] = t('settings.validation.range', { min, max })
      }
    }

    if (sectionId === 'general') {
      checkRange('autoCloseResolvedHours', draft.autoCloseResolvedHours, 1, 720)
      checkRange('archiveAfterClosedDays', draft.archiveAfterClosedDays, 1, 3650)
      checkRange(
        'attachmentRetentionDays',
        draft.attachmentRetentionDays,
        7,
        3650,
      )
    } else if (sectionId === 'sla') {
      checkRange(
        'slaWarningThresholdPercent',
        draft.slaWarningThresholdPercent,
        50,
        99,
      )
      for (const p of PRIORITY_ORDER) {
        checkRange(
          `sla_${p}_first`,
          slaTargets[p].firstResponseMinutes,
          1,
          43200,
        )
        checkRange(
          `sla_${p}_res`,
          slaTargets[p].resolutionMinutes,
          1,
          129600,
        )
      }
    } else if (sectionId === 'working-hours') {
      if (!draft.timezoneId.trim()) {
        map.timezoneId = t('settings.validation.required')
      }
      for (const day of DAY_KEYS) {
        const row = weeklyHours[day]
        if (row.isWorkingDay && row.start >= row.end) {
          map[`day_${day}`] = t('settings.validation.invalidTimeRange')
        }
      }
    } else if (sectionId === 'attachments') {
      checkRange('maxImageMb', draft.maxImageMb, 1, 50)
      checkRange('maxDocumentMb', draft.maxDocumentMb, 1, 100)
      checkRange('maxVideoMb', draft.maxVideoMb, 1, 200)
      checkRange('maxAudioMb', draft.maxAudioMb, 1, 50)
      checkRange(
        'maxAttachmentsPerMessage',
        draft.maxAttachmentsPerMessage,
        1,
        10,
      )
    } else if (sectionId === 'temp-access') {
      checkRange('maxTempAccessHours', draft.maxTempAccessHours, 1, 24)
    } else if (sectionId === 'feedback') {
      checkRange('csatWindowDays', draft.csatWindowDays, 1, 90)
    } else if (sectionId === 'abuse') {
      checkRange('maxNewTicketsPerDay', draft.maxNewTicketsPerDay, 1, 100)
      checkRange(
        'maxSimultaneousActiveTickets',
        draft.maxSimultaneousActiveTickets,
        1,
        50,
      )
      checkRange('maxMessagesPerMinute', draft.maxMessagesPerMinute, 1, 300)
      checkRange('maxMessageLength', draft.maxMessageLength, 100, 20000)
      checkRange('maxSubjectLength', draft.maxSubjectLength, 20, 500)
    }

    return map
  }, [sectionId, draft, slaTargets, weeklyHours, t])

  const hasValidationError = Object.keys(errors).length > 0

  const handleSave = async () => {
    if (!canEdit || hasValidationError || !isDirty) return
    const payload = pickSectionSettingsFields(
      sectionId,
      settings,
      normalizedDraft,
    )
    try {
      await updateSettings.mutateAsync({
        ...payload,
        expectedConcurrencyStamp: settings.concurrencyStamp,
      })
      onDirtyChange(sectionId, false)
      toast.add({ title: t('messages.settingsSaved'), type: 'success' })
    } catch (error) {
      if (isAxiosError(error) && error.response?.status === 409) {
        toast.add({ title: t('settings.common.conflictError'), type: 'error' })
        await onConflictRefetch()
        return
      }
      toast.add({
        title: t('common:errorOccurred', {
          defaultValue: 'Failed to save settings.',
        }),
        type: 'error',
      })
    }
  }

  const handleDiscard = React.useCallback(() => {
    syncFromSettings(settings)
    onDirtyChange(sectionId, false)
  }, [onDirtyChange, sectionId, settings, syncFromSettings])

  React.useImperativeHandle(formRef, () => ({
    save: handleSave,
    discard: handleDiscard,
  }))

  React.useEffect(() => {
    onFooterStateChange?.({
      isDirty,
      isSaving: updateSettings.isPending,
      hasValidationError,
    })
  }, [
    hasValidationError,
    isDirty,
    onFooterStateChange,
    updateSettings.isPending,
  ])

  React.useEffect(() => {
    return () => {
      onFooterStateChange?.(null)
    }
  }, [onFooterStateChange])

  const setNum = (key: keyof SupportSettingsDto, value: string) => {
    const parsed = value === '' ? Number.NaN : Number(value)
    setDraft((prev) => ({
      ...prev,
      [key]: Number.isFinite(parsed) ? Math.trunc(parsed) : 0,
    }))
  }

  const updateDay = (day: DayKey, patch: Partial<WeeklyWorkingHours[DayKey]>) => {
    setWeeklyHours((prev) => ({
      ...prev,
      [day]: { ...prev[day], ...patch },
    }))
  }

  const addHoliday = () => {
    const trimmed = newHoliday.trim()
    if (!trimmed) return
    if (!holidays.includes(trimmed)) {
      setHolidays((prev) => [...prev, trimmed].sort())
    }
    setNewHoliday('')
  }

  const removeHoliday = (dateStr: string) => {
    setHolidays((prev) => prev.filter((item) => item !== dateStr))
  }

  const meta = getSectionMeta(sectionId)

  return (
    <div className="space-y-5">
      <SettingsPageHeader
        title={t(meta.titleKey)}
        description={t(meta.descKey)}
        icon={meta.icon}
      />

      {sectionId === 'general' ? (
        <SettingsGroup title={t('settings.groupTitles.lifecycle')}>
          <SettingsRow
            icon={Timer}
            htmlFor="autoCloseResolvedHours"
            title={t('settings.fields.autoCloseResolvedHours')}
            description={t('settings.fields.autoCloseResolvedHoursDesc')}
            error={errors.autoCloseResolvedHours}
            required
          >
            <SettingsUnitInput
              id="autoCloseResolvedHours"
              min={1}
              max={720}
              disabled={!canEdit}
              invalid={Boolean(errors.autoCloseResolvedHours)}
              value={draft.autoCloseResolvedHours}
              unit={t('settings.units.hours')}
              onChange={(val) => setNum('autoCloseResolvedHours', val)}
            />
          </SettingsRow>

          <SettingsRow
            icon={Archive}
            htmlFor="archiveAfterClosedDays"
            title={t('settings.fields.archiveAfterClosedDays')}
            description={t('settings.fields.archiveAfterClosedDaysDesc')}
            error={errors.archiveAfterClosedDays}
            required
          >
            <SettingsUnitInput
              id="archiveAfterClosedDays"
              min={1}
              max={3650}
              disabled={!canEdit}
              invalid={Boolean(errors.archiveAfterClosedDays)}
              value={draft.archiveAfterClosedDays}
              unit={t('settings.units.days')}
              onChange={(val) => setNum('archiveAfterClosedDays', val)}
            />
          </SettingsRow>

          <SettingsRow
            icon={Paperclip}
            htmlFor="attachmentRetentionDays"
            title={t('settings.fields.attachmentRetentionDays')}
            description={t('settings.fields.attachmentRetentionDaysDesc')}
            error={errors.attachmentRetentionDays}
            required
          >
            <SettingsUnitInput
              id="attachmentRetentionDays"
              min={7}
              max={3650}
              disabled={!canEdit}
              invalid={Boolean(errors.attachmentRetentionDays)}
              value={draft.attachmentRetentionDays}
              unit={t('settings.units.days')}
              onChange={(val) => setNum('attachmentRetentionDays', val)}
            />
          </SettingsRow>
        </SettingsGroup>
      ) : null}

      {sectionId === 'sla' ? (
        <div className="space-y-5">
          <SettingsGroup title={t('settings.groupTitles.slaThreshold')}>
            <SettingsRow
              icon={Gauge}
              htmlFor="slaWarningThresholdPercent"
              title={t('settings.fields.slaWarningThresholdPercent')}
              description={t('settings.fields.slaWarningThresholdPercentDesc')}
              error={errors.slaWarningThresholdPercent}
              required
            >
              <SettingsUnitInput
                id="slaWarningThresholdPercent"
                min={50}
                max={99}
                disabled={!canEdit}
                invalid={Boolean(errors.slaWarningThresholdPercent)}
                value={draft.slaWarningThresholdPercent}
                unit={t('settings.units.percent')}
                onChange={(val) => setNum('slaWarningThresholdPercent', val)}
              />
            </SettingsRow>
          </SettingsGroup>

          <SettingsGroup title={t('settings.groupTitles.slaTargets')} divided={false}>
            <div className="overflow-x-auto">
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead className="px-5">
                      {t('settings.fields.priorityCol')}
                    </TableHead>
                    <TableHead>
                      {t('settings.fields.firstResponseMinutes')}
                    </TableHead>
                    <TableHead>
                      {t('settings.fields.resolutionMinutes')}
                    </TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {PRIORITY_ORDER.map((priority) => (
                    <TableRow key={priority}>
                      <TableCell className="px-5 font-medium">
                        <Badge variant="outline">
                          {t(`priority.${priority}`)}
                        </Badge>
                      </TableCell>
                      <TableCell>
                        <div className="space-y-1">
                          <SettingsUnitInput
                            ariaLabel={`${t(`priority.${priority}`)} ${t('settings.fields.firstResponseMinutes')}`}
                            min={1}
                            max={43200}
                            disabled={!canEdit}
                            invalid={Boolean(errors[`sla_${priority}_first`])}
                            value={slaTargets[priority].firstResponseMinutes}
                            unit={t('settings.units.minutes')}
                            onChange={(val) => {
                              const nextVal = Number(val) || 0
                              setSlaTargets((prev) => ({
                                ...prev,
                                [priority]: {
                                  ...prev[priority],
                                  firstResponseMinutes: Math.trunc(nextVal),
                                },
                              }))
                            }}
                          />
                          {errors[`sla_${priority}_first`] ? (
                            <p className="text-xs text-destructive">
                              {errors[`sla_${priority}_first`]}
                            </p>
                          ) : null}
                        </div>
                      </TableCell>
                      <TableCell>
                        <div className="space-y-1">
                          <SettingsUnitInput
                            ariaLabel={`${t(`priority.${priority}`)} ${t('settings.fields.resolutionMinutes')}`}
                            min={1}
                            max={129600}
                            disabled={!canEdit}
                            invalid={Boolean(errors[`sla_${priority}_res`])}
                            value={slaTargets[priority].resolutionMinutes}
                            unit={t('settings.units.minutes')}
                            onChange={(val) => {
                              const nextVal = Number(val) || 0
                              setSlaTargets((prev) => ({
                                ...prev,
                                [priority]: {
                                  ...prev[priority],
                                  resolutionMinutes: Math.trunc(nextVal),
                                },
                              }))
                            }}
                          />
                          {errors[`sla_${priority}_res`] ? (
                            <p className="text-xs text-destructive">
                              {errors[`sla_${priority}_res`]}
                            </p>
                          ) : null}
                        </div>
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </div>
          </SettingsGroup>
        </div>
      ) : null}

      {sectionId === 'working-hours' ? (
        <div className="space-y-5">
          <SettingsGroup title={t('settings.groupTitles.timezone')}>
            <SettingsRow
              icon={Clock}
              htmlFor="timezoneId"
              title={t('settings.fields.timezoneId')}
              description={t('settings.fields.timezoneIdDesc')}
              error={errors.timezoneId}
              required
            >
              <Select
                disabled={!canEdit}
                value={draft.timezoneId}
                onValueChange={(value) => {
                  if (value) {
                    setDraft((prev) => ({ ...prev, timezoneId: value }))
                  }
                }}
              >
                <SelectTrigger id="timezoneId" className="h-10.5 w-56">
                  <SelectValue>{draft.timezoneId}</SelectValue>
                </SelectTrigger>
                <SelectContent>
                  {Array.from(
                    new Set([draft.timezoneId, ...COMMON_TIMEZONES].filter(Boolean)),
                  ).map((tz) => (
                    <SelectItem key={tz} value={tz}>
                      {tz}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </SettingsRow>

            <div className="px-5 py-4 space-y-3">
              <div>
                <div className="text-[15px] font-medium text-foreground">
                  {t('settings.fields.holidays')}
                </div>
                <p className="text-[13px] text-foreground/70">
                  {t('settings.fields.holidaysDesc')}
                </p>
              </div>

              {canEdit ? (
                <div className="flex flex-wrap items-center gap-2">
                  <Input
                    type="date"
                    className="h-10 w-44"
                    value={newHoliday}
                    onChange={(e) => setNewHoliday(e.target.value)}
                  />
                  <Button
                    type="button"
                    variant="outline"
                    size="default"
                    disabled={!newHoliday}
                    onClick={addHoliday}
                  >
                    <Plus className="size-4" />
                    {t('settings.fields.addHoliday')}
                  </Button>
                </div>
              ) : null}

              {holidays.length === 0 ? (
                <p className="text-xs text-muted-foreground">
                  {t('settings.fields.noHolidays')}
                </p>
              ) : (
                <div className="flex flex-wrap gap-2">
                  {holidays.map((dateStr) => (
                    <Badge
                      key={dateStr}
                      variant="secondary"
                      className="gap-1.5 px-2.5 py-1 text-xs"
                    >
                      <span dir="ltr">{dateStr}</span>
                      {canEdit ? (
                        <button
                          type="button"
                          onClick={() => removeHoliday(dateStr)}
                          className="text-muted-foreground hover:text-destructive"
                          aria-label={`${t('settings.common.delete')} ${dateStr}`}
                        >
                          <Trash2 className="size-3" />
                        </button>
                      ) : null}
                    </Badge>
                  ))}
                </div>
              )}
            </div>
          </SettingsGroup>

          <SettingsGroup title={t('settings.groupTitles.schedule')} divided={false}>
            <div className="overflow-x-auto">
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead className="px-5">
                      {t('settings.fields.dayOfWeek')}
                    </TableHead>
                    <TableHead>{t('settings.fields.workingDay')}</TableHead>
                    <TableHead>{t('settings.fields.startTime')}</TableHead>
                    <TableHead>{t('settings.fields.endTime')}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {getOrderedWeekDays()
                    .map((d) => d.toLowerCase() as DayKey)
                    .map((day) => {
                    const row = weeklyHours[day]
                    return (
                      <TableRow key={day}>
                        <TableCell className="px-5 font-medium">
                          {t(`settings.days.${day}`)}
                        </TableCell>
                        <TableCell>
                          <Checkbox
                            aria-label={`${t(`settings.days.${day}`)} ${t('settings.fields.workingDay')}`}
                            disabled={!canEdit}
                            checked={row.isWorkingDay}
                            onCheckedChange={(checked) =>
                              updateDay(day, { isWorkingDay: Boolean(checked) })
                            }
                          />
                        </TableCell>
                        <TableCell>
                          <Input
                            type="time"
                            disabled={!canEdit || !row.isWorkingDay}
                            className="h-10 w-36"
                            value={row.start}
                            onChange={(e) =>
                              updateDay(day, { start: e.target.value })
                            }
                          />
                        </TableCell>
                        <TableCell>
                          <div className="space-y-1">
                            <Input
                              type="time"
                              disabled={!canEdit || !row.isWorkingDay}
                              className="h-10 w-36"
                              value={row.end}
                              onChange={(e) =>
                                updateDay(day, { end: e.target.value })
                              }
                            />
                            {errors[`day_${day}`] ? (
                              <p className="text-xs text-destructive">
                                {errors[`day_${day}`]}
                              </p>
                            ) : null}
                          </div>
                        </TableCell>
                      </TableRow>
                    )
                  })}
                </TableBody>
              </Table>
            </div>
          </SettingsGroup>
        </div>
      ) : null}

      {sectionId === 'assignment' ? (
        <SettingsGroup title={t('settings.groupTitles.routing')}>
          <SettingsRow
            icon={GitBranch}
            htmlFor="autoAssignmentEnabled"
            title={t('settings.fields.autoAssignmentEnabled')}
            description={t('settings.fields.autoAssignmentEnabledDesc')}
          >
            <Checkbox
              id="autoAssignmentEnabled"
              disabled={!canEdit}
              checked={draft.autoAssignmentEnabled}
              onCheckedChange={(checked) =>
                setDraft((prev) => ({
                  ...prev,
                  autoAssignmentEnabled: Boolean(checked),
                }))
              }
            />
          </SettingsRow>

          <SettingsRow
            icon={ShieldAlert}
            htmlFor="autoEscalationEnabled"
            title={t('settings.fields.autoEscalationEnabled')}
            description={t('settings.fields.autoEscalationEnabledDesc')}
          >
            <Checkbox
              id="autoEscalationEnabled"
              disabled={!canEdit}
              checked={draft.autoEscalationEnabled}
              onCheckedChange={(checked) =>
                setDraft((prev) => ({
                  ...prev,
                  autoEscalationEnabled: Boolean(checked),
                }))
              }
            />
          </SettingsRow>
        </SettingsGroup>
      ) : null}

      {sectionId === 'notifications' ? (
        <SettingsGroup title={t('settings.groupTitles.channels')}>
          <SettingsRow
            icon={Bell}
            htmlFor="inAppNotificationsEnabled"
            title={t('settings.fields.inAppNotificationsEnabled')}
            description={t('settings.fields.inAppNotificationsEnabledDesc')}
          >
            <Checkbox
              id="inAppNotificationsEnabled"
              disabled={!canEdit}
              checked={draft.inAppNotificationsEnabled}
              onCheckedChange={(checked) =>
                setDraft((prev) => ({
                  ...prev,
                  inAppNotificationsEnabled: Boolean(checked),
                }))
              }
            />
          </SettingsRow>

          <SettingsRow
            icon={Mail}
            htmlFor="emailNotificationsEnabled"
            title={t('settings.fields.emailNotificationsEnabled')}
            description={t('settings.fields.emailNotificationsEnabledDesc')}
          >
            <Checkbox
              id="emailNotificationsEnabled"
              disabled={!canEdit}
              checked={draft.emailNotificationsEnabled}
              onCheckedChange={(checked) =>
                setDraft((prev) => ({
                  ...prev,
                  emailNotificationsEnabled: Boolean(checked),
                }))
              }
            />
          </SettingsRow>

          <SettingsRow
            icon={EyeOff}
            htmlFor="suppressEmailWhenViewing"
            title={t('settings.fields.suppressEmailWhenViewing')}
            description={t('settings.fields.suppressEmailWhenViewingDesc')}
          >
            <Checkbox
              id="suppressEmailWhenViewing"
              disabled={!canEdit}
              checked={draft.suppressEmailWhenViewing}
              onCheckedChange={(checked) =>
                setDraft((prev) => ({
                  ...prev,
                  suppressEmailWhenViewing: Boolean(checked),
                }))
              }
            />
          </SettingsRow>
        </SettingsGroup>
      ) : null}

      {sectionId === 'attachments' ? (
        <div className="space-y-5">
          <SettingsGroup title={t('settings.groupTitles.mediaLimits')}>
            <SettingsRow
              icon={Image}
              htmlFor="maxImageMb"
              title={t('settings.fields.maxImageMb')}
              description={t('settings.fields.maxImageMbDesc')}
              error={errors.maxImageMb}
              required
            >
              <SettingsUnitInput
                id="maxImageMb"
                min={1}
                max={50}
                disabled={!canEdit}
                invalid={Boolean(errors.maxImageMb)}
                value={draft.maxImageMb}
                unit={t('settings.units.mb')}
                onChange={(val) => setNum('maxImageMb', val)}
              />
            </SettingsRow>

            <SettingsRow
              icon={FileText}
              htmlFor="maxDocumentMb"
              title={t('settings.fields.maxDocumentMb')}
              description={t('settings.fields.maxDocumentMbDesc')}
              error={errors.maxDocumentMb}
              required
            >
              <SettingsUnitInput
                id="maxDocumentMb"
                min={1}
                max={100}
                disabled={!canEdit}
                invalid={Boolean(errors.maxDocumentMb)}
                value={draft.maxDocumentMb}
                unit={t('settings.units.mb')}
                onChange={(val) => setNum('maxDocumentMb', val)}
              />
            </SettingsRow>

            <SettingsRow
              icon={Film}
              htmlFor="maxVideoMb"
              title={t('settings.fields.maxVideoMb')}
              description={t('settings.fields.maxVideoMbDesc')}
              error={errors.maxVideoMb}
              required
            >
              <SettingsUnitInput
                id="maxVideoMb"
                min={1}
                max={200}
                disabled={!canEdit}
                invalid={Boolean(errors.maxVideoMb)}
                value={draft.maxVideoMb}
                unit={t('settings.units.mb')}
                onChange={(val) => setNum('maxVideoMb', val)}
              />
            </SettingsRow>

            <SettingsRow
              icon={Music}
              htmlFor="maxAudioMb"
              title={t('settings.fields.maxAudioMb')}
              description={t('settings.fields.maxAudioMbDesc')}
              error={errors.maxAudioMb}
              required
            >
              <SettingsUnitInput
                id="maxAudioMb"
                min={1}
                max={50}
                disabled={!canEdit}
                invalid={Boolean(errors.maxAudioMb)}
                value={draft.maxAudioMb}
                unit={t('settings.units.mb')}
                onChange={(val) => setNum('maxAudioMb', val)}
              />
            </SettingsRow>
          </SettingsGroup>

          <SettingsGroup title={t('settings.groupTitles.messageCap')}>
            <SettingsRow
              icon={Paperclip}
              htmlFor="maxAttachmentsPerMessage"
              title={t('settings.fields.maxAttachmentsPerMessage')}
              description={t('settings.fields.maxAttachmentsPerMessageDesc')}
              error={errors.maxAttachmentsPerMessage}
              required
            >
              <SettingsUnitInput
                id="maxAttachmentsPerMessage"
                min={1}
                max={10}
                disabled={!canEdit}
                invalid={Boolean(errors.maxAttachmentsPerMessage)}
                value={draft.maxAttachmentsPerMessage}
                unit={t('settings.units.files')}
                onChange={(val) => setNum('maxAttachmentsPerMessage', val)}
              />
            </SettingsRow>
          </SettingsGroup>
        </div>
      ) : null}

      {sectionId === 'temp-access' ? (
        <SettingsGroup title={t('settings.groupTitles.accessPolicy')}>
          <SettingsRow
            icon={KeyRound}
            htmlFor="maxTempAccessHours"
            title={t('settings.fields.maxTempAccessHours')}
            description={t('settings.fields.maxTempAccessHoursDesc')}
            error={errors.maxTempAccessHours}
            required
          >
            <SettingsUnitInput
              id="maxTempAccessHours"
              min={1}
              max={24}
              disabled={!canEdit}
              invalid={Boolean(errors.maxTempAccessHours)}
              value={draft.maxTempAccessHours}
              unit={t('settings.units.hours')}
              onChange={(val) => setNum('maxTempAccessHours', val)}
            />
          </SettingsRow>
        </SettingsGroup>
      ) : null}

      {sectionId === 'feedback' ? (
        <SettingsGroup title={t('settings.groupTitles.csatPolicy')}>
          <SettingsRow
            icon={Star}
            htmlFor="csatEnabled"
            title={t('settings.fields.csatEnabled')}
            description={t('settings.fields.csatEnabledDesc')}
          >
            <Checkbox
              id="csatEnabled"
              disabled={!canEdit}
              checked={draft.csatEnabled}
              onCheckedChange={(checked) =>
                setDraft((prev) => ({
                  ...prev,
                  csatEnabled: Boolean(checked),
                }))
              }
            />
          </SettingsRow>

          <SettingsRow
            icon={Timer}
            htmlFor="csatWindowDays"
            title={t('settings.fields.csatWindowDays')}
            description={t('settings.fields.csatWindowDaysDesc')}
            error={errors.csatWindowDays}
            required
          >
            <SettingsUnitInput
              id="csatWindowDays"
              min={1}
              max={90}
              disabled={!canEdit || !draft.csatEnabled}
              invalid={Boolean(errors.csatWindowDays)}
              value={draft.csatWindowDays}
              unit={t('settings.units.days')}
              onChange={(val) => setNum('csatWindowDays', val)}
            />
          </SettingsRow>
        </SettingsGroup>
      ) : null}

      {sectionId === 'abuse' ? (
        <div className="space-y-5">
          <SettingsGroup title={t('settings.groupTitles.rateLimits')}>
            <SettingsRow
              icon={ShieldAlert}
              htmlFor="maxNewTicketsPerDay"
              title={t('settings.fields.maxNewTicketsPerDay')}
              description={t('settings.fields.maxNewTicketsPerDayDesc')}
              error={errors.maxNewTicketsPerDay}
              required
            >
              <SettingsUnitInput
                id="maxNewTicketsPerDay"
                min={1}
                max={100}
                disabled={!canEdit}
                invalid={Boolean(errors.maxNewTicketsPerDay)}
                value={draft.maxNewTicketsPerDay}
                unit={t('settings.units.tickets')}
                onChange={(val) => setNum('maxNewTicketsPerDay', val)}
              />
            </SettingsRow>

            <SettingsRow
              icon={Gauge}
              htmlFor="maxSimultaneousActiveTickets"
              title={t('settings.fields.maxSimultaneousActiveTickets')}
              description={t(
                'settings.fields.maxSimultaneousActiveTicketsDesc',
              )}
              error={errors.maxSimultaneousActiveTickets}
              required
            >
              <SettingsUnitInput
                id="maxSimultaneousActiveTickets"
                min={1}
                max={50}
                disabled={!canEdit}
                invalid={Boolean(errors.maxSimultaneousActiveTickets)}
                value={draft.maxSimultaneousActiveTickets}
                unit={t('settings.units.tickets')}
                onChange={(val) => setNum('maxSimultaneousActiveTickets', val)}
              />
            </SettingsRow>

            <SettingsRow
              icon={MessageSquareWarning}
              htmlFor="maxMessagesPerMinute"
              title={t('settings.fields.maxMessagesPerMinute')}
              description={t('settings.fields.maxMessagesPerMinuteDesc')}
              error={errors.maxMessagesPerMinute}
              required
            >
              <SettingsUnitInput
                id="maxMessagesPerMinute"
                min={1}
                max={300}
                disabled={!canEdit}
                invalid={Boolean(errors.maxMessagesPerMinute)}
                value={draft.maxMessagesPerMinute}
                unit={t('settings.units.perMin')}
                onChange={(val) => setNum('maxMessagesPerMinute', val)}
              />
            </SettingsRow>
          </SettingsGroup>

          <SettingsGroup title={t('settings.groupTitles.contentLimits')}>
            <SettingsRow
              icon={Type}
              htmlFor="maxMessageLength"
              title={t('settings.fields.maxMessageLength')}
              description={t('settings.fields.maxMessageLengthDesc')}
              error={errors.maxMessageLength}
              required
            >
              <SettingsUnitInput
                id="maxMessageLength"
                min={100}
                max={20000}
                disabled={!canEdit}
                invalid={Boolean(errors.maxMessageLength)}
                value={draft.maxMessageLength}
                unit={t('settings.units.chars')}
                onChange={(val) => setNum('maxMessageLength', val)}
              />
            </SettingsRow>

            <SettingsRow
              icon={Type}
              htmlFor="maxSubjectLength"
              title={t('settings.fields.maxSubjectLength')}
              description={t('settings.fields.maxSubjectLengthDesc')}
              error={errors.maxSubjectLength}
              required
            >
              <SettingsUnitInput
                id="maxSubjectLength"
                min={20}
                max={500}
                disabled={!canEdit}
                invalid={Boolean(errors.maxSubjectLength)}
                value={draft.maxSubjectLength}
                unit={t('settings.units.chars')}
                onChange={(val) => setNum('maxSubjectLength', val)}
              />
            </SettingsRow>
          </SettingsGroup>
        </div>
      ) : null}

      {showInlineSaveBar ? (
        <SettingsSaveBar
          isDirty={isDirty}
          isSaving={updateSettings.isPending}
          canEdit={canEdit}
          hasValidationError={hasValidationError}
          onSave={handleSave}
          onDiscard={handleDiscard}
          saveLabel={t('settings.common.saveChanges')}
          savingLabel={t('settings.common.saving')}
          discardLabel={t('settings.common.discardChanges')}
          unsavedLabel={t('settings.common.unsavedChanges')}
          readOnlyLabel={t('settings.common.readOnlyHint')}
        />
      ) : null}
    </div>
  )
}
