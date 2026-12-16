import { useTranslation } from 'react-i18next'
import { usePublicPlatformConfig } from './use-platform-settings'

export function resolveApiOrigin(): string {
  const configured = import.meta.env.VITE_API_URL as string | undefined
  if (!configured) return ''
  return configured.replace(/\/api\/?$/i, '').replace(/\/+$/, '')
}

export function resolvePublicAssetUrl(path: string | null | undefined): string | null {
  if (!path) return null
  if (/^https?:\/\//i.test(path)) return path
  const origin = resolveApiOrigin()
  return `${origin}${path.startsWith('/') ? path : `/${path}`}`
}

export function usePublicBranding() {
  const { t, i18n } = useTranslation('common')
  const { data } = usePublicPlatformConfig()
  const branding = data?.branding
  const isArabic = i18n.language.startsWith('ar')

  const defaultName = t('brand')
  const platformName = branding
    ? isArabic
      ? branding.platformNameAr || defaultName
      : branding.platformNameEn || defaultName
    : defaultName

  const platformDescription = branding
    ? isArabic
      ? branding.platformDescriptionAr
      : branding.platformDescriptionEn
    : null

  const copyrightText = branding
    ? isArabic
      ? branding.copyrightTextAr
      : branding.copyrightTextEn
    : null

  return {
    platformName,
    platformDescription,
    lightLogoUrl: resolvePublicAssetUrl(branding?.lightLogoUrl),
    darkLogoUrl: resolvePublicAssetUrl(branding?.darkLogoUrl),
    faviconUrl: resolvePublicAssetUrl(branding?.faviconUrl),
    supportEmail: branding?.supportEmail ?? null,
    businessEmail: branding?.businessEmail ?? null,
    contactPhone: branding?.contactPhone ?? null,
    whatsappNumber: branding?.whatsappNumber ?? null,
    officialWebsite: branding?.officialWebsite ?? null,
    socialLinks: branding?.socialLinks ?? null,
    copyrightText,
  }
}
