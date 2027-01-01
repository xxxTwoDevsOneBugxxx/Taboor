import { useEffect, useRef, useState } from 'react'
import {
  AlertTriangleIcon,
  ArchiveIcon,
  CheckIcon,
  CopyIcon,
  GitMergeIcon,
  KeyRoundIcon,
  Link2Icon,
  MoreHorizontalIcon,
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
import { Sheet, SheetContent } from '#/components/ui/sheet'
import { Spinner } from '#/components/ui/spinner'
import { toast } from '#/components/ui/toast'
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import {
  useArchiveTicket,
  useClaimTicket,
  useMarkTicketRead,
  useSupportMessages,
  useSupportTicketDetail,
} from '../hooks/use-support'
import type { SupportMessageDto } from '../types/support-types'
import { SupportConversationMessages } from './SupportConversationMessages'
import { SupportMessageComposer } from './SupportMessageComposer'
import { SupportTicketInfoSections } from './SupportTicketInfoSections'
import {
  EscalateTicketDialog,
  LinkEntityDialog,
  LinkRelatedDialog,
  MergeTicketDialog,
  RequestTempAccessDialog,
} from './TicketOperationDialogs'
import { TicketPriorityBadge, TicketStatusBadge } from './TicketStatusBadges'

interface SupportTicketDetailPanelProps {
  ticketId: string
  isTyping?: boolean
  onTypingChange?: (
    ticketId: string,
    typing: boolean,
    isInternalNote?: boolean,
  ) => void
  onSelectRelatedTicket?: (ticketId: string) => void
  inModal?: boolean
}

export function SupportTicketDetailPanel({
  ticketId,
  isTyping = false,
  onTypingChange,
  onSelectRelatedTicket,
}: SupportTicketDetailPanelProps) {
  const { t, i18n } = useTranslation('support')
  const isArabic = i18n.language.startsWith('ar')

  const canReply = useHasPlatformPermission('Platform.Support.ReplyPublic')
  const canAddInternalNote = useHasPlatformPermission(
    'Platform.Support.CreateInternalNote',
  )
  const canAssign = useHasPlatformPermission('Platform.Support.Assign')
  const canChangeStatus = useHasPlatformPermission(
    'Platform.Support.ChangeStatus',
  )
  const canChangePriority = useHasPlatformPermission(
    'Platform.Support.ChangePriority',
  )
  const canEscalate = useHasPlatformPermission('Platform.Support.Escalate')
  const canMerge = useHasPlatformPermission('Platform.Support.MergeTickets')
  const canArchive = useHasPlatformPermission('Platform.Support.ChangeStatus')
  const canRequestTempAccess = useHasPlatformPermission(
    'Platform.Support.RequestTempAccess',
  )

  const { data: ticket, isLoading: detailLoading } =
    useSupportTicketDetail(ticketId)
  const { data: msgData } = useSupportMessages(ticketId)

  const markRead = useMarkTicketRead()
  const claimTicket = useClaimTicket()
  const archiveTicket = useArchiveTicket()

  const [replyTo, setReplyTo] = useState<SupportMessageDto | null>(null)
  const [copiedNum, setCopiedNum] = useState(false)
  const [mobileInfoOpen, setMobileInfoOpen] = useState(false)
  const [activeDialog, setActiveDialog] = useState<
    'escalate' | 'merge' | 'linkEntity' | 'linkRelated' | 'tempAccess' | null
  >(null)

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

  if (detailLoading || !ticket) {
    return (
      <div className="flex h-full min-h-[360px] flex-1 items-center justify-center p-8 text-sm text-muted-foreground">
        {detailLoading ? (
          <Spinner className="size-6" />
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
    setTimeout(() => setCopiedNum(false), 1600)
  }

  return (
    <div className="flex h-full min-h-0 flex-1 flex-col bg-background">
      {/* Unified Header */}
      <div className="flex shrink-0 flex-wrap items-center justify-between gap-3 border-b border-border bg-card px-6 py-4 pe-14">
        <div className="min-w-0 flex-1 space-y-1.5">
          <div className="flex flex-wrap items-center gap-2.5">
            <h2 className="truncate text-[22px] leading-snug font-bold text-foreground sm:text-[23px]">
              {ticket.subject}
            </h2>
            <TicketStatusBadge status={ticket.status} />
            <TicketPriorityBadge priority={ticket.priority} />
          </div>

          <div className="flex flex-wrap items-center gap-2 text-[13px] text-foreground/75">
            <button
              type="button"
              onClick={handleCopyTicketNumber}
              dir="ltr"
              className="bg-muted hover:bg-muted/80 inline-flex items-center gap-1.5 rounded px-2 py-0.5 font-mono text-[13px] font-semibold text-primary transition-colors"
              title={ticket.ticketNumber}
            >
              {ticket.ticketNumber}
              {copiedNum ? (
                <CheckIcon className="size-3.5" />
              ) : (
                <CopyIcon className="size-3.5 opacity-75" />
              )}
            </button>
            <span>·</span>
            <span>{isArabic ? ticket.categoryNameAr : ticket.categoryNameEn}</span>
            <span>·</span>
            <span>{t(`source.${ticket.source}`)}</span>
          </div>
        </div>

        <div className="flex shrink-0 items-center gap-2">
          {canAssign && !ticket.assignedAgentId && (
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
              {claimTicket.isPending && <Spinner className="me-1.5 size-3.5" />}
              {t('actions.claim')}
            </Button>
          )}

          {canEscalate && (
            <Button
              type="button"
              size="sm"
              variant="outline"
              className="hidden h-9.5 px-3.5 text-[13.5px] font-medium sm:inline-flex"
              onClick={() => setActiveDialog('escalate')}
            >
              <AlertTriangleIcon className="me-1.5 size-4" />
              {t('actions.escalate')}
            </Button>
          )}

          {canMerge && !ticket.mergedIntoTicketId && (
            <Button
              type="button"
              size="sm"
              variant="outline"
              className="hidden h-9.5 px-3.5 text-[13.5px] font-medium md:inline-flex"
              onClick={() => setActiveDialog('merge')}
            >
              <GitMergeIcon className="me-1.5 size-4" />
              {t('actions.merge')}
            </Button>
          )}

          <Button
            type="button"
            size="sm"
            variant="outline"
            className="h-9.5 px-3.5 text-[13.5px] font-medium lg:hidden"
            onClick={() => setMobileInfoOpen(true)}
          >
            <PanelRightOpenIcon className="me-1.5 size-4" />
            {t('inbox.toggleDetails')}
          </Button>

          <DropdownMenu>
            <DropdownMenuTrigger
              render={
                <Button
                  type="button"
                  size="icon-sm"
                  variant="outline"
                  className="h-9.5 w-9.5"
                  aria-label={t('inbox.moreActions')}
                />
              }
            >
              <MoreHorizontalIcon className="size-4" />
            </DropdownMenuTrigger>
            <DropdownMenuContent align="end" className="w-52">
              {canEscalate && (
                <DropdownMenuItem
                  className="sm:hidden"
                  onClick={() => setActiveDialog('escalate')}
                >
                  <AlertTriangleIcon className="me-2 size-3.5" />
                  {t('actions.escalate')}
                </DropdownMenuItem>
              )}
              {canMerge && !ticket.mergedIntoTicketId && (
                <DropdownMenuItem
                  className="md:hidden"
                  onClick={() => setActiveDialog('merge')}
                >
                  <GitMergeIcon className="me-2 size-3.5" />
                  {t('actions.merge')}
                </DropdownMenuItem>
              )}
              <DropdownMenuItem onClick={() => setActiveDialog('linkEntity')}>
                <Link2Icon className="me-2 size-3.5" />
                {t('actions.linkEntity')}
              </DropdownMenuItem>
              <DropdownMenuItem onClick={() => setActiveDialog('linkRelated')}>
                <Link2Icon className="me-2 size-3.5" />
                {t('actions.linkRelated')}
              </DropdownMenuItem>
              {canRequestTempAccess && ticket.tenantId && (
                <DropdownMenuItem onClick={() => setActiveDialog('tempAccess')}>
                  <KeyRoundIcon className="me-2 size-3.5" />
                  {t('actions.requestAccess')}
                </DropdownMenuItem>
              )}
              {canArchive && (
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
        </div>
      </div>

      {/* Merged Banner */}
      {ticket.mergedIntoTicketId && (
        <div className="shrink-0 border-b border-amber-500/30 bg-amber-500/10 px-6 py-2 text-xs font-medium text-amber-800 dark:text-amber-200">
          {t('details.mergedInto', { ticketNumber: ticket.mergedIntoTicketId })}
        </div>
      )}

      {/* Main Split Workspace (~65% Conversation | ~35% Information Panel) */}
      <div className="grid min-h-0 flex-1 grid-cols-1 lg:grid-cols-[minmax(0,1fr)_420px] xl:grid-cols-[minmax(0,1fr)_470px]">
        {/* Conversation Workspace */}
        <div className="flex min-h-0 min-w-0 flex-col border-e border-border bg-[#FCFBFA] dark:bg-background/80">
          <SupportConversationMessages
            ticketId={ticket.id}
            messages={messages}
            isTyping={isTyping}
            onReplyTo={setReplyTo}
          />
          <SupportMessageComposer
            ticketId={ticket.id}
            canReply={canReply}
            canAddInternalNote={canAddInternalNote}
            replyTo={replyTo}
            onClearReplyTo={() => setReplyTo(null)}
            onTypingChange={onTypingChange}
          />
        </div>

        {/* Desktop Information Panel */}
        <div className="hidden min-h-0 overflow-y-auto bg-card px-5 py-2 lg:block">
          <SupportTicketInfoSections
            ticket={ticket}
            canChangeStatus={canChangeStatus}
            canChangePriority={canChangePriority}
            canAssign={canAssign}
            onSelectRelatedTicket={onSelectRelatedTicket}
          />
        </div>
      </div>

      {/* Responsive Information Sheet (< lg) */}
      <Sheet open={mobileInfoOpen} onOpenChange={setMobileInfoOpen}>
        <SheetContent
          side={isArabic ? 'left' : 'right'}
          className="w-full overflow-y-auto p-5 pt-12 sm:max-w-md"
        >
          <SupportTicketInfoSections
            ticket={ticket}
            canChangeStatus={canChangeStatus}
            canChangePriority={canChangePriority}
            canAssign={canAssign}
            onSelectRelatedTicket={(id) => {
              setMobileInfoOpen(false)
              onSelectRelatedTicket?.(id)
            }}
          />
        </SheetContent>
      </Sheet>

      {/* Confirmation Dialogs for Sensitive Operations */}
      <EscalateTicketDialog
        ticket={ticket}
        open={activeDialog === 'escalate'}
        onOpenChange={(o) => !o && setActiveDialog(null)}
      />
      <MergeTicketDialog
        ticket={ticket}
        open={activeDialog === 'merge'}
        onOpenChange={(o) => !o && setActiveDialog(null)}
      />
      <LinkEntityDialog
        ticketId={ticket.id}
        open={activeDialog === 'linkEntity'}
        onOpenChange={(o) => !o && setActiveDialog(null)}
      />
      <LinkRelatedDialog
        ticketId={ticket.id}
        open={activeDialog === 'linkRelated'}
        onOpenChange={(o) => !o && setActiveDialog(null)}
      />
      <RequestTempAccessDialog
        ticketId={ticket.id}
        open={activeDialog === 'tempAccess'}
        onOpenChange={(o) => !o && setActiveDialog(null)}
      />
    </div>
  )
}
