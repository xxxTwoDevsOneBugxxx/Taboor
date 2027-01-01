import { useEffect, useRef, useState } from 'react'
import {
  AlertTriangleIcon,
  ArchiveIcon,
  ArrowLeftIcon,
  ArrowRightIcon,
  CheckIcon,
  CopyIcon,
  GitMergeIcon,
  KeyRoundIcon,
  Link2Icon,
  MoreHorizontalIcon,
  PanelRightCloseIcon,
  PanelRightOpenIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Button } from '#/components/ui/button'
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '#/components/ui/dropdown-menu'
import { Spinner } from '#/components/ui/spinner'
import { toast } from '#/components/ui/toast'
import {
  useArchiveTicket,
  useClaimTicket,
  useMarkTicketRead,
  useSupportMessages,
} from '../hooks/use-support'
import type {
  SupportMessageDto,
  SupportTicketDetailDto,
} from '../types/support-types'
import { SupportConversationMessages } from './SupportConversationMessages'
import { SupportMessageComposer } from './SupportMessageComposer'
import { TicketPriorityBadge, TicketStatusBadge } from './TicketStatusBadges'

interface SupportInboxConversationPaneProps {
  ticket: SupportTicketDetailDto | undefined
  isLoading: boolean
  isTyping: boolean
  onTypingChange?: (
    ticketId: string,
    typing: boolean,
    isInternalNote?: boolean,
  ) => void
  detailsOpen: boolean
  onToggleDetails: () => void
  onBackToList?: () => void
  permissions: {
    canReply: boolean
    canAddInternalNote: boolean
    canAssign: boolean
    canEscalate: boolean
    canMerge: boolean
    canArchive: boolean
    canRequestTempAccess: boolean
  }
  onOpenDialog: (
    dialog:
      | 'escalate'
      | 'merge'
      | 'linkEntity'
      | 'linkRelated'
      | 'tempAccess',
  ) => void
}

export function SupportInboxConversationPane({
  ticket,
  isLoading,
  isTyping,
  onTypingChange,
  detailsOpen,
  onToggleDetails,
  onBackToList,
  permissions,
  onOpenDialog,
}: SupportInboxConversationPaneProps) {
  const { t, i18n } = useTranslation('support')
  const isArabic = i18n.language.startsWith('ar')

  const ticketId = ticket?.id ?? ''
  const { data: msgData } = useSupportMessages(ticketId || null, Boolean(ticketId))

  const markRead = useMarkTicketRead()
  const claimTicket = useClaimTicket()
  const archiveTicket = useArchiveTicket()

  const [replyTo, setReplyTo] = useState<SupportMessageDto | null>(null)
  const [copiedNum, setCopiedNum] = useState(false)
  const lastMarkedRef = useRef<string | null>(null)

  const messages = msgData?.messages ?? []

  useEffect(() => {
    setReplyTo(null)
  }, [ticketId])

  useEffect(() => {
    if (!ticketId || messages.length === 0) return
    const latestId = messages[messages.length - 1].id
    const key = `${ticketId}:${latestId}`
    if (lastMarkedRef.current === key) return
    lastMarkedRef.current = key
    markRead.mutate(ticketId)
  }, [ticketId, messages, markRead])

  if (isLoading || !ticket) {
    return (
      <div className="flex h-full min-h-0 flex-1 items-center justify-center p-8 text-sm text-muted-foreground">
        {isLoading ? (
          <Spinner className="size-5" />
        ) : (
          t('inbox.selectTicket')
        )}
      </div>
    )
  }

  const handleCopyTicketNumber = () => {
    void navigator.clipboard.writeText(ticket.ticketNumber)
    setCopiedNum(true)
    toast.add({ title: t('inbox.copiedTicketNumber'), type: 'success' })
    setTimeout(() => setCopiedNum(false), 1800)
  }

  return (
    <div className="flex h-full min-h-0 min-w-0 flex-1 flex-col bg-[#FCFBFA] dark:bg-background/80">
      {/* Conversation Header */}
      <div className="flex shrink-0 flex-wrap items-center justify-between gap-2.5 border-b border-border bg-card px-5 py-3.5">
        <div className="flex min-w-0 flex-1 items-start gap-2.5">
          {onBackToList && (
            <Button
              type="button"
              variant="ghost"
              size="icon-sm"
              onClick={onBackToList}
              className="mt-0.5 shrink-0 lg:hidden"
              aria-label={t('inbox.backToList')}
            >
              {isArabic ? (
                <ArrowRightIcon className="size-4" />
              ) : (
                <ArrowLeftIcon className="size-4" />
              )}
            </Button>
          )}

          <div className="min-w-0 flex-1 space-y-1">
            <div className="flex flex-wrap items-center gap-2">
              <button
                type="button"
                onClick={handleCopyTicketNumber}
                dir="ltr"
                className="bg-muted hover:bg-muted/80 inline-flex items-center gap-1 rounded px-2 py-0.5 font-mono text-xs font-semibold text-primary transition-colors"
                title={ticket.ticketNumber}
              >
                {ticket.ticketNumber}
                {copiedNum ? (
                  <CheckIcon className="size-3" />
                ) : (
                  <CopyIcon className="size-3 opacity-70" />
                )}
              </button>
              <TicketStatusBadge status={ticket.status} />
              <TicketPriorityBadge priority={ticket.priority} />
            </div>

            <h2 className="truncate text-lg leading-snug font-bold text-foreground sm:text-[22px]">
              {ticket.subject}
            </h2>

            <p className="truncate text-[13px] text-foreground/75">
              <span>{ticket.ownerName}</span>
              <span className="mx-1.5">·</span>
              <span dir="ltr">{ticket.ownerEmail}</span>
              {ticket.assignedAgentName && (
                <>
                  <span className="mx-1.5">·</span>
                  <span>
                    {t('details.agent')}: {ticket.assignedAgentName}
                  </span>
                </>
              )}
            </p>
          </div>
        </div>

        <div className="flex shrink-0 items-center gap-1.5">
          {permissions.canAssign && !ticket.assignedAgentId && (
            <Button
              type="button"
              size="sm"
              variant="outline"
              className="h-9.5 px-3.5 text-[13.5px] font-medium"
              disabled={claimTicket.isPending}
              onClick={() =>
                claimTicket.mutate(
                  {
                    ticketId: ticket.id,
                    concurrencyStamp: ticket.concurrencyStamp,
                  },
                  {
                    onSuccess: () =>
                      toast.add({
                        title: t('messages.ticketClaimed'),
                        type: 'success',
                      }),
                  },
                )
              }
            >
              {claimTicket.isPending && (
                <Spinner className="me-1.5 size-3.5" />
              )}
              {t('actions.claim')}
            </Button>
          )}

          <Button
            type="button"
            size="sm"
            variant={detailsOpen ? 'secondary' : 'outline'}
            className="h-9.5 px-3.5 text-[13.5px] font-medium"
            onClick={onToggleDetails}
            aria-label={t('inbox.toggleDetails')}
          >
            {detailsOpen ? (
              <PanelRightCloseIcon className="me-1.5 size-4" />
            ) : (
              <PanelRightOpenIcon className="me-1.5 size-4" />
            )}
            <span className="hidden sm:inline">{t('inbox.toggleDetails')}</span>
          </Button>

          {(permissions.canEscalate ||
            permissions.canMerge ||
            permissions.canRequestTempAccess ||
            permissions.canArchive) && (
            <DropdownMenu>
              <DropdownMenuTrigger
                render={
                  <Button
                    type="button"
                    size="icon-sm"
                    variant="outline"
                    className="h-9 w-9"
                    aria-label={t('inbox.moreActions')}
                  />
                }
              >
                <MoreHorizontalIcon className="size-4" />
              </DropdownMenuTrigger>
              <DropdownMenuContent align="end" className="w-52">
                {permissions.canEscalate && (
                  <DropdownMenuItem onClick={() => onOpenDialog('escalate')}>
                    <AlertTriangleIcon className="me-2 size-3.5" />
                    {t('actions.escalate')}
                  </DropdownMenuItem>
                )}
                {permissions.canMerge && !ticket.mergedIntoTicketId && (
                  <DropdownMenuItem onClick={() => onOpenDialog('merge')}>
                    <GitMergeIcon className="me-2 size-3.5" />
                    {t('actions.merge')}
                  </DropdownMenuItem>
                )}
                <DropdownMenuSeparator />
                <DropdownMenuItem onClick={() => onOpenDialog('linkEntity')}>
                  <Link2Icon className="me-2 size-3.5" />
                  {t('actions.linkEntity')}
                </DropdownMenuItem>
                <DropdownMenuItem onClick={() => onOpenDialog('linkRelated')}>
                  <Link2Icon className="me-2 size-3.5" />
                  {t('actions.linkRelated')}
                </DropdownMenuItem>
                {permissions.canRequestTempAccess && ticket.tenantId && (
                  <DropdownMenuItem onClick={() => onOpenDialog('tempAccess')}>
                    <KeyRoundIcon className="me-2 size-3.5" />
                    {t('actions.requestAccess')}
                  </DropdownMenuItem>
                )}
                {permissions.canArchive && (
                  <>
                    <DropdownMenuSeparator />
                    <DropdownMenuItem
                      onClick={() =>
                        archiveTicket.mutate({
                          ticketId: ticket.id,
                          archive: !ticket.isArchived,
                        })
                      }
                    >
                      <ArchiveIcon className="me-2 size-3.5" />
                      {ticket.isArchived
                        ? t('actions.unarchive')
                        : t('actions.archive')}
                    </DropdownMenuItem>
                  </>
                )}
              </DropdownMenuContent>
            </DropdownMenu>
          )}
        </div>
      </div>

      {/* Merged Banner */}
      {ticket.mergedIntoTicketId && (
        <div className="shrink-0 border-b border-amber-500/30 bg-amber-500/10 px-5 py-2 text-xs font-medium text-amber-800 dark:text-amber-200">
          {t('details.mergedInto', { ticketNumber: ticket.mergedIntoTicketId })}
        </div>
      )}

      {/* Shared Messages Thread & Unified Composer */}
      <SupportConversationMessages
        ticketId={ticket.id}
        messages={messages}
        isTyping={isTyping}
        onReplyTo={setReplyTo}
      />

      <SupportMessageComposer
        ticketId={ticket.id}
        canReply={permissions.canReply}
        canAddInternalNote={permissions.canAddInternalNote}
        replyTo={replyTo}
        onClearReplyTo={() => setReplyTo(null)}
        onTypingChange={onTypingChange}
      />
    </div>
  )
}
