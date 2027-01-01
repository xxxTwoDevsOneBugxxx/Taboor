import { useMemo, useState } from 'react'
import { CheckIcon, ChevronsUpDownIcon, SearchIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { SettingsGroup, SettingsRow } from '#/components/settings'
import { Button } from '#/components/ui/button'
import { Checkbox } from '#/components/ui/checkbox'
import { Input } from '#/components/ui/input'
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from '#/components/ui/popover'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { cn } from '#/lib/utils'
import { formatPlatformDate, formatPlatformTime } from '#/lib/platform-format'
import type { PlatformSettingItem } from '../types/platform-settings.types'
import {
  getCountryOptions,
  getTimeZoneOptions,
} from '../utils/localization-catalog'

interface LocalizationSettingsEditorProps {
  settings: PlatformSettingItem[]
  draft: Record<string, string>
  errors: Record<string, string>
  onChange: (key: string, value: string) => void
}

const KEYS = {
  defaultLanguage: 'localization.defaultLanguage',
  enabledLanguages: 'localization.enabledLanguages',
  defaultCountry: 'localization.defaultCountry',
  defaultTimeZone: 'localization.defaultTimeZone',
  defaultCurrency: 'localization.defaultCurrency',
  dateFormat: 'localization.dateFormat',
  timeFormat: 'localization.timeFormat',
  firstDayOfWeek: 'localization.firstDayOfWeek',
  numeralSystem: 'localization.numeralSystem',
} as const

function parseEnabledLanguages(raw: string | undefined): string[] {
  if (!raw) return ['ar', 'en']
  try {
    const parsed = JSON.parse(raw)
    if (Array.isArray(parsed)) {
      return parsed.filter((x): x is string => typeof x === 'string')
    }
  } catch {
    // Fallback below
  }
  return ['ar', 'en']
}

const SAMPLE_PREVIEW_DATE = new Date(Date.UTC(2026, 11, 14, 15, 30, 0))

export function LocalizationSettingsEditor({
  settings,
  draft,
  errors,
  onChange,
}: LocalizationSettingsEditorProps) {
  const { t, i18n } = useTranslation('platformSettings')
  const isArabic = i18n.language.startsWith('ar')
  const langCode = isArabic ? 'ar' : 'en'

  const [countryOpen, setCountryOpen] = useState(false)
  const [countrySearch, setCountrySearch] = useState('')
  const [tzOpen, setTzOpen] = useState(false)
  const [tzSearch, setTzSearch] = useState('')

  const map = useMemo(() => {
    const result: Partial<Record<string, PlatformSettingItem>> = {}
    for (const item of settings) {
      result[item.key] = item
    }
    return result
  }, [settings])

  const countries = useMemo(() => getCountryOptions(), [])
  const timeZones = useMemo(() => getTimeZoneOptions(), [])

  const filteredCountries = useMemo(() => {
    const q = countrySearch.trim().toLowerCase()
    if (!q) return countries
    return countries.filter(
      (c) =>
        c.code.toLowerCase().includes(q) ||
        c.nameEn.toLowerCase().includes(q) ||
        c.nameAr.toLowerCase().includes(q),
    )
  }, [countries, countrySearch])

  const filteredTimeZones = useMemo(() => {
    const q = tzSearch.trim().toLowerCase()
    if (!q) return timeZones.slice(0, 80)
    return timeZones
      .filter(
        (tz) =>
          tz.id.toLowerCase().includes(q) ||
          tz.offsetLabel.toLowerCase().includes(q),
      )
      .slice(0, 80)
  }, [timeZones, tzSearch])

  const enabledLanguages = parseEnabledLanguages(draft[KEYS.enabledLanguages])
  const selectedCountryCode = (draft[KEYS.defaultCountry] || 'EG').toUpperCase()
  const selectedCountry = countries.find((c) => c.code === selectedCountryCode)
  const selectedTimeZoneId = draft[KEYS.defaultTimeZone] || 'Africa/Cairo'
  const selectedTimeZone = timeZones.find((tz) => tz.id === selectedTimeZoneId)

  const previewConfig = {
    defaultLanguage: draft[KEYS.defaultLanguage] || 'en',
    enabledLanguages,
    defaultCountry: selectedCountryCode,
    defaultTimeZone: selectedTimeZoneId,
    defaultCurrency: draft[KEYS.defaultCurrency] || 'EGP',
    dateFormat: draft[KEYS.dateFormat] || 'DD/MM/YYYY',
    timeFormat: draft[KEYS.timeFormat] || '12h',
    firstDayOfWeek: draft[KEYS.firstDayOfWeek] || 'Saturday',
    numeralSystem: draft[KEYS.numeralSystem] || 'Western',
  }

  const toggleLanguage = (lang: 'ar' | 'en', checked: boolean) => {
    const next = checked
      ? Array.from(new Set([...enabledLanguages, lang]))
      : enabledLanguages.filter((x) => x !== lang)
    if (next.length === 0) return
    const sorted = ['ar', 'en'].filter((x) => next.includes(x))
    onChange(KEYS.enabledLanguages, JSON.stringify(sorted))
  }

  const defaultLangItem = map[KEYS.defaultLanguage]
  const enabledLangsItem = map[KEYS.enabledLanguages]
  const countryItem = map[KEYS.defaultCountry]
  const tzItem = map[KEYS.defaultTimeZone]
  const currencyItem = map[KEYS.defaultCurrency]
  const dateFormatItem = map[KEYS.dateFormat]
  const timeFormatItem = map[KEYS.timeFormat]
  const firstDayItem = map[KEYS.firstDayOfWeek]
  const numeralItem = map[KEYS.numeralSystem]

  return (
    <div className="space-y-6">
      {/* A. Language Settings */}
      <SettingsGroup
        title={t('localization.groups.language.title')}
        description={t('localization.groups.language.description')}
        divided
      >
        {defaultLangItem && (
          <SettingsRow
            title={defaultLangItem.title}
            description={defaultLangItem.description}
            htmlFor={KEYS.defaultLanguage}
            required={defaultLangItem.constraints.required}
            error={errors[KEYS.defaultLanguage]}
          >
            <Select
              value={draft[KEYS.defaultLanguage] || 'en'}
              onValueChange={(val) => {
                if (val) onChange(KEYS.defaultLanguage, val)
              }}
              disabled={!defaultLangItem.isEditable}
            >
              <SelectTrigger id={KEYS.defaultLanguage} className="w-full">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="en">{t('localization.languages.en')}</SelectItem>
                <SelectItem value="ar">{t('localization.languages.ar')}</SelectItem>
              </SelectContent>
            </Select>
          </SettingsRow>
        )}

        {enabledLangsItem && (
          <SettingsRow
            title={enabledLangsItem.title}
            description={enabledLangsItem.description}
            required={enabledLangsItem.constraints.required}
            error={errors[KEYS.enabledLanguages]}
          >
            <div className="space-y-2.5">
              <div className="flex flex-wrap gap-4">
                {(['en', 'ar'] as const).map((code) => {
                  const checked = enabledLanguages.includes(code)
                  const isLastEnabled = checked && enabledLanguages.length <= 1
                  return (
                    <label
                      key={code}
                      className={cn(
                        'flex items-center gap-2 rounded-lg border border-border/70 bg-background px-3 py-2 text-sm',
                        (!enabledLangsItem.isEditable || isLastEnabled) &&
                          'opacity-75',
                      )}
                    >
                      <Checkbox
                        checked={checked}
                        disabled={!enabledLangsItem.isEditable || isLastEnabled}
                        onCheckedChange={(val) =>
                          toggleLanguage(code, Boolean(val))
                        }
                        aria-label={t(`localization.languages.${code}`)}
                      />
                      <span>{t(`localization.languages.${code}`)}</span>
                    </label>
                  )
                })}
              </div>
              <p className="text-xs text-muted-foreground">
                {t('localization.languages.resourceConstraintNote')}
              </p>
            </div>
          </SettingsRow>
        )}
      </SettingsGroup>

      {/* B. Regional Settings */}
      <SettingsGroup
        title={t('localization.groups.regional.title')}
        description={t('localization.groups.regional.description')}
        divided
      >
        {countryItem && (
          <SettingsRow
            title={countryItem.title}
            description={countryItem.description}
            htmlFor={KEYS.defaultCountry}
            required={countryItem.constraints.required}
            error={errors[KEYS.defaultCountry]}
          >
            <Popover open={countryOpen} onOpenChange={setCountryOpen}>
              <PopoverTrigger
                render={
                  <Button
                    id={KEYS.defaultCountry}
                    type="button"
                    variant="outline"
                    role="combobox"
                    aria-label={countryItem.title}
                    aria-expanded={countryOpen}
                    disabled={!countryItem.isEditable}
                    className="w-full justify-between font-normal"
                  />
                }
              >
                <span className="truncate">
                  {selectedCountry
                    ? `${selectedCountry.code} — ${isArabic ? selectedCountry.nameAr : selectedCountry.nameEn}`
                    : selectedCountryCode}
                </span>
                <ChevronsUpDownIcon className="ms-2 size-4 shrink-0 opacity-50" />
              </PopoverTrigger>
              <PopoverContent className="w-[320px] p-2" align="start">
                <div className="relative mb-2">
                  <SearchIcon className="pointer-events-none absolute start-2.5 top-2.5 size-4 text-muted-foreground" />
                  <Input
                    value={countrySearch}
                    onChange={(e) => setCountrySearch(e.target.value)}
                    placeholder={t('localization.placeholders.searchCountry')}
                    className="ps-8 h-9"
                  />
                </div>
                <div className="max-h-56 overflow-y-auto space-y-0.5">
                  {filteredCountries.length === 0 ? (
                    <p className="px-2 py-3 text-center text-xs text-muted-foreground">
                      {t('localization.placeholders.noMatches')}
                    </p>
                  ) : (
                    filteredCountries.map((c) => (
                      <button
                        key={c.code}
                        type="button"
                        onClick={() => {
                          onChange(KEYS.defaultCountry, c.code)
                          setCountryOpen(false)
                        }}
                        className={cn(
                          'flex w-full items-center justify-between rounded-md px-2.5 py-1.5 text-start text-sm hover:bg-muted',
                          c.code === selectedCountryCode && 'bg-muted font-medium',
                        )}
                      >
                        <span className="truncate">
                          <span className="font-mono text-xs text-muted-foreground me-2">
                            {c.code}
                          </span>
                          {isArabic ? c.nameAr : c.nameEn}
                        </span>
                        {c.code === selectedCountryCode && (
                          <CheckIcon className="size-4 shrink-0 text-primary" />
                        )}
                      </button>
                    ))
                  )}
                </div>
              </PopoverContent>
            </Popover>
          </SettingsRow>
        )}

        {tzItem && (
          <SettingsRow
            title={tzItem.title}
            description={tzItem.description}
            htmlFor={KEYS.defaultTimeZone}
            required={tzItem.constraints.required}
            error={errors[KEYS.defaultTimeZone]}
          >
            <Popover open={tzOpen} onOpenChange={setTzOpen}>
              <PopoverTrigger
                render={
                  <Button
                    id={KEYS.defaultTimeZone}
                    type="button"
                    variant="outline"
                    role="combobox"
                    aria-label={tzItem.title}
                    aria-expanded={tzOpen}
                    disabled={!tzItem.isEditable}
                    className="w-full justify-between font-normal"
                  />
                }
              >
                <span className="truncate font-mono text-xs sm:text-sm">
                  {selectedTimeZone
                    ? `${selectedTimeZone.id} (${selectedTimeZone.offsetLabel})`
                    : selectedTimeZoneId}
                </span>
                <ChevronsUpDownIcon className="ms-2 size-4 shrink-0 opacity-50" />
              </PopoverTrigger>
              <PopoverContent className="w-[340px] p-2" align="start">
                <div className="relative mb-2">
                  <SearchIcon className="pointer-events-none absolute start-2.5 top-2.5 size-4 text-muted-foreground" />
                  <Input
                    value={tzSearch}
                    onChange={(e) => setTzSearch(e.target.value)}
                    placeholder={t('localization.placeholders.searchTimeZone')}
                    className="ps-8 h-9"
                  />
                </div>
                <div className="max-h-56 overflow-y-auto space-y-0.5">
                  {filteredTimeZones.length === 0 ? (
                    <p className="px-2 py-3 text-center text-xs text-muted-foreground">
                      {t('localization.placeholders.noMatches')}
                    </p>
                  ) : (
                    filteredTimeZones.map((tz) => (
                      <button
                        key={tz.id}
                        type="button"
                        onClick={() => {
                          onChange(KEYS.defaultTimeZone, tz.id)
                          setTzOpen(false)
                        }}
                        className={cn(
                          'flex w-full items-center justify-between gap-2 rounded-md px-2.5 py-1.5 text-start text-sm hover:bg-muted',
                          tz.id === selectedTimeZoneId && 'bg-muted font-medium',
                        )}
                      >
                        <span className="truncate font-mono text-xs">{tz.id}</span>
                        <span className="flex items-center gap-1.5 shrink-0 text-xs text-muted-foreground">
                          {tz.offsetLabel}
                          {tz.id === selectedTimeZoneId && (
                            <CheckIcon className="size-3.5 text-primary" />
                          )}
                        </span>
                      </button>
                    ))
                  )}
                </div>
              </PopoverContent>
            </Popover>
          </SettingsRow>
        )}

        {currencyItem && (
          <SettingsRow
            title={currencyItem.title}
            description={currencyItem.description}
            htmlFor={KEYS.defaultCurrency}
            required={currencyItem.constraints.required}
            error={errors[KEYS.defaultCurrency]}
          >
            <Select
              value={draft[KEYS.defaultCurrency] || 'EGP'}
              onValueChange={(val) => {
                if (val) onChange(KEYS.defaultCurrency, val)
              }}
              disabled={!currencyItem.isEditable}
            >
              <SelectTrigger id={KEYS.defaultCurrency} className="w-full">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="EGP">{t('localization.currencies.EGP')}</SelectItem>
              </SelectContent>
            </Select>
          </SettingsRow>
        )}
      </SettingsGroup>

      {/* C. Date & Time Formatting */}
      <SettingsGroup
        title={t('localization.groups.dateTime.title')}
        description={t('localization.groups.dateTime.description')}
        divided
      >
        {dateFormatItem && (
          <SettingsRow
            title={dateFormatItem.title}
            description={dateFormatItem.description}
            htmlFor={KEYS.dateFormat}
            required={dateFormatItem.constraints.required}
            error={errors[KEYS.dateFormat]}
          >
            <Select
              value={draft[KEYS.dateFormat] || 'DD/MM/YYYY'}
              onValueChange={(val) => {
                if (val) onChange(KEYS.dateFormat, val)
              }}
              disabled={!dateFormatItem.isEditable}
            >
              <SelectTrigger id={KEYS.dateFormat} className="w-full">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                {(
                  dateFormatItem.constraints.allowedValues ?? [
                    'DD/MM/YYYY',
                    'MM/DD/YYYY',
                    'YYYY-MM-DD',
                    'DD MMM YYYY',
                  ]
                ).map((fmt) => (
                  <SelectItem key={fmt} value={fmt}>
                    {fmt} —{' '}
                    {formatPlatformDate(SAMPLE_PREVIEW_DATE, langCode, {
                      ...previewConfig,
                      dateFormat: fmt,
                    })}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </SettingsRow>
        )}

        {timeFormatItem && (
          <SettingsRow
            title={timeFormatItem.title}
            description={timeFormatItem.description}
            htmlFor={KEYS.timeFormat}
            required={timeFormatItem.constraints.required}
            error={errors[KEYS.timeFormat]}
          >
            <Select
              value={draft[KEYS.timeFormat] || '12h'}
              onValueChange={(val) => {
                if (val) onChange(KEYS.timeFormat, val)
              }}
              disabled={!timeFormatItem.isEditable}
            >
              <SelectTrigger id={KEYS.timeFormat} className="w-full">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="12h">
                  {t('localization.timeFormats.12h')} —{' '}
                  {formatPlatformTime(SAMPLE_PREVIEW_DATE, langCode, {
                    ...previewConfig,
                    timeFormat: '12h',
                  })}
                </SelectItem>
                <SelectItem value="24h">
                  {t('localization.timeFormats.24h')} —{' '}
                  {formatPlatformTime(SAMPLE_PREVIEW_DATE, langCode, {
                    ...previewConfig,
                    timeFormat: '24h',
                  })}
                </SelectItem>
              </SelectContent>
            </Select>
          </SettingsRow>
        )}

        {firstDayItem && (
          <SettingsRow
            title={firstDayItem.title}
            description={firstDayItem.description}
            htmlFor={KEYS.firstDayOfWeek}
            required={firstDayItem.constraints.required}
            error={errors[KEYS.firstDayOfWeek]}
          >
            <Select
              value={draft[KEYS.firstDayOfWeek] || 'Saturday'}
              onValueChange={(val) => {
                if (val) onChange(KEYS.firstDayOfWeek, val)
              }}
              disabled={!firstDayItem.isEditable}
            >
              <SelectTrigger id={KEYS.firstDayOfWeek} className="w-full">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                {(
                  firstDayItem.constraints.allowedValues ?? [
                    'Saturday',
                    'Sunday',
                    'Monday',
                    'Tuesday',
                    'Wednesday',
                    'Thursday',
                    'Friday',
                  ]
                ).map((day) => (
                  <SelectItem key={day} value={day}>
                    {t(`localization.weekDays.${day}`)}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </SettingsRow>
        )}
      </SettingsGroup>

      {/* D. Number Formatting */}
      <SettingsGroup
        title={t('localization.groups.numbers.title')}
        description={t('localization.groups.numbers.description')}
        divided
      >
        {numeralItem && (
          <SettingsRow
            title={numeralItem.title}
            description={numeralItem.description}
            htmlFor={KEYS.numeralSystem}
            required={numeralItem.constraints.required}
            error={errors[KEYS.numeralSystem]}
          >
            <Select
              value={draft[KEYS.numeralSystem] || 'Western'}
              onValueChange={(val) => {
                if (val) onChange(KEYS.numeralSystem, val)
              }}
              disabled={!numeralItem.isEditable}
            >
              <SelectTrigger id={KEYS.numeralSystem} className="w-full">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="Western">
                  {t('localization.numeralSystems.Western')}
                </SelectItem>
                <SelectItem value="ArabicIndic">
                  {t('localization.numeralSystems.ArabicIndic')}
                </SelectItem>
              </SelectContent>
            </Select>
          </SettingsRow>
        )}
      </SettingsGroup>
    </div>
  )
}
