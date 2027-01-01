import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { isAxiosError } from 'axios'
import {
  AlertCircleIcon,
  AlertTriangleIcon,
  ArrowLeftIcon,
  CheckCircle2Icon,
  Code2Icon,
  EyeIcon,
  HistoryIcon,
  LayersIcon,
  Redo2Icon,
  RotateCcwIcon,
  SaveIcon,
  SendIcon,
  ShieldCheckIcon,
  Undo2Icon,
  UploadCloudIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from '#/components/ui/alert-dialog'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
import { toast } from '#/components/ui/toast'
import { platformSettingsApi } from '../../api/platform-settings-api'
import {
  useActivateEmailTemplateBundledDefault,
  useEmailTemplateDetail,
  usePublishEmailTemplate,
  useRestoreEmailTemplateDefaultToDraft,
  useSaveEmailTemplateDraft,
} from '../../hooks/use-platform-settings'
import type { EmailTemplatePreview } from '../../types/platform-settings.types'
import { EmailLivePreviewFrame } from './EmailLivePreviewFrame'
import { EmailMonacoEditor } from './EmailMonacoEditor'
import { EmailTemplateHistoryDialog } from './EmailTemplateHistoryDialog'
import {
  EmailVisualBlockEditor,
  blocksToEmailHtml,
  createDefaultBlocksForTemplate,
  parseVisualBlocks,
  serializeVisualBlocks,
} from './EmailVisualBlockEditor'
import type { EmailVisualBlock } from './EmailVisualBlockEditor'
import { SendTestEmailDialog } from './SendTestEmailDialog'

interface EmailTemplateEditorWorkspaceProps {
  templateKey: string
  canEdit: boolean
  canPublish: boolean
  canViewHistory: boolean
  canRestoreVersion: boolean
  canRestoreDefault: boolean
  canSendTest: boolean
  onBack: () => void
}

interface EditorSnapshot {
  subjectEn: string
  htmlEn: string
  blocksEn: EmailVisualBlock[] | null
  sourceOnlyEn: boolean
  subjectAr: string
  htmlAr: string
  blocksAr: EmailVisualBlock[] | null
  sourceOnlyAr: boolean
}

export function EmailTemplateEditorWorkspace({
  templateKey,
  canEdit,
  canPublish,
  canViewHistory,
  canRestoreVersion,
  canRestoreDefault,
  canSendTest,
  onBack,
}: EmailTemplateEditorWorkspaceProps) {
  const { t } = useTranslation('platformSettings')
  const detailQuery = useEmailTemplateDetail(templateKey)
  const detail = detailQuery.data

  const saveDraftMutation = useSaveEmailTemplateDraft(templateKey)
  const publishMutation = usePublishEmailTemplate(templateKey)
  const restoreDefaultDraftMutation =
    useRestoreEmailTemplateDefaultToDraft(templateKey)
  const activateDefaultMutation =
    useActivateEmailTemplateBundledDefault(templateKey)

  const [language, setLanguage] = useState<'en' | 'ar'>('en')
  const [editorMode, setEditorMode] = useState<'visual' | 'source' | 'split'>(
    'split',
  )
  const [previewSourceMode, setPreviewSourceMode] = useState<
    'draft' | 'published' | 'default'
  >('draft')

  const [state, setState] = useState<EditorSnapshot>({
    subjectEn: '',
    htmlEn: '',
    blocksEn: null,
    sourceOnlyEn: true,
    subjectAr: '',
    htmlAr: '',
    blocksAr: null,
    sourceOnlyAr: true,
  })
  const [undoStack, setUndoStack] = useState<EditorSnapshot[]>([])
  const [redoStack, setRedoStack] = useState<EditorSnapshot[]>([])
  const [isDirty, setIsDirty] = useState(false)

  const [preview, setPreview] = useState<EmailTemplatePreview | null>(null)
  const [previewLoading, setPreviewLoading] = useState(false)
  const [previewError, setPreviewError] = useState<string | null>(null)

  const [publishOpen, setPublishOpen] = useState(false)
  const [publicationNote, setPublicationNote] = useState('')
  const [historyOpen, setHistoryOpen] = useState(false)
  const [testOpen, setTestOpen] = useState(false)
  const [activateDefaultOpen, setActivateDefaultOpen] = useState(false)

  const insertMonacoRef = useRef<((snippet: string) => void) | null>(null)
  const revealMonacoRef = useRef<
    ((lineNumber: number, columnNumber?: number) => void) | null
  >(null)
  const previewSeqRef = useRef(0)

  const handleRevealDiagnostic = (
    lineNumber?: number | null,
    columnNumber?: number | null,
  ) => {
    if (editorMode === 'visual') {
      setEditorMode('source')
    }
    const targetLine = lineNumber ?? 1
    const targetCol = columnNumber ?? 1
    window.setTimeout(() => {
      revealMonacoRef.current?.(targetLine, targetCol)
    }, 60)
  }

  // Hydrate editor state from Draft -> Published -> Bundled Default
  useEffect(() => {
    if (!detail) return
    const srcSubjectEn =
      detail.draft?.subjectEn ??
      detail.published?.subjectEn ??
      detail.defaultSubjectEn
    const srcHtmlEn =
      detail.draft?.htmlEn ?? detail.published?.htmlEn ?? detail.defaultHtmlEn
    const parsedEn =
      parseVisualBlocks(
        detail.draft?.visualBlocksEnJson ?? detail.published?.visualBlocksEnJson,
      ) ??
      (detail.draft === null && detail.published === null
        ? createDefaultBlocksForTemplate(detail.templateKey, 'en')
        : null)

    const srcSubjectAr =
      detail.draft?.subjectAr ??
      detail.published?.subjectAr ??
      detail.defaultSubjectAr
    const srcHtmlAr =
      detail.draft?.htmlAr ?? detail.published?.htmlAr ?? detail.defaultHtmlAr
    const parsedAr =
      parseVisualBlocks(
        detail.draft?.visualBlocksArJson ?? detail.published?.visualBlocksArJson,
      ) ??
      (detail.draft === null && detail.published === null
        ? createDefaultBlocksForTemplate(detail.templateKey, 'ar')
        : null)

    const initial: EditorSnapshot = {
      subjectEn: srcSubjectEn,
      htmlEn: srcHtmlEn,
      blocksEn: parsedEn,
      sourceOnlyEn: parsedEn === null,
      subjectAr: srcSubjectAr,
      htmlAr: srcHtmlAr,
      blocksAr: parsedAr,
      sourceOnlyAr: parsedAr === null,
    }
    setState(initial)
    setUndoStack([])
    setRedoStack([])
    setIsDirty(false)
  }, [detail])

  const commitChange = useCallback((updater: (prev: EditorSnapshot) => EditorSnapshot) => {
    setState((prev) => {
      const next = updater(prev)
      setUndoStack((u) => [...u.slice(-24), prev])
      setRedoStack([])
      setIsDirty(true)
      return next
    })
  }, [])

  const handleUndo = () => {
    if (undoStack.length === 0) return
    const prev = undoStack[undoStack.length - 1]
    setUndoStack((u) => u.slice(0, -1))
    setRedoStack((r) => [...r, state])
    setState(prev)
    setIsDirty(true)
  }

  const handleRedo = () => {
    if (redoStack.length === 0) return
    const next = redoStack[redoStack.length - 1]
    setRedoStack((r) => r.slice(0, -1))
    setUndoStack((u) => [...u, state])
    setState(next)
    setIsDirty(true)
  }

  const activeSubject = language === 'ar' ? state.subjectAr : state.subjectEn
  const activeHtml = language === 'ar' ? state.htmlAr : state.htmlEn
  const activeBlocks = language === 'ar' ? state.blocksAr : state.blocksEn
  const activeSourceOnly =
    language === 'ar' ? state.sourceOnlyAr : state.sourceOnlyEn

  // Debounced live preview using authoritative backend renderer
  useEffect(() => {
    if (!detail) return
    const seq = ++previewSeqRef.current
    const timer = window.setTimeout(async () => {
      setPreviewLoading(true)
      setPreviewError(null)
      try {
        const res = await platformSettingsApi.previewEmailTemplate(
          detail.templateKey,
          {
            language,
            sourceMode: previewSourceMode,
            draftSubject: previewSourceMode === 'draft' ? activeSubject : null,
            draftHtml: previewSourceMode === 'draft' ? activeHtml : null,
          },
        )
        if (previewSeqRef.current === seq) {
          setPreview(res)
        }
      } catch {
        if (previewSeqRef.current === seq) {
          setPreviewError(t('email.preview.renderError'))
        }
      } finally {
        if (previewSeqRef.current === seq) {
          setPreviewLoading(false)
        }
      }
    }, 350)

    return () => window.clearTimeout(timer)
  }, [
    activeHtml,
    activeSubject,
    detail,
    language,
    previewSourceMode,
    t,
  ])

  const validation = preview?.validation ?? null
  const hasErrors = (validation?.errors.length ?? 0) > 0

  const handleSaveDraft = async () => {
    if (!detail) return
    try {
      await saveDraftMutation.mutateAsync({
        subjectEn: state.subjectEn,
        htmlEn: state.htmlEn,
        visualBlocksEnJson: state.blocksEn
          ? serializeVisualBlocks(state.blocksEn)
          : null,
        subjectAr: state.subjectAr,
        htmlAr: state.htmlAr,
        visualBlocksArJson: state.blocksAr
          ? serializeVisualBlocks(state.blocksAr)
          : null,
        expectedConcurrencyStamp: detail.draft?.concurrencyStamp ?? null,
      })
      setIsDirty(false)
      toast.add({ title: t('email.editor.draftSaved'), type: 'success' })
    } catch (error) {
      if (isAxiosError(error) && error.response?.status === 409) {
        toast.add({ title: t('messages.conflictError'), type: 'error' })
        void detailQuery.refetch()
        return
      }
      toast.add({ title: t('email.editor.saveRejected'), type: 'error' })
    }
  }

  const handlePublish = async () => {
    if (!detail) return
    let stamp = detail.draft?.concurrencyStamp
    try {
      if (isDirty || !stamp) {
        const saved = await saveDraftMutation.mutateAsync({
          subjectEn: state.subjectEn,
          htmlEn: state.htmlEn,
          visualBlocksEnJson: state.blocksEn
            ? serializeVisualBlocks(state.blocksEn)
            : null,
          subjectAr: state.subjectAr,
          htmlAr: state.htmlAr,
          visualBlocksArJson: state.blocksAr
            ? serializeVisualBlocks(state.blocksAr)
            : null,
          expectedConcurrencyStamp: stamp ?? null,
        })
        stamp = saved.draft?.concurrencyStamp
      }

      if (!stamp) return
      await publishMutation.mutateAsync({
        expectedDraftConcurrencyStamp: stamp,
        publicationNote: publicationNote.trim() || null,
      })
      setPublishOpen(false)
      setPublicationNote('')
      setIsDirty(false)
      toast.add({ title: t('email.editor.publishedToast'), type: 'success' })
    } catch (error) {
      if (isAxiosError(error) && error.response?.status === 409) {
        toast.add({ title: t('messages.conflictError'), type: 'error' })
        void detailQuery.refetch()
        return
      }
      toast.add({ title: t('email.editor.publishRejected'), type: 'error' })
    }
  }

  const handleRestoreDefaultToDraft = async () => {
    if (!detail) return
    try {
      await restoreDefaultDraftMutation.mutateAsync(
        detail.draft?.concurrencyStamp ?? null,
      )
      toast.add({ title: t('email.editor.defaultLoadedToDraft'), type: 'success' })
    } catch {
      toast.add({ title: t('messages.conflictError'), type: 'error' })
    }
  }

  const handleActivateBundledDefault = async () => {
    if (!detail) return
    try {
      await activateDefaultMutation.mutateAsync({
        expectedTemplateConcurrencyStamp: null,
        reason: 'Restored bundled default template',
      })
      setActivateDefaultOpen(false)
      toast.add({ title: t('email.editor.defaultActivated'), type: 'success' })
    } catch {
      toast.add({ title: t('messages.saveError'), type: 'error' })
    }
  }

  const insertVariable = (varName: string) => {
    const token = `{{${varName}}}`
    if (editorMode !== 'visual' && insertMonacoRef.current) {
      insertMonacoRef.current(token)
      return
    }
    commitChange((prev) =>
      language === 'ar'
        ? { ...prev, htmlAr: `${prev.htmlAr}${token}`, sourceOnlyAr: true }
        : { ...prev, htmlEn: `${prev.htmlEn}${token}`, sourceOnlyEn: true },
    )
  }

  const statusBadgeVariant = useMemo(() => {
    if (detail?.effectiveStatus === 'Published') return 'default'
    if (detail?.effectiveStatus === 'Draft') return 'secondary'
    return 'outline'
  }, [detail?.effectiveStatus])

  if (detailQuery.isLoading || !detail) {
    return (
      <div className="rounded-xl border border-border/80 bg-card p-8 text-center text-sm text-muted-foreground">
        {t('states.loading')}
      </div>
    )
  }

  return (
    <div className="space-y-4">
      {/* Header */}
      <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-border/80 bg-card p-4">
        <div className="flex min-w-0 items-start gap-3">
          <Button type="button" variant="outline" size="sm" onClick={onBack}>
            <ArrowLeftIcon className="me-1.5 size-3.5 rtl:rotate-180" />
            {t('email.editor.backToCatalog')}
          </Button>
          <div className="min-w-0">
            <div className="flex flex-wrap items-center gap-2">
              <h3 className="text-base font-semibold text-foreground">
                {detail.title}
              </h3>
              <Badge variant={statusBadgeVariant}>
                {t(`email.preview.source.${detail.effectiveStatus.toLowerCase()}`)}
              </Badge>
              {detail.published && (
                <Badge variant="outline">
                  v{detail.published.versionNumber}
                </Badge>
              )}
              {detail.isSecurityCritical && (
                <Badge variant="secondary" className="gap-1 text-[11px]">
                  <ShieldCheckIcon className="size-3" />
                  {t('email.badges.securityCritical')}
                </Badge>
              )}
              {isDirty && (
                <Badge
                  variant="outline"
                  className="border-amber-500/40 bg-amber-500/10 text-amber-700"
                >
                  {t('actions.unsavedChanges')}
                </Badge>
              )}
            </div>
            <p className="mt-0.5 text-xs text-muted-foreground break-words">
              {detail.description} ·{' '}
              <span className="font-mono text-[11px] break-all" dir="ltr">
                {detail.templateKey}
              </span>
            </p>
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          {canViewHistory && (
            <Button
              type="button"
              size="sm"
              variant="outline"
              onClick={() => setHistoryOpen(true)}
            >
              <HistoryIcon className="me-1.5 size-3.5" />
              {t('email.editor.versionHistory')}
            </Button>
          )}
          {canSendTest && (
            <Button
              type="button"
              size="sm"
              variant="outline"
              onClick={() => setTestOpen(true)}
            >
              <SendIcon className="me-1.5 size-3.5" />
              {t('email.editor.sendTest')}
            </Button>
          )}
          {canEdit && (
            <Button
              type="button"
              size="sm"
              variant="outline"
              disabled={saveDraftMutation.isPending || hasErrors}
              onClick={() => void handleSaveDraft()}
            >
              <SaveIcon className="me-1.5 size-3.5" />
              {t('email.editor.saveDraft')}
            </Button>
          )}
          {canPublish && (
            <Button
              type="button"
              size="sm"
              disabled={publishMutation.isPending || hasErrors}
              onClick={() => setPublishOpen(true)}
            >
              <UploadCloudIcon className="me-1.5 size-3.5" />
              {t('email.editor.publish')}
            </Button>
          )}
        </div>
      </div>

      {/* Toolbar */}
      <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-border/80 bg-card px-4 py-2.5">
        <div className="flex flex-wrap items-center gap-2">
          <div className="flex items-center rounded-lg border border-border/70 p-0.5">
            <Button
              type="button"
              size="xs"
              variant={language === 'en' ? 'default' : 'ghost'}
              onClick={() => setLanguage('en')}
            >
              English (LTR)
            </Button>
            <Button
              type="button"
              size="xs"
              variant={language === 'ar' ? 'default' : 'ghost'}
              onClick={() => setLanguage('ar')}
            >
              العربية (RTL)
            </Button>
          </div>

          <div className="flex items-center rounded-lg border border-border/70 p-0.5">
            <Button
              type="button"
              size="xs"
              variant={editorMode === 'visual' ? 'secondary' : 'ghost'}
              onClick={() => setEditorMode('visual')}
            >
              <LayersIcon className="me-1 size-3.5" />
              {t('email.editor.modes.visual')}
            </Button>
            <Button
              type="button"
              size="xs"
              variant={editorMode === 'source' ? 'secondary' : 'ghost'}
              onClick={() => setEditorMode('source')}
            >
              <Code2Icon className="me-1 size-3.5" />
              {t('email.editor.modes.source')}
            </Button>
            <Button
              type="button"
              size="xs"
              variant={editorMode === 'split' ? 'secondary' : 'ghost'}
              onClick={() => setEditorMode('split')}
            >
              <EyeIcon className="me-1 size-3.5" />
              {t('email.editor.modes.split')}
            </Button>
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-1.5">
          <Button
            type="button"
            size="xs"
            variant="ghost"
            disabled={undoStack.length === 0}
            onClick={handleUndo}
            aria-label={t('email.editor.undo')}
          >
            <Undo2Icon className="size-3.5" />
          </Button>
          <Button
            type="button"
            size="xs"
            variant="ghost"
            disabled={redoStack.length === 0}
            onClick={handleRedo}
            aria-label={t('email.editor.redo')}
          >
            <Redo2Icon className="size-3.5" />
          </Button>
          {canEdit && (
            <Button
              type="button"
              size="xs"
              variant="outline"
              disabled={restoreDefaultDraftMutation.isPending}
              onClick={() => void handleRestoreDefaultToDraft()}
            >
              <RotateCcwIcon className="me-1 size-3.5" />
              {t('email.editor.loadDefaultToDraft')}
            </Button>
          )}
          {canRestoreDefault && detail.published && (
            <Button
              type="button"
              size="xs"
              variant="outline"
              onClick={() => setActivateDefaultOpen(true)}
            >
              {t('email.editor.activateBundledDefault')}
            </Button>
          )}
        </div>
      </div>

      {/* Subject input */}
      <div className="rounded-xl border border-border/80 bg-card p-3.5 space-y-1.5">
        <label
          htmlFor="email-template-subject"
          className="text-xs font-medium text-foreground"
        >
          {t('email.editor.subjectLabel')} (
          {language === 'ar' ? 'العربية' : 'English'})
        </label>
        <Input
          id="email-template-subject"
          dir={language === 'ar' ? 'rtl' : 'ltr'}
          disabled={!canEdit}
          value={activeSubject}
          maxLength={200}
          onChange={(e) => {
            const val = e.target.value
            commitChange((prev) =>
              language === 'ar'
                ? { ...prev, subjectAr: val }
                : { ...prev, subjectEn: val },
            )
          }}
        />
      </div>

      {/* Main Editor + Preview + Diagnostics/Variables */}
      <div className="grid min-w-0 gap-4 2xl:grid-cols-[minmax(0,1fr)_280px]">
        <div
          className={`grid min-w-0 gap-4 ${
            editorMode === 'split' ? '2xl:grid-cols-2' : 'grid-cols-1'
          }`}
        >
          {editorMode !== 'source' && editorMode !== 'split' ? (
            <EmailVisualBlockEditor
              templateKey={detail.templateKey}
              language={language}
              blocks={activeBlocks}
              isSourceCustomized={activeSourceOnly}
              variables={detail.variables}
              disabled={!canEdit}
              onBlocksChange={(nextBlocks, generatedHtml) => {
                commitChange((prev) =>
                  language === 'ar'
                    ? {
                        ...prev,
                        blocksAr: nextBlocks,
                        htmlAr: generatedHtml,
                        sourceOnlyAr: false,
                      }
                    : {
                        ...prev,
                        blocksEn: nextBlocks,
                        htmlEn: generatedHtml,
                        sourceOnlyEn: false,
                      },
                )
              }}
              onConvertFromCustomSource={(nextBlocks, generatedHtml) => {
                commitChange((prev) =>
                  language === 'ar'
                    ? {
                        ...prev,
                        blocksAr: nextBlocks,
                        htmlAr: generatedHtml,
                        sourceOnlyAr: false,
                      }
                    : {
                        ...prev,
                        blocksEn: nextBlocks,
                        htmlEn: generatedHtml,
                        sourceOnlyEn: false,
                      },
                )
              }}
              onSwitchToSource={() => setEditorMode('source')}
            />
          ) : (
            <EmailMonacoEditor
              value={activeHtml}
              variables={detail.variables}
              issues={[
                ...(validation?.errors ?? []),
                ...(validation?.warnings ?? []),
              ]}
              readOnly={!canEdit}
              onChange={(val) => {
                commitChange((prev) =>
                  language === 'ar'
                    ? {
                        ...prev,
                        htmlAr: val,
                        sourceOnlyAr:
                          prev.blocksAr !== null
                            ? val !== blocksToEmailHtml(prev.blocksAr, 'ar')
                            : true,
                      }
                    : {
                        ...prev,
                        htmlEn: val,
                        sourceOnlyEn:
                          prev.blocksEn !== null
                            ? val !== blocksToEmailHtml(prev.blocksEn, 'en')
                            : true,
                      },
                )
              }}
              onEditorReady={(fn) => {
                insertMonacoRef.current = fn
              }}
              onRevealReady={(fn) => {
                revealMonacoRef.current = fn
              }}
            />
          )}

          {(editorMode === 'split' || editorMode === 'visual') && (
            <EmailLivePreviewFrame
              preview={preview}
              isLoading={previewLoading}
              error={previewError}
              sourceMode={previewSourceMode}
              onSourceModeChange={setPreviewSourceMode}
            />
          )}
        </div>

        {/* Right Variable Contract & Validation Panel */}
        <div className="min-w-0 space-y-4">
          <div className="rounded-xl border border-border/80 bg-card p-3.5 space-y-2.5">
            <div className="flex items-center justify-between">
              <span className="text-xs font-semibold text-foreground">
                {t('email.editor.validationTitle')}
              </span>
              {hasErrors ? (
                <Badge variant="destructive" className="text-[10px]">
                  {validation?.errors.length} {t('email.editor.errors')}
                </Badge>
              ) : (
                <Badge variant="default" className="gap-1 text-[10px]">
                  <CheckCircle2Icon className="size-3" />
                  {t('email.editor.valid')}
                </Badge>
              )}
            </div>

            {validation?.errors.map((err, i) => (
              <button
                key={`err-${i}`}
                type="button"
                onClick={() => handleRevealDiagnostic(err.lineNumber, err.columnNumber)}
                className="flex w-full items-start gap-2 rounded-lg border border-destructive/30 bg-destructive/10 p-2 text-start text-[11px] text-destructive transition-colors hover:bg-destructive/15"
              >
                <AlertCircleIcon className="mt-0.5 size-3.5 shrink-0" />
                <span className="flex-1">
                  {err.lineNumber ? (
                    <span className="me-1 font-mono font-semibold" dir="ltr">
                      L{err.lineNumber}:
                    </span>
                  ) : null}
                  {err.message}
                </span>
              </button>
            ))}

            {validation?.warnings.map((warn, i) => (
              <button
                key={`warn-${i}`}
                type="button"
                onClick={() => handleRevealDiagnostic(warn.lineNumber, warn.columnNumber)}
                className="flex w-full items-start gap-2 rounded-lg border border-amber-500/30 bg-amber-500/10 p-2 text-start text-[11px] text-amber-800 transition-colors hover:bg-amber-500/15 dark:text-amber-200"
              >
                <AlertTriangleIcon className="mt-0.5 size-3.5 shrink-0" />
                <span className="flex-1">
                  {warn.lineNumber ? (
                    <span className="me-1 font-mono font-semibold" dir="ltr">
                      L{warn.lineNumber}:
                    </span>
                  ) : null}
                  {warn.message}
                </span>
              </button>
            ))}
          </div>

          <div className="rounded-xl border border-border/80 bg-card p-3.5 space-y-2.5">
            <div className="text-xs font-semibold text-foreground">
              {t('email.editor.variablesTitle')}
            </div>
            <div className="space-y-2 max-h-[340px] overflow-y-auto pe-1">
              {detail.variables.map((v) => (
                <div
                  key={v.name}
                  className="rounded-lg border border-border/70 p-2 text-xs space-y-1"
                >
                  <div className="flex items-center justify-between gap-1.5">
                    <code className="font-mono text-[11px] font-semibold text-primary">
                      {`{{${v.name}}}`}
                    </code>
                    <div className="flex items-center gap-1">
                      <Badge
                        variant={v.required ? 'default' : 'secondary'}
                        className="text-[10px]"
                      >
                        {v.required
                          ? t('email.editor.required')
                          : t('email.editor.optional')}
                      </Badge>
                      {canEdit && (
                        <Button
                          type="button"
                          size="xs"
                          variant="ghost"
                          className="h-5 px-1.5 text-[10px]"
                          onClick={() => insertVariable(v.name)}
                        >
                          +
                        </Button>
                      )}
                    </div>
                  </div>
                  <p className="text-[11px] text-muted-foreground">
                    {v.description}
                  </p>
                </div>
              ))}
            </div>
          </div>
        </div>
      </div>

      {/* Publish Confirmation Dialog */}
      <AlertDialog open={publishOpen} onOpenChange={setPublishOpen}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>
              {t('email.publishDialog.title')}
            </AlertDialogTitle>
            <AlertDialogDescription>
              {t('email.publishDialog.description', {
                template: detail.title,
              })}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <div className="space-y-1.5 py-1">
            <label className="text-xs font-medium text-foreground">
              {t('email.publishDialog.noteLabel')}
            </label>
            <Input
              value={publicationNote}
              onChange={(e) => setPublicationNote(e.target.value)}
              placeholder={t('email.publishDialog.notePlaceholder')}
              maxLength={500}
            />
          </div>
          <AlertDialogFooter>
            <AlertDialogCancel>{t('actions.cancel')}</AlertDialogCancel>
            <AlertDialogAction onClick={() => void handlePublish()}>
              {t('email.editor.publish')}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>

      {/* Activate Bundled Default Confirmation Dialog */}
      <AlertDialog
        open={activateDefaultOpen}
        onOpenChange={setActivateDefaultOpen}
      >
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>
              {t('email.activateDefaultDialog.title')}
            </AlertDialogTitle>
            <AlertDialogDescription>
              {t('email.activateDefaultDialog.description', {
                template: detail.title,
              })}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>{t('actions.cancel')}</AlertDialogCancel>
            <AlertDialogAction onClick={() => void handleActivateBundledDefault()}>
              {t('email.editor.activateBundledDefault')}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>

      <EmailTemplateHistoryDialog
        open={historyOpen}
        onOpenChange={setHistoryOpen}
        templateKey={detail.templateKey}
        templateTitle={detail.title}
        currentHtmlEn={state.htmlEn}
        currentHtmlAr={state.htmlAr}
        draftConcurrencyStamp={detail.draft?.concurrencyStamp ?? null}
        canRestoreVersion={canRestoreVersion}
        onRestoredToDraft={() => void detailQuery.refetch()}
      />

      <SendTestEmailDialog
        open={testOpen}
        onOpenChange={setTestOpen}
        templateKey={detail.templateKey}
        templateTitle={detail.title}
        activeLanguage={language}
        draftSubjectEn={state.subjectEn}
        draftHtmlEn={state.htmlEn}
        draftSubjectAr={state.subjectAr}
        draftHtmlAr={state.htmlAr}
        hasPublished={Boolean(detail.published)}
      />
    </div>
  )
}
