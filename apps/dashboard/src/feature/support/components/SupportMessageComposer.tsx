import { useEffect, useRef, useState } from 'react'
import {
  LockIcon,
  PaperclipIcon,
  SendIcon,
  SparklesIcon,
  XIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Button } from '#/components/ui/button'
import { Spinner } from '#/components/ui/spinner'
import { Textarea } from '#/components/ui/textarea'
import { toast } from '#/components/ui/toast'
import { cn } from '#/lib/utils'
import {
  useSendSupportMessage,
  useSupportAgents,
  useSupportCannedResponses,
} from '../hooks/use-support'
import type { SupportMessageDto } from '../types/support-types'

interface SupportMessageComposerProps {
  ticketId: string
  canReply: boolean
  canAddInternalNote: boolean
  replyTo: SupportMessageDto | null
  onClearReplyTo: () => void
  onTypingChange?: (
    ticketId: string,
    typing: boolean,
    isInternalNote?: boolean,
  ) => void
}

export function SupportMessageComposer({
  ticketId,
  canReply,
  canAddInternalNote,
  replyTo,
  onClearReplyTo,
  onTypingChange,
}: SupportMessageComposerProps) {
  const { t, i18n } = useTranslation('support')
  const isArabic = i18n.language.startsWith('ar')

  const sendMessage = useSendSupportMessage(ticketId)
  const { data: canned = [] } = useSupportCannedResponses(Boolean(ticketId))
  const { data: agents = [] } = useSupportAgents(
    canAddInternalNote && Boolean(ticketId),
  )

  const [body, setBody] = useState('')
  const [isInternalNote, setIsInternalNote] = useState(
    !canReply && canAddInternalNote,
  )
  const [files, setFiles] = useState<File[]>([])
  const [showCannedMenu, setShowCannedMenu] = useState(false)
  const [showMentionMenu, setShowMentionMenu] = useState(false)

  const fileInputRef = useRef<HTMLInputElement | null>(null)

  useEffect(() => {
    setBody('')
    setFiles([])
    setShowCannedMenu(false)
    setShowMentionMenu(false)
  }, [ticketId])

  if (!canReply && !canAddInternalNote) {
    return null
  }

  const handleBodyChange = (next: string) => {
    setBody(next)
    setShowCannedMenu(next.endsWith('/'))
    setShowMentionMenu(isInternalNote && next.endsWith('@'))
    onTypingChange?.(ticketId, next.trim().length > 0, isInternalNote)
  }

  const handleInsertCanned = (text: string) => {
    const cleaned = body.endsWith('/') ? body.slice(0, -1) : body
    setBody(`${cleaned}${text}`)
    setShowCannedMenu(false)
  }

  const handleMentionAgent = (name: string) => {
    const cleaned = body.endsWith('@') ? body.slice(0, -1) : body
    setBody(`${cleaned}@${name} `)
    setShowMentionMenu(false)
  }

  const handleAddFiles = (incoming: FileList | null) => {
    if (!incoming) return
    const next = [...files, ...Array.from(incoming)].slice(0, 5)
    setFiles(next)
  }

  const handleSend = (e: React.FormEvent) => {
    e.preventDefault()
    if (sendMessage.isPending) return
    const trimmed = body.trim()
    if (!trimmed && files.length === 0) return

    const pendingBody = body
    const pendingFiles = files
    const pendingReplyTo = replyTo
    const pendingIsNote = isInternalNote

    setBody('')
    setFiles([])
    onClearReplyTo()
    setShowCannedMenu(false)
    setShowMentionMenu(false)
    onTypingChange?.(ticketId, false, pendingIsNote)

    sendMessage.mutate(
      {
        body: trimmed || ' ',
        isInternalNote: pendingIsNote,
        replyToMessageId: pendingReplyTo?.id ?? null,
        files: pendingFiles,
      },
      {
        onError: (err: unknown) => {
          setBody(pendingBody)
          setFiles(pendingFiles)
          const msg =
            (err as { response?: { data?: { message?: string } } }).response
              ?.data?.message ?? 'Failed to send message.'
          toast.add({ title: msg, type: 'error' })
        },
      },
    )
  }

  return (
    <form
      onSubmit={handleSend}
      onDragOver={(e) => e.preventDefault()}
      onDrop={(e) => {
        e.preventDefault()
        handleAddFiles(e.dataTransfer.files)
      }}
      className={cn(
        'shrink-0 border-t px-5 py-3.5 transition-colors',
        isInternalNote
          ? 'border-amber-300/80 bg-amber-50/60 dark:border-amber-700/50 dark:bg-amber-950/20'
          : 'border-border bg-card',
      )}
    >
      <div className="mb-2.5 flex flex-wrap items-center justify-between gap-2">
        <div className="flex items-center gap-2">
          {canReply && (
            <Button
              type="button"
              size="sm"
              className="h-8.5 px-3.5 text-[13.5px] font-medium"
              variant={!isInternalNote ? 'default' : 'outline'}
              onClick={() => setIsInternalNote(false)}
            >
              {t('actions.sendReply')}
            </Button>
          )}
          {canAddInternalNote && (
            <Button
              type="button"
              size="sm"
              variant={isInternalNote ? 'secondary' : 'outline'}
              className={cn(
                'h-8.5 px-3.5 text-[13.5px] font-medium',
                isInternalNote &&
                  'border border-amber-400/80 bg-amber-100 text-amber-950 dark:border-amber-600/60 dark:bg-amber-900/50 dark:text-amber-100',
              )}
              onClick={() => setIsInternalNote(true)}
            >
              <LockIcon className="me-1.5 size-3.5" />
              {t('actions.addInternalNote')}
            </Button>
          )}
        </div>

        <span
          className={cn(
            'text-[12.5px]',
            isInternalNote
              ? 'font-medium text-amber-800 dark:text-amber-300'
              : 'text-foreground/70',
          )}
        >
          {isInternalNote
            ? t('inbox.internalNoteHint')
            : t('inbox.publicReplyHint')}
        </span>
      </div>

      {replyTo && (
        <div className="bg-muted/50 mb-2 flex items-center justify-between rounded-lg border px-3 py-1.5 text-xs">
          <span className="truncate">
            {t('inbox.replyingTo')}: {replyTo.body}
          </span>
          <button
            type="button"
            onClick={onClearReplyTo}
            className="text-muted-foreground hover:text-foreground ms-2"
          >
            <XIcon className="size-3.5" />
          </button>
        </div>
      )}

      {showCannedMenu && canned.length > 0 && (
        <div className="mb-2 max-h-36 overflow-y-auto rounded-lg border bg-popover p-1 shadow-md">
          {canned.map((c) => (
            <button
              key={c.id}
              type="button"
              onClick={() =>
                handleInsertCanned(isArabic ? c.bodyAr : c.bodyEn)
              }
              className="hover:bg-muted flex w-full items-center justify-between rounded px-2.5 py-1.5 text-start text-xs"
            >
              <span className="font-medium">
                {isArabic ? c.titleAr : c.titleEn}
              </span>
              <span className="text-muted-foreground max-w-[260px] truncate">
                {isArabic ? c.bodyAr : c.bodyEn}
              </span>
            </button>
          ))}
        </div>
      )}

      {showMentionMenu && agents.length > 0 && (
        <div className="mb-2 max-h-36 overflow-y-auto rounded-lg border bg-popover p-1 shadow-md">
          {agents.map((ag) => (
            <button
              key={ag.userId}
              type="button"
              onClick={() => handleMentionAgent(ag.fullName)}
              className="hover:bg-muted flex w-full items-center justify-between rounded px-2.5 py-1.5 text-start text-xs"
            >
              <span className="font-medium">{ag.fullName}</span>
              <span className="text-muted-foreground">{ag.email}</span>
            </button>
          ))}
        </div>
      )}

      {files.length > 0 && (
        <div className="mb-2 flex flex-wrap gap-1.5">
          {files.map((f, idx) => (
            <span
              key={`${f.name}-${idx}`}
              className="bg-muted flex items-center gap-1 rounded-md px-2.5 py-1 text-xs"
            >
              <span className="max-w-[180px] truncate">{f.name}</span>
              <button
                type="button"
                onClick={() =>
                  setFiles((prev) => prev.filter((_, i) => i !== idx))
                }
              >
                <XIcon className="size-3" />
              </button>
            </span>
          ))}
        </div>
      )}

      <div
        className={cn(
          'rounded-xl border p-2.5 shadow-2xs transition-colors',
          isInternalNote
            ? 'border-amber-300 bg-white focus-within:border-amber-500 focus-within:ring-2 focus-within:ring-amber-500/20 dark:border-amber-700/70 dark:bg-background'
            : 'border-border bg-white focus-within:border-primary/60 focus-within:ring-2 focus-within:ring-primary/15 dark:bg-background',
        )}
      >
        <Textarea
          value={body}
          onChange={(e) => handleBodyChange(e.target.value)}
          onPaste={(e) => {
            const items = e.clipboardData.files
            if (items.length > 0) handleAddFiles(items)
          }}
          onKeyDown={(e) => {
            if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) {
              e.preventDefault()
              handleSend(e)
            }
          }}
          placeholder={
            isInternalNote
              ? t('inbox.internalNotePlaceholder')
              : t('inbox.composerPlaceholder')
          }
          rows={2}
          className="max-h-40 min-h-[64px] w-full resize-y border-0 bg-transparent p-1.5 text-[14.5px] leading-relaxed text-foreground shadow-none placeholder:text-foreground/50 focus-visible:ring-0"
        />

        <div className="mt-2 flex items-center justify-between gap-2 border-t border-border/60 pt-2">
          <div className="flex items-center gap-1.5">
            <input
              ref={fileInputRef}
              type="file"
              multiple
              className="hidden"
              onChange={(e) => handleAddFiles(e.target.files)}
            />
            <Button
              type="button"
              size="icon-sm"
              variant="ghost"
              className="h-9 w-9 text-foreground/75 hover:text-foreground"
              onClick={() => fileInputRef.current?.click()}
              title={t('actions.attachFile')}
              aria-label={t('actions.attachFile')}
            >
              <PaperclipIcon className="size-4.5" />
            </Button>
            <Button
              type="button"
              size="icon-sm"
              variant="ghost"
              className="h-9 w-9 text-foreground/75 hover:text-foreground"
              onClick={() => setShowCannedMenu((v) => !v)}
              title={t('actions.cannedResponses')}
              aria-label={t('actions.cannedResponses')}
            >
              <SparklesIcon className="size-4.5" />
            </Button>
          </div>

          <Button
            type="submit"
            size="sm"
            disabled={sendMessage.isPending}
            className={cn(
              'h-9.5 px-4 text-[13.5px] font-semibold',
              isInternalNote && 'bg-amber-600 text-white hover:bg-amber-700',
            )}
          >
            {sendMessage.isPending ? (
              <Spinner className="me-1.5 size-4" />
            ) : (
              <SendIcon className="me-1.5 size-4" />
            )}
            {isInternalNote
              ? t('actions.addInternalNote')
              : t('actions.sendReply')}
          </Button>
        </div>
      </div>
    </form>
  )
}
