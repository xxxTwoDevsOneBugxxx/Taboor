import { useRef, useState } from 'react'
import { isAxiosError } from 'axios'
import {
  Building2Icon,
  GlobeIcon,
  ImageIcon,
  MailIcon,
  Share2Icon,
  Trash2Icon,
  UploadIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { SettingsGroup, SettingsRow } from '#/components/settings'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
import { Textarea } from '#/components/ui/textarea'
import { toast } from '#/components/ui/toast'
import { platformSettingsApi } from '../api/platform-settings-api'
import { resolvePublicAssetUrl } from '../hooks/use-public-branding'
import type {
  BrandingAssetKind,
  PlatformSettingItem,
} from '../types/platform-settings.types'

interface GeneralSettingsEditorProps {
  settings: PlatformSettingItem[]
  draft: Record<string, string>
  errors: Record<string, string>
  sectionVersion: number
  onChange: (key: string, value: string) => void
}

const ASSET_KEYS: Record<BrandingAssetKind, string> = {
  lightLogo: 'general.lightLogoAsset',
  darkLogo: 'general.darkLogoAsset',
  favicon: 'general.faviconAsset',
}

export function GeneralSettingsEditor({
  settings,
  draft,
  errors,
  sectionVersion,
  onChange,
}: GeneralSettingsEditorProps) {
  const { t } = useTranslation('platformSettings')
  const [stagedPreviews, setStagedPreviews] = useState<Record<string, string>>({})

  const byKey = new Map(settings.map((s) => [s.key, s]))

  const renderTextField = (
    key: string,
    options?: {
      multiline?: boolean
      dir?: 'ltr' | 'rtl'
      type?: 'text' | 'email' | 'url'
      placeholder?: string
    },
  ) => {
    const item = byKey.get(key)
    if (!item) return null
    const val = draft[key] ?? ''

    return (
      <SettingsRow
        key={key}
        title={item.title}
        htmlFor={key}
        description={item.description}
        required={item.constraints.required}
        error={errors[key] ?? null}
      >
        <div className="w-full sm:w-80 space-y-1">
          {options?.multiline ? (
            <Textarea
              id={key}
              value={val}
              dir={options.dir}
              disabled={!item.isEditable}
              placeholder={options.placeholder}
              rows={2}
              onChange={(e) => onChange(key, e.target.value)}
            />
          ) : (
            <Input
              id={key}
              type={options?.type ?? 'text'}
              value={val}
              dir={options?.dir}
              disabled={!item.isEditable}
              placeholder={options?.placeholder}
              onChange={(e) => onChange(key, e.target.value)}
            />
          )}
          <div className="flex items-center justify-end gap-2 text-[11px] text-muted-foreground">
            {item.isOverridden && (
              <Badge variant="outline" className="h-4.5 px-1.5 text-[10px]">
                {t('badges.overridden')}
              </Badge>
            )}
            {item.defaultValue && (
              <span>{t('meta.defaultValue', { value: item.defaultValue })}</span>
            )}
          </div>
        </div>
      </SettingsRow>
    )
  }

  return (
    <div className="space-y-6">
      <SettingsGroup
        title={t('general.groups.identity.title')}
        description={t('general.groups.identity.description')}
        divided
      >
        {renderTextField('general.platformNameEn', { dir: 'ltr' })}
        {renderTextField('general.platformNameAr', { dir: 'rtl' })}
        {renderTextField('general.platformDescriptionEn', {
          multiline: true,
          dir: 'ltr',
        })}
        {renderTextField('general.platformDescriptionAr', {
          multiline: true,
          dir: 'rtl',
        })}
      </SettingsGroup>

      <SettingsGroup
        title={t('general.groups.assets.title')}
        description={t('general.groups.assets.description')}
        divided
      >
        {(['lightLogo', 'darkLogo', 'favicon'] as const).map((kind) => {
          const key = ASSET_KEYS[kind]
          const item = byKey.get(key)
          if (!item) return null

          const currentValue = draft[key] ?? ''
          const publishedValue = item.effectiveValue ?? ''
          const isStaged = currentValue.startsWith('staging:')
          const isRemoved = publishedValue !== '' && currentValue === ''
          const previewSrc = isStaged
            ? stagedPreviews[currentValue] ??
              resolvePublicAssetUrl(
                `/api/platform/settings/general/assets/staging/${encodeURIComponent(currentValue.slice('staging:'.length))}`,
              )
            : currentValue
              ? resolvePublicAssetUrl(
                  `/api/public/platform-branding/assets/${encodeURIComponent(currentValue)}?v=${sectionVersion}`,
                )
              : null

          return (
            <AssetUploadRow
              key={key}
              kind={kind}
              item={item}
              previewSrc={previewSrc}
              isStaged={isStaged}
              isRemoved={isRemoved}
              hasCustomValue={currentValue !== ''}
              error={errors[key] ?? null}
              onStaged={(stagingId, previewUrl) => {
                setStagedPreviews((prev) => ({
                  ...prev,
                  [stagingId]: resolvePublicAssetUrl(previewUrl) ?? previewUrl,
                }))
                onChange(key, stagingId)
              }}
              onRemove={() => onChange(key, '')}
            />
          )
        })}
      </SettingsGroup>

      <SettingsGroup
        title={t('general.groups.contact.title')}
        description={t('general.groups.contact.description')}
        divided
      >
        {renderTextField('general.supportEmail', {
          type: 'email',
          dir: 'ltr',
          placeholder: 'support@example.com',
        })}
        {renderTextField('general.businessEmail', {
          type: 'email',
          dir: 'ltr',
          placeholder: 'business@example.com',
        })}
        {renderTextField('general.contactPhone', {
          dir: 'ltr',
          placeholder: '+20 100 000 0000',
        })}
        {renderTextField('general.whatsappNumber', {
          dir: 'ltr',
          placeholder: '+20 100 000 0000',
        })}
        {renderTextField('general.officialWebsite', {
          type: 'url',
          dir: 'ltr',
          placeholder: 'https://taboor.app',
        })}
      </SettingsGroup>

      <SettingsGroup
        title={t('general.groups.social.title')}
        description={t('general.groups.social.description')}
        divided
      >
        {renderTextField('general.facebookUrl', {
          type: 'url',
          dir: 'ltr',
          placeholder: 'https://facebook.com/...',
        })}
        {renderTextField('general.instagramUrl', {
          type: 'url',
          dir: 'ltr',
          placeholder: 'https://instagram.com/...',
        })}
        {renderTextField('general.linkedinUrl', {
          type: 'url',
          dir: 'ltr',
          placeholder: 'https://linkedin.com/company/...',
        })}
        {renderTextField('general.xUrl', {
          type: 'url',
          dir: 'ltr',
          placeholder: 'https://x.com/...',
        })}
        {renderTextField('general.youtubeUrl', {
          type: 'url',
          dir: 'ltr',
          placeholder: 'https://youtube.com/@...',
        })}
        {renderTextField('general.tiktokUrl', {
          type: 'url',
          dir: 'ltr',
          placeholder: 'https://tiktok.com/@...',
        })}
      </SettingsGroup>

      <SettingsGroup
        title={t('general.groups.company.title')}
        description={t('general.groups.company.description')}
        divided
      >
        {renderTextField('general.companyAddressEn', {
          multiline: true,
          dir: 'ltr',
        })}
        {renderTextField('general.companyAddressAr', {
          multiline: true,
          dir: 'rtl',
        })}
        {renderTextField('general.copyrightTextEn', { dir: 'ltr' })}
        {renderTextField('general.copyrightTextAr', { dir: 'rtl' })}
      </SettingsGroup>
    </div>
  )
}

function AssetUploadRow({
  kind,
  item,
  previewSrc,
  isStaged,
  isRemoved,
  hasCustomValue,
  error,
  onStaged,
  onRemove,
}: {
  kind: BrandingAssetKind
  item: PlatformSettingItem
  previewSrc: string | null
  isStaged: boolean
  isRemoved: boolean
  hasCustomValue: boolean
  error: string | null
  onStaged: (stagingAssetId: string, previewUrl: string) => void
  onRemove: () => void
}) {
  const { t } = useTranslation('platformSettings')
  const fileInputRef = useRef<HTMLInputElement | null>(null)
  const [isUploading, setIsUploading] = useState(false)
  const [progress, setProgress] = useState(0)
  const [uploadError, setUploadError] = useState<string | null>(null)

  const accept =
    kind === 'favicon' ? '.png,.webp,.ico' : '.png,.webp'

  const handleFileChange = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0]
    e.target.value = ''
    if (!file) return

    setUploadError(null)
    setIsUploading(true)
    setProgress(15)

    try {
      const res = await platformSettingsApi.stageBrandingAsset(
        kind,
        file,
        setProgress,
      )
      let localPreviewUrl = res.previewUrl
      try {
        if (typeof URL !== 'undefined' && typeof URL.createObjectURL === 'function') {
          const objectUrl = URL.createObjectURL(file)
          if (objectUrl) localPreviewUrl = objectUrl
        }
      } catch {
        // Fallback to server preview URL in non-browser test environments
      }
      onStaged(res.stagingAssetId, localPreviewUrl)
      toast.add({ title: t('general.assets.uploadSuccess'), type: 'success' })
    } catch (err) {
      const msg = isAxiosError(err)
        ? (err.response?.data?.message as string | undefined) ||
          t('general.assets.uploadFailed')
        : t('general.assets.uploadFailed')
      setUploadError(msg)
      toast.add({ title: msg, type: 'error' })
    } finally {
      setIsUploading(false)
      setProgress(0)
    }
  }

  const surfaceClass =
    kind === 'darkLogo'
      ? 'bg-[#0B4C56] text-white border-[#159F99]/40'
      : 'bg-[#FCFBFA] text-foreground border-border/80'

  return (
    <SettingsRow
      title={item.title}
      htmlFor={item.key}
      description={item.description}
      error={uploadError ?? error}
    >
      <div className="w-full sm:w-80 space-y-2.5">
        <div
          className={`flex items-center justify-between gap-3 rounded-lg border px-3 py-2.5 ${surfaceClass}`}
        >
          <div className="flex items-center gap-2.5 min-w-0">
            {previewSrc ? (
              <img
                src={previewSrc}
                alt={item.title}
                className={
                  kind === 'favicon'
                    ? 'h-5 w-5 shrink-0 rounded object-contain'
                    : 'h-9 max-w-[140px] shrink-0 rounded object-contain'
                }
              />
            ) : (
              <div className="flex h-8 w-8 shrink-0 items-center justify-center rounded bg-muted/20">
                <ImageIcon className="h-4 w-4 opacity-70" />
              </div>
            )}
            <span className="truncate text-xs opacity-90">
              {isStaged
                ? t('general.assets.unsavedPreview')
                : isRemoved
                  ? t('general.assets.willRestoreDefault')
                  : hasCustomValue
                    ? t('general.assets.publishedCustom')
                    : t('general.assets.bundledDefault')}
            </span>
          </div>

          {(isStaged || isRemoved) && (
            <Badge variant="secondary" className="shrink-0 text-[10px]">
              {t('general.assets.draftBadge')}
            </Badge>
          )}
        </div>

        {isUploading && (
          <div className="space-y-1">
            <div className="h-1.5 w-full overflow-hidden rounded-full bg-muted">
              <div
                className="h-full bg-primary transition-all"
                style={{ width: `${progress}%` }}
              />
            </div>
            <p className="text-[11px] text-muted-foreground">
              {t('general.assets.uploading', { percent: progress })}
            </p>
          </div>
        )}

        <input
          ref={fileInputRef}
          id={item.key}
          type="file"
          accept={accept}
          className="hidden"
          disabled={!item.isEditable || isUploading}
          onChange={(e) => void handleFileChange(e)}
        />

        {item.isEditable && (
          <div className="flex flex-wrap items-center gap-2">
            <Button
              type="button"
              variant="outline"
              size="sm"
              disabled={isUploading}
              onClick={() => fileInputRef.current?.click()}
            >
              <UploadIcon className="me-1.5 h-3.5 w-3.5" />
              {hasCustomValue
                ? t('general.assets.replace')
                : t('general.assets.upload')}
            </Button>

            {hasCustomValue && (
              <Button
                type="button"
                variant="ghost"
                size="sm"
                disabled={isUploading}
                onClick={onRemove}
              >
                <Trash2Icon className="me-1.5 h-3.5 w-3.5 text-destructive" />
                {t('general.assets.remove')}
              </Button>
            )}
          </div>
        )}
      </div>
    </SettingsRow>
  )
}

export { Building2Icon, GlobeIcon, MailIcon, Share2Icon }
