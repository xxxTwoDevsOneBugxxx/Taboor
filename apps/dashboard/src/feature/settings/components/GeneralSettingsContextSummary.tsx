import { useTranslation } from 'react-i18next'
import { SettingsContextPanel } from '#/components/settings'
import { resolvePublicAssetUrl } from '../hooks/use-public-branding'
import type { PlatformSettingSectionDetail } from '../types/platform-settings.types'

interface GeneralSettingsContextSummaryProps {
  detail: PlatformSettingSectionDetail
  draft: Record<string, string>
  isDirty: boolean
}

export function GeneralSettingsContextSummary({
  detail,
  draft,
  isDirty,
}: GeneralSettingsContextSummaryProps) {
  const { t, i18n } = useTranslation('platformSettings')
  const isArabic = i18n.language.startsWith('ar')

  const name = isArabic
    ? draft['general.platformNameAr'] || 'طابور'
    : draft['general.platformNameEn'] || 'Taboor'
  const supportEmail = (draft['general.supportEmail'] ?? '').trim()
  const contactPhone = (draft['general.contactPhone'] ?? '').trim()
  const configuredCount = detail.settings.filter(
    (s) => (draft[s.key] ?? '').trim() !== '',
  ).length

  const lightVal = draft['general.lightLogoAsset'] ?? ''
  const darkVal = draft['general.darkLogoAsset'] ?? ''
  const resolvePreview = (val: string) =>
    val.startsWith('staging:')
      ? resolvePublicAssetUrl(
          `/api/platform/settings/general/assets/staging/${encodeURIComponent(val.slice('staging:'.length))}`,
        )
      : val
        ? resolvePublicAssetUrl(
            `/api/public/platform-branding/assets/${encodeURIComponent(val)}?v=${detail.version}`,
          )
        : null

  const lightLogoPreview = resolvePreview(lightVal)
  const darkLogoPreview = resolvePreview(darkVal)

  const lastUpdatedText = detail.updatedAtUtc
    ? t('meta.lastUpdated', {
        date: new Intl.DateTimeFormat(isArabic ? 'ar-EG' : 'en-US', {
          dateStyle: 'medium',
          timeStyle: 'short',
        }).format(new Date(detail.updatedAtUtc)),
      })
    : t('meta.neverModified')

  const policies = [
    {
      label: t('general.context.identityLabel', { name }),
      isDraft:
        draft['general.platformNameEn'] !==
          (detail.settings.find((s) => s.key === 'general.platformNameEn')
            ?.effectiveValue ?? '') ||
        draft['general.platformNameAr'] !==
          (detail.settings.find((s) => s.key === 'general.platformNameAr')
            ?.effectiveValue ?? ''),
    },
    {
      label: t('general.context.configuredCountLabel', {
        configured: configuredCount,
        total: detail.settings.length,
      }),
      isDraft: isDirty,
    },
    {
      label: supportEmail
        ? t('general.context.supportEmailLabel', { email: supportEmail })
        : t('general.context.noSupportEmail'),
    },
    ...(contactPhone
      ? [{ label: t('general.context.phoneLabel', { phone: contactPhone }) }]
      : []),
    {
      label: lastUpdatedText,
    },
    ...(detail.updatedByDisplayName
      ? [
          {
            label: t('general.context.updatedByLabel', {
              admin: detail.updatedByDisplayName,
            }),
          },
        ]
      : []),
  ]

  return (
    <div className="space-y-4">
      <SettingsContextPanel
        aboutTitle={t('general.context.aboutTitle')}
        aboutDescription={t('general.context.aboutDescription')}
        policiesTitle={t('general.context.summaryTitle')}
        policies={policies}
        hasDraftChanges={isDirty}
        unsavedBadgeLabel={t('actions.unsavedChanges')}
        notesTitle={t('context.notesTitle')}
        notes={[
          t('general.context.noteTenantIsolation'),
          t('general.context.noteAssets'),
          t('context.note3'),
        ]}
      />

      {(lightLogoPreview || darkLogoPreview) && (
        <div className="rounded-xl border border-border/70 bg-card p-4 space-y-2.5">
          <div className="text-xs font-semibold text-foreground">
            {t('general.context.assetPreviewTitle')}
          </div>
          <div className="grid grid-cols-2 gap-2">
            <div className="flex h-12 items-center justify-center rounded-lg border bg-[#FCFBFA] p-2">
              {lightLogoPreview ? (
                <img
                  src={lightLogoPreview}
                  alt="Light logo preview"
                  className="max-h-8 max-w-full object-contain"
                />
              ) : (
                <span className="text-[11px] text-muted-foreground">
                  {t('general.assets.bundledDefault')}
                </span>
              )}
            </div>
            <div className="flex h-12 items-center justify-center rounded-lg border bg-[#0B4C56] p-2">
              {darkLogoPreview ? (
                <img
                  src={darkLogoPreview}
                  alt="Dark logo preview"
                  className="max-h-8 max-w-full object-contain"
                />
              ) : (
                <span className="text-[11px] text-white/80">
                  {t('general.assets.bundledDefault')}
                </span>
              )}
            </div>
          </div>
        </div>
      )}
    </div>
  )
}
