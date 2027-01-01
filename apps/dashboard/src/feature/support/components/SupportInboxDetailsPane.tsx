import { XIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Button } from '#/components/ui/button'
import type { SupportTicketDetailDto } from '../types/support-types'
import { SupportTicketInfoSections } from './SupportTicketInfoSections'

interface SupportInboxDetailsPaneProps {
  ticket: SupportTicketDetailDto
  canChangeStatus: boolean
  canChangePriority: boolean
  canAssign: boolean
  onSelectRelatedTicket?: (ticketId: string) => void
  onClose?: () => void
}

export function SupportInboxDetailsPane({
  ticket,
  canChangeStatus,
  canChangePriority,
  canAssign,
  onSelectRelatedTicket,
  onClose,
}: SupportInboxDetailsPaneProps) {
  const { t } = useTranslation('support')

  return (
    <div className="flex h-full min-h-0 flex-col bg-card">
      <div className="flex shrink-0 items-center justify-between border-b border-border px-5 py-3.5">
        <h3 className="text-[15px] font-semibold text-foreground">
          {t('details.title')}
        </h3>
        {onClose && (
          <Button
            type="button"
            variant="ghost"
            size="icon-sm"
            onClick={onClose}
            aria-label={t('actions.close')}
          >
            <XIcon className="size-4" />
          </Button>
        )}
      </div>

      <div className="min-h-0 flex-1 overflow-y-auto px-5 py-2">
        <SupportTicketInfoSections
          ticket={ticket}
          canChangeStatus={canChangeStatus}
          canChangePriority={canChangePriority}
          canAssign={canAssign}
          onSelectRelatedTicket={onSelectRelatedTicket}
        />
      </div>
    </div>
  )
}
