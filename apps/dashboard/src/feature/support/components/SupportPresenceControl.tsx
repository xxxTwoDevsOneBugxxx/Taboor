import { useTranslation } from 'react-i18next'
import { Button } from '#/components/ui/button'
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from '#/components/ui/dropdown-menu'
import { Spinner } from '#/components/ui/spinner'
import { toast } from '#/components/ui/toast'
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import { cn } from '#/lib/utils'
import {
  useMySupportPresence,
  useUpdateAgentPresence,
} from '../hooks/use-support'
import type { AgentPresenceStatus } from '../types/support-types'

const PRESENCE_DOT: Record<AgentPresenceStatus, string> = {
  Available: 'bg-emerald-500',
  Busy: 'bg-amber-500',
  Away: 'bg-sky-500',
  Offline: 'bg-muted-foreground/50',
}

const PRESENCE_OPTIONS: AgentPresenceStatus[] = [
  'Available',
  'Busy',
  'Away',
  'Offline',
]

export function SupportPresenceControl() {
  const { t } = useTranslation('support')
  const canViewAll = useHasPlatformPermission('Platform.Support.ViewAll')
  const canViewAssigned = useHasPlatformPermission(
    'Platform.Support.ViewAssigned',
  )
  const canViewUnassigned = useHasPlatformPermission(
    'Platform.Support.ViewUnassigned',
  )
  const canViewSupport = canViewAll || canViewAssigned || canViewUnassigned

  const { data: persistedStatus, isLoading } =
    useMySupportPresence(canViewSupport)
  const updatePresence = useUpdateAgentPresence()

  if (!canViewSupport) return null

  const activeStatus = updatePresence.isPending
    ? updatePresence.variables
    : persistedStatus
  const isInitializing = isLoading && !activeStatus

  const handleSelect = (next: AgentPresenceStatus) => {
    if (next === activeStatus || updatePresence.isPending) return
    updatePresence.mutate(next, {
      onSuccess: (confirmed) => {
        toast.add({
          title: `${t('presence.label')}: ${t(`presence.${confirmed}`)}`,
          type: 'success',
        })
      },
      onError: () => {
        toast.add({
          title: t('common:errorOccurred', {
            defaultValue: 'Failed to update presence status.',
          }),
          type: 'error',
        })
      },
    })
  }

  return (
    <DropdownMenu>
      <DropdownMenuTrigger
        disabled={isInitializing}
        render={
          <Button
            type="button"
            variant="outline"
            size="sm"
            aria-label={t('presence.label')}
            className="shrink-0 gap-2 text-xs font-medium"
          />
        }
      >
        {isInitializing || updatePresence.isPending ? (
          <Spinner className="size-3" />
        ) : (
          <span
            className={cn(
              'size-2 rounded-full',
              activeStatus ? PRESENCE_DOT[activeStatus] : 'bg-muted-foreground/40',
            )}
            aria-hidden
          />
        )}
        <span className="hidden sm:inline">
          {activeStatus ? t(`presence.${activeStatus}`) : t('presence.label')}
        </span>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end">
        {PRESENCE_OPTIONS.map((opt) => (
          <DropdownMenuItem
            key={opt}
            onClick={() => handleSelect(opt)}
            className="gap-2"
          >
            <span
              className={cn('size-2 rounded-full', PRESENCE_DOT[opt])}
              aria-hidden
            />
            <span>{t(`presence.${opt}`)}</span>
          </DropdownMenuItem>
        ))}
      </DropdownMenuContent>
    </DropdownMenu>
  )
}
