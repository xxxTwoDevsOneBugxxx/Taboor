import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Sheet, SheetContent } from '#/components/ui/sheet'
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import { cn } from '#/lib/utils'
import { useSupportTicketDetail } from '../hooks/use-support'
import type {
  SupportSavedViewDto,
  SupportTicketListItemDto,
  SupportTicketsFilter,
} from '../types/support-types'
import { SupportInboxConversationPane } from './SupportInboxConversationPane'
import { SupportInboxDetailsPane } from './SupportInboxDetailsPane'
import { SupportInboxList } from './SupportInboxList'
import {
  EscalateTicketDialog,
  LinkEntityDialog,
  LinkRelatedDialog,
  MergeTicketDialog,
  RequestTempAccessDialog,
} from './TicketOperationDialogs'

const DETAILS_OPEN_KEY = 'taboor.support.inbox.detailsOpen'
const DETAILS_WIDTH_KEY = 'taboor.support.inbox.detailsWidth'
const MIN_DETAILS_WIDTH = 340
const MAX_DETAILS_WIDTH = 460
const DEFAULT_DETAILS_WIDTH = 390

interface SupportInboxViewProps {
  tickets: SupportTicketListItemDto[]
  totalCount: number
  totalPages: number
  isLoading: boolean
  selectedTicketId: string | null
  onSelectTicket: (id: string) => void
  filter: SupportTicketsFilter
  onFilterChange: (
    updater: (prev: SupportTicketsFilter) => SupportTicketsFilter,
  ) => void
  savedViews: SupportSavedViewDto[]
  canCreateOnBehalf: boolean
  onOpenCreate: () => void
  onOpenSaveView: () => void
  isTicketTyping: boolean
  onTypingChange: (
    ticketId: string,
    typing: boolean,
    isInternalNote?: boolean,
  ) => void
}

function readStoredDetailsOpen(): boolean {
  if (typeof window === 'undefined') return true
  const raw = window.localStorage.getItem(DETAILS_OPEN_KEY)
  return raw === null ? true : raw === 'true'
}

function readStoredDetailsWidth(): number {
  if (typeof window === 'undefined') return DEFAULT_DETAILS_WIDTH
  const parsed = Number(window.localStorage.getItem(DETAILS_WIDTH_KEY))
  if (!Number.isFinite(parsed)) return DEFAULT_DETAILS_WIDTH
  return Math.max(MIN_DETAILS_WIDTH, Math.min(MAX_DETAILS_WIDTH, parsed))
}

export function SupportInboxView({
  tickets,
  totalCount,
  totalPages,
  isLoading,
  selectedTicketId,
  onSelectTicket,
  filter,
  onFilterChange,
  savedViews,
  canCreateOnBehalf,
  onOpenCreate,
  onOpenSaveView,
  isTicketTyping,
  onTypingChange,
}: SupportInboxViewProps) {
  const { i18n } = useTranslation('support')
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

  const [detailsOpen, setDetailsOpen] = useState<boolean>(readStoredDetailsOpen)
  const [detailsWidth, setDetailsWidth] = useState<number>(
    readStoredDetailsWidth,
  )
  const [mobileDetailsOpen, setMobileDetailsOpen] = useState(false)
  const [mobileShowingThread, setMobileShowingThread] = useState(false)
  const [activeDialog, setActiveDialog] = useState<
    | 'escalate'
    | 'merge'
    | 'linkEntity'
    | 'linkRelated'
    | 'tempAccess'
    | null
  >(null)

  const activeId =
    selectedTicketId ?? (tickets.length > 0 ? tickets[0].id : null)

  const { data: ticket, isLoading: detailLoading } =
    useSupportTicketDetail(activeId)

  useEffect(() => {
    window.localStorage.setItem(DETAILS_OPEN_KEY, String(detailsOpen))
  }, [detailsOpen])

  useEffect(() => {
    window.localStorage.setItem(DETAILS_WIDTH_KEY, String(detailsWidth))
  }, [detailsWidth])

  const handleSelectConversation = (id: string) => {
    onSelectTicket(id)
    setMobileShowingThread(true)
  }

  const handleToggleDetails = () => {
    if (typeof window !== 'undefined' && window.innerWidth < 1400) {
      setMobileDetailsOpen((v) => !v)
    } else {
      setDetailsOpen((v) => !v)
    }
  }

  const handleStartResize = (e: React.MouseEvent<HTMLDivElement>) => {
    e.preventDefault()
    const startX = e.clientX
    const startWidth = detailsWidth
    const dirFactor = isArabic ? 1 : -1

    const onMouseMove = (ev: MouseEvent) => {
      const delta = (ev.clientX - startX) * dirFactor
      const next = Math.max(
        MIN_DETAILS_WIDTH,
        Math.min(MAX_DETAILS_WIDTH, startWidth + delta),
      )
      setDetailsWidth(next)
    }

    const onMouseUp = () => {
      window.removeEventListener('mousemove', onMouseMove)
      window.removeEventListener('mouseup', onMouseUp)
    }

    window.addEventListener('mousemove', onMouseMove)
    window.addEventListener('mouseup', onMouseUp)
  }

  return (
    <div className="flex h-[calc(100dvh-11.5rem)] min-h-[580px] overflow-hidden rounded-xl border border-border bg-card shadow-2xs">
      {/* Panel 1: Conversation List */}
      <div
        className={cn(
          'min-h-0 w-full shrink-0 lg:block lg:w-[320px] xl:w-[360px] 2xl:w-[390px]',
          mobileShowingThread && activeId ? 'hidden' : 'block',
        )}
      >
        <SupportInboxList
          tickets={tickets}
          totalCount={totalCount}
          totalPages={totalPages}
          isLoading={isLoading}
          selectedTicketId={activeId}
          onSelectTicket={handleSelectConversation}
          filter={filter}
          onFilterChange={onFilterChange}
          savedViews={savedViews}
          canCreateOnBehalf={canCreateOnBehalf}
          canAddInternalNote={canAddInternalNote}
          onOpenCreate={onOpenCreate}
          onOpenSaveView={onOpenSaveView}
        />
      </div>

      {/* Panel 2: Active Conversation */}
      <div
        className={cn(
          'min-h-0 min-w-0 flex-1 lg:flex',
          mobileShowingThread && activeId ? 'flex' : 'hidden',
        )}
      >
        <SupportInboxConversationPane
          ticket={ticket}
          isLoading={Boolean(activeId) && detailLoading}
          isTyping={Boolean(activeId) && activeId === selectedTicketId && isTicketTyping}
          onTypingChange={onTypingChange}
          detailsOpen={detailsOpen}
          onToggleDetails={handleToggleDetails}
          onBackToList={() => setMobileShowingThread(false)}
          permissions={{
            canReply,
            canAddInternalNote,
            canAssign,
            canEscalate,
            canMerge,
            canArchive,
            canRequestTempAccess,
          }}
          onOpenDialog={setActiveDialog}
        />
      </div>

      {/* Panel 3: Collapsible & Resizable Details Panel (Desktop >= 1400px) */}
      {ticket && detailsOpen && (
        <div
          style={{ width: `${detailsWidth}px` }}
          className="relative hidden min-h-0 shrink-0 border-s border-border min-[1400px]:flex"
        >
          <div
            role="separator"
            aria-orientation="vertical"
            onMouseDown={handleStartResize}
            className="hover:bg-primary/40 absolute inset-y-0 start-0 z-10 w-1 cursor-col-resize transition-colors"
          />
          <div className="min-h-0 w-full flex-1">
            <SupportInboxDetailsPane
              ticket={ticket}
              canChangeStatus={canChangeStatus}
              canChangePriority={canChangePriority}
              canAssign={canAssign}
              onSelectRelatedTicket={handleSelectConversation}
              onClose={() => setDetailsOpen(false)}
            />
          </div>
        </div>
      )}

      {/* Responsive Details Sheet (< lg) */}
      <Sheet open={mobileDetailsOpen} onOpenChange={setMobileDetailsOpen}>
        <SheetContent
          side={isArabic ? 'left' : 'right'}
          className="w-full p-0 sm:max-w-sm"
        >
          {ticket && (
            <SupportInboxDetailsPane
              ticket={ticket}
              canChangeStatus={canChangeStatus}
              canChangePriority={canChangePriority}
              canAssign={canAssign}
              onSelectRelatedTicket={(id) => {
                setMobileDetailsOpen(false)
                handleSelectConversation(id)
              }}
            />
          )}
        </SheetContent>
      </Sheet>

      {/* Operation Dialogs */}
      {ticket && (
        <>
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
        </>
      )}
    </div>
  )
}
