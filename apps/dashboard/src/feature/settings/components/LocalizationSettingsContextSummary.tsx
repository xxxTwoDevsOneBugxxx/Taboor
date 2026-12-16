import { useTranslation } from 'react-i18next'
import { SettingsContextPanel } from '#/components/settings'
import {
  formatPlatformCurrency,
  formatPlatformDate,
  formatPlatformNumber,
  formatPlatformPercent,
  formatPlatformTime,
} from '#/lib/platform-format'
import type { PlatformSettingSectionDetail } from '../types/platform-settings.types'

interface LocalizationSettingsContextSummaryProps {
  detail: PlatformSettingSectionDetail
  draft: Record<string, string>
  isDirty: boolean
}

const PREVIEW_INSTANT = new Date(Date.UTC(2026, 11, 14, 15, 30, 0))

export function LocalizationSettingsContextSummary({
  detail,
  draft,
  isDirty,
}: LocalizationSettingsContextSummaryProps) {
  const { t, i18n } = useTranslation('platformSettings')
  const isArabic = i18n.language.startsWith('ar')
  const langCode = isArabic ? 'ar' : 'en'

  let enabledLanguages: string[] = ['ar', 'en']
  try {
    const parsed = JSON.parse(draft['localization.enabledLanguages'] || '[]')
    if (Array.isArray(parsed) && parsed.length > 0) {
      enabledLanguages = parsed
    }
  } catch {
    enabledLanguages = ['ar', 'en']
  }

  const previewConfig = {
    defaultLanguage: draft['localization.defaultLanguage'] || 'en',
    enabledLanguages,
    defaultCountry: draft['localization.defaultCountry'] || 'EG',
    defaultTimeZone: draft['localization.defaultTimeZone'] || 'Africa/Cairo',
    defaultCurrency: draft['localization.defaultCurrency'] || 'EGP',
    dateFormat: draft['localization.dateFormat'] || 'DD/MM/YYYY',
    timeFormat: draft['localization.timeFormat'] || '12h',
    firstDayOfWeek: draft['localization.firstDayOfWeek'] || 'Saturday',
    numeralSystem: draft['localization.numeralSystem'] || 'Western',
  }

  const formattedDate = formatPlatformDate(
    PREVIEW_INSTANT,
    langCode,
    previewConfig,
  )
  const formattedTime = formatPlatformTime(
    PREVIEW_INSTANT,
    langCode,
    previewConfig,
  )
  const formattedNumber = formatPlatformNumber(
    12345.67,
    langCode,
    previewConfig,
    { minimumFractionDigits: 2, maximumFractionDigits: 2 },
  )
  const formattedPercent = formatPlatformPercent(
    94.5,
    langCode,
    previewConfig,
    1,
  )
  const formattedCurrency = formatPlatformCurrency(
    1250,
    langCode,
    previewConfig,
  )

  const lastUpdatedText = detail.updatedAtUtc
    ? t('meta.lastUpdated', {
        date: new Intl.DateTimeFormat(isArabic ? 'ar-EG' : 'en-US', {
          dateStyle: 'medium',
          timeStyle: 'short',
        }).format(new Date(detail.updatedAtUtc)),
      })
    : t('meta.neverModified')

  return (
    <SettingsContextPanel
      aboutTitle={t('localization.context.aboutTitle')}
      aboutDescription={t('localization.context.aboutDescription')}
      policiesTitle={t('localization.context.previewTitle')}
      policies={[
        {
          label: t('localization.context.datePreview', { value: formattedDate }),
          isDraft: isDirty,
        },
        {
          label: t('localization.context.timePreview', { value: formattedTime }),
          isDraft: isDirty,
        },
        {
          label: t('localization.context.numberPreview', {
            value: formattedNumber,
          }),
          isDraft: isDirty,
        },
        {
          label: t('localization.context.percentPreview', {
            value: formattedPercent,
          }),
          isDraft: isDirty,
        },
        {
          label: t('localization.context.currencyPreview', {
            value: formattedCurrency,
          }),
          isDraft: isDirty,
        },
        {
          label: t('localization.context.timeZonePreview', {
            value: previewConfig.defaultTimeZone,
          }),
          isDraft: isDirty,
        },
        {
          label: t('localization.context.firstDayPreview', {
            value: t(`localization.weekDays.${previewConfig.firstDayOfWeek}`),
          }),
          isDraft: isDirty,
        },
        {
          label: t('meta.version', { version: detail.version }),
        },
        {
          label: lastUpdatedText,
        },
      ]}
      hasDraftChanges={isDirty}
      unsavedBadgeLabel={t('actions.unsavedChanges')}
      notesTitle={t('context.notesTitle')}
      notes={[
        t('localization.context.note1'),
        t('localization.context.note2'),
        t('localization.context.note3'),
      ]}
    />
  )
}
