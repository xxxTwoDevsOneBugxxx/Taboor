import { useEffect, useState } from 'react'
import { SendIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Button } from '#/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
import { Input } from '#/components/ui/input'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { toast } from '#/components/ui/toast'
import { useAuthStore } from '#/feature/auth/auth-store'
import { useSendTestEmail } from '../../hooks/use-platform-settings'

interface SendTestEmailDialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  templateKey: string
  templateTitle: string
  activeLanguage: 'en' | 'ar'
  draftSubjectEn: string
  draftHtmlEn: string
  draftSubjectAr: string
  draftHtmlAr: string
  hasPublished: boolean
}

export function SendTestEmailDialog({
  open,
  onOpenChange,
  templateKey,
  templateTitle,
  activeLanguage,
  draftSubjectEn,
  draftHtmlEn,
  draftSubjectAr,
  draftHtmlAr,
  hasPublished,
}: SendTestEmailDialogProps) {
  const { t } = useTranslation('platformSettings')
  const userEmail = useAuthStore((s) => s.user?.email ?? '')
  const sendMutation = useSendTestEmail(templateKey)

  const [recipientEmail, setRecipientEmail] = useState(userEmail)
  const [language, setLanguage] = useState<'en' | 'ar'>(activeLanguage)
  const [sourceMode, setSourceMode] = useState<'draft' | 'published' | 'default'>(
    'draft',
  )
  const [resultMsg, setResultMsg] = useState<string | null>(null)

  useEffect(() => {
    if (open) {
      setRecipientEmail((prev) => prev || userEmail)
      setLanguage(activeLanguage)
      setResultMsg(null)
    }
  }, [activeLanguage, open, userEmail])

  const handleSend = async () => {
    if (!recipientEmail.trim()) return
    setResultMsg(null)
    try {
      const log = await sendMutation.mutateAsync({
        recipientEmail: recipientEmail.trim(),
        language,
        sourceMode,
        draftSubject:
          sourceMode === 'draft'
            ? language === 'ar'
              ? draftSubjectAr
              : draftSubjectEn
            : null,
        draftHtml:
          sourceMode === 'draft'
            ? language === 'ar'
              ? draftHtmlAr
              : draftHtmlEn
            : null,
      })

      if (log.status === 'Submitted' || log.status === 1) {
        toast.add({ title: t('email.testDialog.sentToast'), type: 'success' })
        setResultMsg(t('email.testDialog.submittedResult'))
      } else {
        setResultMsg(log.safeFailureSummary ?? t('email.testDialog.failedResult'))
      }
    } catch {
      toast.add({ title: t('email.testDialog.failedToast'), type: 'error' })
      setResultMsg(t('email.testDialog.failedResult'))
    }
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-w-md">
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2">
            <SendIcon className="size-4 text-primary" />
            <span>{t('email.testDialog.title')}</span>
          </DialogTitle>
          <DialogDescription>
            {t('email.testDialog.description', { template: templateTitle })}
          </DialogDescription>
        </DialogHeader>

        <div className="space-y-3 py-1">
          <div className="space-y-1">
            <label
              htmlFor="test-email-recipient"
              className="text-xs font-medium text-foreground"
            >
              {t('email.testDialog.recipientLabel')}
            </label>
            <Input
              id="test-email-recipient"
              type="email"
              dir="ltr"
              value={recipientEmail}
              onChange={(e) => setRecipientEmail(e.target.value)}
              placeholder="admin@taboor.com"
            />
          </div>

          <div className="grid grid-cols-2 gap-3">
            <div className="space-y-1">
              <label className="text-xs font-medium text-foreground">
                {t('email.testDialog.languageLabel')}
              </label>
              <Select
                value={language}
                onValueChange={(v) => setLanguage(v as 'en' | 'ar')}
              >
                <SelectTrigger>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="en">English (LTR)</SelectItem>
                  <SelectItem value="ar">العربية (RTL)</SelectItem>
                </SelectContent>
              </Select>
            </div>

            <div className="space-y-1">
              <label className="text-xs font-medium text-foreground">
                {t('email.testDialog.sourceLabel')}
              </label>
              <Select
                value={sourceMode}
                onValueChange={(v) =>
                  setSourceMode(v as 'draft' | 'published' | 'default')
                }
              >
                <SelectTrigger>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="draft">{t('email.preview.source.draft')}</SelectItem>
                  {hasPublished && (
                    <SelectItem value="published">
                      {t('email.preview.source.published')}
                    </SelectItem>
                  )}
                  <SelectItem value="default">
                    {t('email.preview.source.default')}
                  </SelectItem>
                </SelectContent>
              </Select>
            </div>
          </div>

          <p className="rounded-lg bg-muted/40 p-2.5 text-[11px] text-muted-foreground">
            {t('email.testDialog.syntheticNote')}
          </p>

          {resultMsg && (
            <div className="rounded-lg border border-border/80 bg-card p-2.5 text-xs text-foreground">
              {resultMsg}
            </div>
          )}
        </div>

        <DialogFooter>
          <Button
            type="button"
            variant="outline"
            onClick={() => onOpenChange(false)}
          >
            {t('actions.cancel')}
          </Button>
          <Button
            type="button"
            disabled={sendMutation.isPending || !recipientEmail.trim()}
            onClick={() => void handleSend()}
          >
            <SendIcon className="me-1.5 size-3.5" />
            {sendMutation.isPending
              ? t('email.testDialog.sending')
              : t('email.testDialog.sendButton')}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}
