import { useState } from 'react'
import { HistoryIcon, RotateCcwIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
import { formatPlatformDateTime } from '#/lib/platform-format'
import { platformSettingsApi } from '../../api/platform-settings-api'
import {
  useEmailTemplateHistory,
  useRestoreEmailTemplateVersion,
} from '../../hooks/use-platform-settings'
import type { EmailTemplateVersionDetail } from '../../types/platform-settings.types'
import { toast } from '#/components/ui/toast'
import { EmailMonacoDiffViewer } from './EmailMonacoEditor'

interface EmailTemplateHistoryDialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  templateKey: string
  templateTitle: string
  currentHtmlEn: string
  currentHtmlAr: string
  draftConcurrencyStamp: string | null
  canRestoreVersion: boolean
  onRestoredToDraft: () => void
}

export function EmailTemplateHistoryDialog({
  open,
  onOpenChange,
  templateKey,
  templateTitle,
  currentHtmlEn,
  currentHtmlAr,
  draftConcurrencyStamp,
  canRestoreVersion,
  onRestoredToDraft,
}: EmailTemplateHistoryDialogProps) {
  const { t, i18n } = useTranslation('platformSettings')
  const historyQuery = useEmailTemplateHistory(templateKey, open)
  const restoreMutation = useRestoreEmailTemplateVersion(templateKey)

  const [selectedVersion, setSelectedVersion] =
    useState<EmailTemplateVersionDetail | null>(null)
  const [diffLang, setDiffLang] = useState<'en' | 'ar'>('en')
  const [loadingVersion, setLoadingVersion] = useState(false)

  const handleInspectVersion = async (versionId: string) => {
    setLoadingVersion(true)
    try {
      const detail = await platformSettingsApi.getEmailTemplateVersionDetail(
        templateKey,
        versionId,
      )
      setSelectedVersion(detail)
    } catch {
      toast.add({ title: t('messages.saveError'), type: 'error' })
    } finally {
      setLoadingVersion(false)
    }
  }

  const handleRestore = async (versionId: string) => {
    try {
      await restoreMutation.mutateAsync({
        versionId,
        expectedDraftConcurrencyStamp: draftConcurrencyStamp,
      })
      toast.add({ title: t('email.history.restoredToast'), type: 'success' })
      onRestoredToDraft()
      onOpenChange(false)
    } catch {
      toast.add({ title: t('messages.conflictError'), type: 'error' })
    }
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-w-4xl">
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2">
            <HistoryIcon className="size-4 text-primary" />
            <span>
              {t('email.history.title')} — {templateTitle}
            </span>
          </DialogTitle>
          <DialogDescription>
            {t('email.history.description')}
          </DialogDescription>
        </DialogHeader>

        <div className="grid gap-4 md:grid-cols-[280px_1fr] max-h-[65vh] overflow-hidden">
          <div className="space-y-2 overflow-y-auto pe-1">
            {historyQuery.isLoading ? (
              <div className="py-6 text-xs text-muted-foreground">
                {t('states.loading')}
              </div>
            ) : !historyQuery.data?.length ? (
              <div className="rounded-lg border border-border/70 p-4 text-xs text-muted-foreground">
                {t('email.history.empty')}
              </div>
            ) : (
              historyQuery.data.map((v) => (
                <div
                  key={v.id}
                  onClick={() => void handleInspectVersion(v.id)}
                  className={`cursor-pointer rounded-lg border p-3 text-xs transition-colors ${
                    selectedVersion?.id === v.id
                      ? 'border-primary bg-primary/5'
                      : 'border-border/70 hover:border-border'
                  }`}
                >
                  <div className="flex items-center justify-between gap-2">
                    <span className="font-semibold text-foreground">
                      v{v.versionNumber}
                    </span>
                    {v.isActive && (
                      <Badge variant="default" className="text-[10px]">
                        {t('email.history.active')}
                      </Badge>
                    )}
                  </div>
                  <div className="mt-1 text-[11px] text-muted-foreground">
                    {formatPlatformDateTime(v.publishedAtUtc, i18n.language)}
                  </div>
                  {v.publishedByDisplayName && (
                    <div className="text-[11px] text-muted-foreground">
                      {v.publishedByDisplayName}
                    </div>
                  )}
                  {v.publicationNote && (
                    <div className="mt-1 line-clamp-2 text-[11px] text-foreground/80">
                      {v.publicationNote}
                    </div>
                  )}
                </div>
              ))
            )}
          </div>

          <div className="flex flex-col space-y-3 overflow-y-auto">
            {loadingVersion ? (
              <div className="py-12 text-center text-xs text-muted-foreground">
                {t('states.loading')}
              </div>
            ) : !selectedVersion ? (
              <div className="flex h-full items-center justify-center rounded-lg border border-dashed border-border p-8 text-xs text-muted-foreground">
                {t('email.history.selectPrompt')}
              </div>
            ) : (
              <>
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <div className="flex items-center gap-1.5">
                    <Button
                      type="button"
                      size="xs"
                      variant={diffLang === 'en' ? 'default' : 'outline'}
                      onClick={() => setDiffLang('en')}
                    >
                      English (LTR)
                    </Button>
                    <Button
                      type="button"
                      size="xs"
                      variant={diffLang === 'ar' ? 'default' : 'outline'}
                      onClick={() => setDiffLang('ar')}
                    >
                      العربية (RTL)
                    </Button>
                  </div>

                  {canRestoreVersion && (
                    <Button
                      type="button"
                      size="xs"
                      variant="outline"
                      disabled={restoreMutation.isPending}
                      onClick={() => void handleRestore(selectedVersion.id)}
                    >
                      <RotateCcwIcon className="me-1 size-3.5" />
                      {t('email.history.restoreToDraft')}
                    </Button>
                  )}
                </div>

                <div className="rounded-lg border border-border/70 bg-muted/20 px-3 py-2 text-xs">
                  <span className="font-medium text-muted-foreground">
                    {t('email.preview.subjectLabel')}:{' '}
                  </span>
                  <span className="font-semibold text-foreground">
                    {diffLang === 'ar'
                      ? selectedVersion.subjectAr
                      : selectedVersion.subjectEn}
                  </span>
                </div>

                <EmailMonacoDiffViewer
                  original={
                    diffLang === 'ar'
                      ? selectedVersion.htmlAr
                      : selectedVersion.htmlEn
                  }
                  modified={diffLang === 'ar' ? currentHtmlAr : currentHtmlEn}
                  height="320px"
                />
              </>
            )}
          </div>
        </div>

        <DialogFooter>
          <Button
            type="button"
            variant="outline"
            onClick={() => onOpenChange(false)}
          >
            {t('actions.cancel')}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}
