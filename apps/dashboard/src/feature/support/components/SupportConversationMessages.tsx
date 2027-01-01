import { useEffect, useMemo, useRef } from 'react'
import { DownloadIcon, LockIcon, ReplyIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import {
  formatLocalDate,
  formatLocalTime,
  parseUtcDate,
} from '#/lib/date-format'
import { cn } from '#/lib/utils'
import { supportApi } from '../api/support-api'
import type { SupportMessageDto } from '../types/support-types'

interface SupportConversationMessagesProps {
  ticketId: string
  messages: SupportMessageDto[]
  isTyping?: boolean
  onReplyTo: (message: SupportMessageDto) => void
}

function getInitials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return 'U'
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase()
  return `${parts[0][0]}${parts[parts.length - 1][0]}`.toUpperCase()
}

export function SupportConversationMessages({
  ticketId,
  messages,
  isTyping = false,
  onReplyTo,
}: SupportConversationMessagesProps) {
  const { t, i18n } = useTranslation('support')
  const threadEndRef = useRef<HTMLDivElement | null>(null)

  const msgById = useMemo(
    () => new Map(messages.map((m) => [m.id, m])),
    [messages],
  )

  useEffect(() => {
    if (typeof threadEndRef.current?.scrollIntoView === 'function') {
      threadEndRef.current.scrollIntoView({ behavior: 'smooth' })
    }
  }, [messages.length, ticketId])

  return (
    <div className="min-h-0 flex-1 space-y-4 overflow-y-auto px-6 py-5">
      {messages.length === 0 ? (
        <div className="flex h-full items-center justify-center py-8 text-center text-[15px] text-foreground/70">
          {t('inbox.noMessages')}
        </div>
      ) : (
        messages.map((m, idx) => {
          const isNote = m.messageType === 'InternalNote'
          const quoted = m.replyToMessageId
            ? msgById.get(m.replyToMessageId)
            : undefined

          const prev = idx > 0 ? messages[idx - 1] : undefined
          const currDay = parseUtcDate(m.createdAtUtc).toDateString()
          const prevDay = prev
            ? parseUtcDate(prev.createdAtUtc).toDateString()
            : null
          const showDateSep = currDay !== prevDay

          const isGrouped =
            prev !== undefined &&
            !showDateSep &&
            !isNote &&
            prev.messageType === m.messageType &&
            prev.senderUserId === m.senderUserId &&
            parseUtcDate(m.createdAtUtc).getTime() -
              parseUtcDate(prev.createdAtUtc).getTime() <
              5 * 60 * 1000

          return (
            <div key={m.id} className="space-y-3">
              {showDateSep && (
                <div className="flex items-center justify-center py-2">
                  <span className="rounded-full border border-border/80 bg-white px-3.5 py-1 text-[12.5px] font-medium text-foreground/75 shadow-2xs dark:bg-card">
                    {formatLocalDate(m.createdAtUtc, i18n.language)}
                  </span>
                </div>
              )}

              <div
                className={cn(
                  'flex items-end gap-2.5',
                  isNote
                    ? 'justify-center'
                    : m.isStaffSender
                      ? 'justify-end'
                      : 'justify-start',
                )}
              >
                {!isNote && !m.isStaffSender && (
                  <div className="w-8 shrink-0">
                    {!isGrouped && (
                      <div className="bg-muted text-foreground flex size-8 items-center justify-center rounded-full text-xs font-semibold">
                        {getInitials(m.senderName)}
                      </div>
                    )}
                  </div>
                )}

                <div
                  className={cn(
                    'group flex w-fit flex-col gap-2 rounded-2xl px-4 py-3',
                    isNote
                      ? 'w-full max-w-[82%] border border-amber-300/80 bg-[#FFF4DB] dark:border-amber-700/60 dark:bg-amber-950/30'
                      : m.isStaffSender
                        ? 'max-w-[70%] bg-[#E0F0EC] dark:bg-primary/15'
                        : 'max-w-[70%] bg-[#F3F4F6] dark:bg-muted/70',
                  )}
                >
                  {!isGrouped && (
                    <div className="flex items-center justify-between gap-4">
                      <div className="flex items-center gap-2">
                        <span className="text-[13.5px] font-semibold text-[#173B40] dark:text-foreground">
                          {m.senderName}
                        </span>
                        {isNote && (
                          <Badge
                            variant="outline"
                            className="border-amber-400/70 bg-amber-100/80 px-2 py-0.5 text-[12px] font-semibold text-amber-900 dark:border-amber-600/60 dark:bg-amber-900/40 dark:text-amber-200"
                          >
                            <LockIcon className="me-1 size-3" />
                            {t('inbox.internalNoteBadge')}
                          </Badge>
                        )}
                      </div>

                      <div className="flex items-center gap-1.5">
                        <span className="text-[12.5px] tabular-nums text-[#64748B] dark:text-muted-foreground">
                          {formatLocalTime(m.createdAtUtc, i18n.language)}
                        </span>
                        <button
                          type="button"
                          onClick={() => onReplyTo(m)}
                          className="text-[#64748B] hover:text-[#173B40] dark:text-muted-foreground dark:hover:text-foreground opacity-0 transition-opacity group-hover:opacity-100"
                          title={t('actions.replyToMessage')}
                          aria-label={t('actions.replyToMessage')}
                        >
                          <ReplyIcon className="size-4" />
                        </button>
                      </div>
                    </div>
                  )}

                  {quoted && (
                    <div className="border-primary/40 bg-white/80 dark:bg-background/60 rounded-md border-s-2 px-3 py-1.5 text-[13px] break-words text-[#173B40]/80 dark:text-foreground/75">
                      {quoted.body}
                    </div>
                  )}

                  <p className="text-[15px] whitespace-pre-wrap break-words [overflow-wrap:anywhere] leading-[1.6] text-[#173B40] dark:text-foreground">
                    {m.body}
                  </p>

                  {m.attachments.length > 0 && (
                    <div className="mt-1 flex flex-wrap gap-1.5">
                      {m.attachments.map((att) => (
                        <button
                          key={att.id}
                          type="button"
                          onClick={() =>
                            void supportApi.downloadAttachment(
                              ticketId,
                              att.id,
                              att.originalFileName,
                            )
                          }
                          className="hover:bg-muted flex items-center gap-1.5 rounded-lg border bg-background px-2.5 py-1.5 text-xs transition-colors"
                        >
                          <DownloadIcon className="size-3.5 shrink-0" />
                          <span className="max-w-[220px] truncate">
                            {att.originalFileName}
                          </span>
                        </button>
                      ))}
                    </div>
                  )}
                </div>

                {!isNote && m.isStaffSender && (
                  <div className="w-8 shrink-0">
                    {!isGrouped && (
                      <div className="bg-primary/15 text-primary flex size-8 items-center justify-center rounded-full text-xs font-semibold">
                        {getInitials(m.senderName)}
                      </div>
                    )}
                  </div>
                )}
              </div>
            </div>
          )
        })
      )}

      {isTyping && (
        <div className="text-muted-foreground flex items-center gap-2 text-xs italic">
          <span className="bg-primary inline-block size-2 animate-pulse rounded-full" />
          {t('inbox.typingIndicator')}
        </div>
      )}
      <div ref={threadEndRef} />
    </div>
  )
}
