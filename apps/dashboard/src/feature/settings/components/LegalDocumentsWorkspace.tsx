import { useEffect, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import {
  CheckCircle2Icon,
  EyeIcon,
  FileTextIcon,
  HistoryIcon,
  InfoIcon,
  RotateCcwIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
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
import {
  fromLocalDateTimeInput,
  getSettingsErrorMessage,
  toLocalDateTimeInput,
} from '../utils/platform-settings-config'
import { platformSettingsApi } from '../api/platform-settings-api'
import {
  platformSettingsKeys,
  useLegalDocumentDetail,
  useLegalDocumentHistory,
  useLegalDocuments,
} from '../hooks/use-platform-settings'
import { usePublicLocalization } from '../hooks/use-public-localization'
import { PlatformTimeZoneGuardNotice } from './PlatformTimeZoneGuardNotice'
import type {
  LegalDocumentCategory,
  LegalRevisionType,
} from '../types/platform-settings.types'

interface LegalDocumentsWorkspaceProps {
  canManage: boolean
  canPublish: boolean
  canRestore: boolean
}

export function LegalDocumentsWorkspace({
  canManage,
  canPublish,
  canRestore,
}: LegalDocumentsWorkspaceProps) {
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
  const listQuery = useLegalDocuments(true)

  const [selectedCategory, setSelectedCategory] =
    useState<LegalDocumentCategory>('TermsOfService')
  const detailQuery = useLegalDocumentDetail(selectedCategory)
  const historyQuery = useLegalDocumentHistory(selectedCategory, true)

  const [titleEn, setTitleEn] = useState('')
  const [titleAr, setTitleAr] = useState('')
  const [htmlEn, setHtmlEn] = useState('')
  const [htmlAr, setHtmlAr] = useState('')
  const [revisionType, setRevisionType] = useState<LegalRevisionType>('Minor')
  const [effectiveAt, setEffectiveAt] = useState('')
  const [summary, setSummary] = useState('')
  const [previewLang, setPreviewLang] = useState<'en' | 'ar' | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    const d = detailQuery.data
    if (!d) return
    setTitleEn(d.draftTitleEn ?? d.activeVersion?.titleEn ?? '')
    setTitleAr(d.draftTitleAr ?? d.activeVersion?.titleAr ?? '')
    setHtmlEn(d.draftHtmlEn ?? d.activeVersion?.htmlEn ?? '')
    setHtmlAr(d.draftHtmlAr ?? d.activeVersion?.htmlAr ?? '')
    setRevisionType(d.draftRevisionType)
    setEffectiveAt(
      !isLoaded
        ? ''
        : toLocalDateTimeInput(d.draftEffectiveAtUtc, activeTimeZone),
    )
    setSummary(d.draftSummary ?? '')
  }, [detailQuery.data, activeTimeZone, isLoaded])

  const refreshAll = async () => {
    await queryClient.invalidateQueries({ queryKey: platformSettingsKeys.all })
  }

  const handleSaveDraft = async () => {
    if (!detailQuery.data || !isLoaded) return
    const parsedEffectiveAt = effectiveAt
      ? fromLocalDateTimeInput(effectiveAt, activeTimeZone)
      : null
    if (effectiveAt && !parsedEffectiveAt) {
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
      await platformSettingsApi.saveLegalDraft(selectedCategory, {
        titleEn,
        titleAr,
        htmlEn,
        htmlAr,
        revisionType,
        effectiveAtUtc: parsedEffectiveAt,
        summary: summary || null,
        expectedConcurrencyStamp: detailQuery.data.concurrencyStamp,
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

  const handlePublish = async () => {
    if (!detailQuery.data) return
    setBusy(true)
    try {
      await platformSettingsApi.publishLegalDocument(
        selectedCategory,
        detailQuery.data.concurrencyStamp,
      )
      await refreshAll()
      toast.add({ title: t('legal.messages.published'), type: 'success' })
    } catch (err) {
      toast.add({
        title: getSettingsErrorMessage(err, t('messages.saveError')),
        type: 'error',
      })
    } finally {
      setBusy(false)
    }
  }

  const handleRestoreVersion = async (versionId: string) => {
    if (!detailQuery.data) return
    setBusy(true)
    try {
      await platformSettingsApi.restoreLegalVersionToDraft(
        selectedCategory,
        versionId,
        detailQuery.data.concurrencyStamp,
      )
      await refreshAll()
      toast.add({ title: t('legal.messages.restored'), type: 'success' })
    } catch {
      toast.add({ title: t('messages.saveError'), type: 'error' })
    } finally {
      setBusy(false)
    }
  }

  const summaries = listQuery.data ?? []
  const detail = detailQuery.data
  const versions = historyQuery.data ?? []

  return (
    <div className="space-y-5">
      <PlatformTimeZoneGuardNotice
        isError={isLocalizationError}
        isLoaded={isLoaded}
        isRetrying={isLocalizationFetching}
        onRetry={() => void refetchLocalization()}
      />
      <SettingsGroup
        title={t('legal.categories.title')}
        description={t('legal.categories.description')}
      >
        <div className="grid gap-2 p-4 sm:grid-cols-2 lg:grid-cols-3">
          {summaries.map((item) => (
            <button
              key={item.category}
              type="button"
              onClick={() => setSelectedCategory(item.category)}
              className={`flex flex-col gap-1 rounded-lg border p-3 text-start transition-colors ${
                selectedCategory === item.category
                  ? 'border-primary bg-primary/5'
                  : 'border-border/70 hover:bg-muted/40'
              }`}
            >
              <div className="flex items-center justify-between gap-2">
                <span className="flex items-center gap-1.5 text-xs font-medium">
                  <FileTextIcon className="size-3.5 text-primary" />
                  {t(`legal.categoryNames.${item.category}`)}
                </span>
                <Badge variant={item.activeVersionNumber ? 'default' : 'outline'} className="text-[10px]">
                  {item.activeVersionNumber
                    ? `v${item.activeVersionNumber}`
                    : t('legal.status.unpublished')}
                </Badge>
              </div>
              <span className="text-[11px] text-muted-foreground truncate">
                {item.publicUrlPath}
              </span>
            </button>
          ))}
        </div>
      </SettingsGroup>

      {detail && (
        <SettingsGroup
          title={t(`legal.categoryNames.${detail.category}`)}
          description={detail.legalReviewNotice}
        >
          <div className="space-y-4 p-5">
            <div className="flex flex-wrap items-center gap-2 rounded-lg border border-amber-500/30 bg-amber-500/10 p-3 text-xs text-amber-900 dark:text-amber-200">
              <InfoIcon className="size-4 shrink-0" />
              <span>{detail.legalReviewNotice}</span>
            </div>

            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="legal-title-en">
                  {t('legal.fields.titleEn')}
                </label>
                <Input
                  id="legal-title-en"
                  value={titleEn}
                  onChange={(e) => setTitleEn(e.target.value)}
                  disabled={!canManage}
                />
              </div>
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="legal-title-ar">
                  {t('legal.fields.titleAr')}
                </label>
                <Input
                  id="legal-title-ar"
                  dir="rtl"
                  value={titleAr}
                  onChange={(e) => setTitleAr(e.target.value)}
                  disabled={!canManage}
                />
              </div>
            </div>

            <div className="grid gap-4 sm:grid-cols-2">
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="legal-html-en">
                  {t('legal.fields.htmlEn')}
                </label>
                <Textarea
                  id="legal-html-en"
                  rows={6}
                  value={htmlEn}
                  onChange={(e) => setHtmlEn(e.target.value)}
                  disabled={!canManage}
                />
              </div>
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="legal-html-ar">
                  {t('legal.fields.htmlAr')}
                </label>
                <Textarea
                  id="legal-html-ar"
                  dir="rtl"
                  rows={6}
                  value={htmlAr}
                  onChange={(e) => setHtmlAr(e.target.value)}
                  disabled={!canManage}
                />
              </div>
            </div>

            <div className="grid gap-4 sm:grid-cols-3">
              <div className="space-y-1.5">
                <label className="text-xs font-medium">
                  {t('legal.fields.revisionType')}
                </label>
                <Select
                  value={revisionType}
                  onValueChange={(v) => setRevisionType(v as LegalRevisionType)}
                  disabled={!canManage}
                >
                  <SelectTrigger>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="Minor">{t('legal.revision.Minor')}</SelectItem>
                    <SelectItem value="Major">{t('legal.revision.Major')}</SelectItem>
                  </SelectContent>
                </Select>
              </div>
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="legal-effective">
                  {t('legal.fields.effectiveAt')} ({activeTimeZone})
                </label>
                <Input
                  id="legal-effective"
                  type="datetime-local"
                  value={effectiveAt}
                  onChange={(e) => setEffectiveAt(e.target.value)}
                  disabled={!canManage || !isLoaded}
                />
              </div>
              <div className="space-y-1.5">
                <label className="text-xs font-medium" htmlFor="legal-summary">
                  {t('legal.fields.summary')}
                </label>
                <Input
                  id="legal-summary"
                  value={summary}
                  onChange={(e) => setSummary(e.target.value)}
                  disabled={!canManage}
                />
              </div>
            </div>

            {previewLang && (
              <div className="space-y-2 rounded-lg border border-border p-3">
                <div className="text-xs font-medium">
                  {previewLang === 'ar' ? titleAr : titleEn}
                </div>
                <iframe
                  title="Legal Document Safe Preview"
                  sandbox=""
                  className="h-48 w-full rounded border border-border/60 bg-background"
                  srcDoc={`<!doctype html><html dir="${previewLang === 'ar' ? 'rtl' : 'ltr'}"><body style="font-family:sans-serif;padding:12px;font-size:13px;">${previewLang === 'ar' ? htmlAr : htmlEn}</body></html>`}
                />
              </div>
            )}

            <div className="flex flex-wrap items-center gap-2">
              {canManage && (
                <Button
                  type="button"
                  size="sm"
                  disabled={busy || !isLoaded}
                  onClick={() => void handleSaveDraft()}
                >
                  {t('legal.actions.saveDraft')}
                </Button>
              )}
              <Button
                type="button"
                size="sm"
                variant="outline"
                onClick={() => setPreviewLang((p) => (p === 'en' ? 'ar' : p === 'ar' ? null : 'en'))}
              >
                <EyeIcon className="me-1.5 size-3.5" />
                {t('legal.actions.preview')}
              </Button>
              {canPublish && (
                <Button
                  type="button"
                  size="sm"
                  variant="default"
                  disabled={busy}
                  onClick={() => void handlePublish()}
                >
                  <CheckCircle2Icon className="me-1.5 size-3.5" />
                  {t('legal.actions.publish')}
                </Button>
              )}
            </div>
          </div>
        </SettingsGroup>
      )}

      {versions.length > 0 && (
        <SettingsGroup
          title={t('legal.history.title')}
          description={t('legal.history.description')}
        >
          <div className="divide-y divide-border/60">
            {versions.map((ver) => (
              <div
                key={ver.id}
                className="flex flex-col gap-2 px-5 py-3 text-xs sm:flex-row sm:items-center sm:justify-between"
              >
                <div className="space-y-0.5">
                  <div className="flex items-center gap-2">
                    <HistoryIcon className="size-3.5 text-muted-foreground" />
                    <span className="font-medium">v{ver.versionNumber}</span>
                    <Badge variant={ver.requiresRenewedAcceptance ? 'destructive' : 'secondary'} className="text-[10px]">
                      {t(`legal.revision.${ver.revisionType}`)}
                    </Badge>
                    <span className="text-muted-foreground">
                      {t('legal.labels.acceptances')}: {ver.acceptanceCount}
                    </span>
                  </div>
                  <p className="text-muted-foreground">
                    {formatPlatformDateTime(ver.publishedAtUtc, i18n.language)}
                    {ver.summary ? ` · ${ver.summary}` : ''}
                  </p>
                </div>
                {canRestore && (
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    disabled={busy}
                    onClick={() => void handleRestoreVersion(ver.id)}
                  >
                    <RotateCcwIcon className="me-1.5 size-3.5" />
                    {t('legal.actions.restoreDraft')}
                  </Button>
                )}
              </div>
            ))}
          </div>
        </SettingsGroup>
      )}
    </div>
  )
}
