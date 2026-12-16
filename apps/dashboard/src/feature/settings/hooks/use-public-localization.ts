import { useCallback, useEffect, useMemo } from 'react'
import { useTranslation } from 'react-i18next'
import {
  DEFAULT_PLATFORM_LOCALIZATION,
  setActivePlatformLocalization,
} from '#/lib/platform-format'
import type { PublicPlatformLocalization } from '../types/platform-settings.types'
import { usePublicPlatformConfig } from './use-platform-settings'

export const USER_PREFERRED_LANGUAGE_STORAGE_KEY = 'taboor_user_lang'

function normalizeLang(lang: string | null | undefined): 'ar' | 'en' | null {
  if (!lang) return null
  const lower = lang.trim().toLowerCase()
  if (lower.startsWith('ar')) return 'ar'
  if (lower.startsWith('en')) return 'en'
  return null
}

export function usePublicLocalization() {
  const { i18n } = useTranslation()
  const { data, isLoading, isFetching, isError, refetch } =
    usePublicPlatformConfig()

  const localization: PublicPlatformLocalization = useMemo(() => {
    const raw = data?.localization
    if (!raw) return DEFAULT_PLATFORM_LOCALIZATION

    const enabled =
      Array.isArray(raw.enabledLanguages) && raw.enabledLanguages.length > 0
        ? raw.enabledLanguages
        : DEFAULT_PLATFORM_LOCALIZATION.enabledLanguages

    return {
      ...DEFAULT_PLATFORM_LOCALIZATION,
      ...raw,
      enabledLanguages: enabled,
    }
  }, [data?.localization])

  const isLanguageEnabled = useCallback(
    (lang: string) => {
      const normalized = normalizeLang(lang)
      if (!normalized) return false
      return localization.enabledLanguages.some(
        (item) => normalizeLang(item) === normalized,
      )
    },
    [localization.enabledLanguages],
  )

  const setExplicitLanguage = useCallback(
    async (lang: 'ar' | 'en') => {
      if (!isLanguageEnabled(lang)) return
      try {
        window.localStorage.setItem(USER_PREFERRED_LANGUAGE_STORAGE_KEY, lang)
      } catch {
        // Ignore storage errors
      }
      await i18n.changeLanguage(lang)
    },
    [i18n, isLanguageEnabled],
  )

  return {
    localization,
    isLoaded: Boolean(data?.localization),
    isLoading,
    isFetching,
    isError: Boolean(isError),
    refetch,
    enabledLanguages: localization.enabledLanguages,
    isLanguageEnabled,
    setExplicitLanguage,
  }
}

export function usePublicLocalizationSync() {
  const { i18n } = useTranslation()
  const { data } = usePublicPlatformConfig()
  const { localization, isLanguageEnabled } = usePublicLocalization()

  useEffect(() => {
    setActivePlatformLocalization(localization)
  }, [localization])

  useEffect(() => {
    const remoteLoc = data?.localization
    if (!remoteLoc) return

    const currentLang = normalizeLang(i18n.language) ?? 'en'
    let storedUserPref: 'ar' | 'en' | null = null
    try {
      storedUserPref = normalizeLang(
        window.localStorage.getItem(USER_PREFERRED_LANGUAGE_STORAGE_KEY),
      )
    } catch {
      storedUserPref = null
    }

    const fallbackLang =
      normalizeLang(localization.defaultLanguage) ??
      normalizeLang(localization.enabledLanguages[0]) ??
      'en'

    // If user has an explicit stored preference that is currently enabled, restore/keep it
    if (storedUserPref && isLanguageEnabled(storedUserPref)) {
      if (currentLang !== storedUserPref) {
        void i18n.changeLanguage(storedUserPref)
      }
      return
    }

    // If user has no explicit stored preference, apply the platform default language
    if (!storedUserPref) {
      if (currentLang !== fallbackLang) {
        void i18n.changeLanguage(fallbackLang)
      }
      return
    }

    // Stored preference exists but is currently disabled: fall back without erasing stored preference
    if (!isLanguageEnabled(currentLang)) {
      if (currentLang !== fallbackLang) {
        void i18n.changeLanguage(fallbackLang)
      }
    }
  }, [
    data?.localization,
    i18n,
    i18n.language,
    isLanguageEnabled,
    localization.defaultLanguage,
    localization.enabledLanguages,
  ])
}
