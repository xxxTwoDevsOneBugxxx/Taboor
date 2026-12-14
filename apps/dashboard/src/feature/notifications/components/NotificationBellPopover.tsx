import { useState } from 'react'
import { useNavigate } from '@tanstack/react-router'
import { BellIcon, CheckCheckIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Button } from '#/components/ui/button'
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from '#/components/ui/popover'
import { formatLocalDateTime } from '#/lib/date-format'
import { cn } from '#/lib/utils'
import {
  useMarkAllNotificationsRead,
  useMarkNotificationRead,
  useMyNotifications,
} from '../hooks/use-notifications'

export function NotificationBellPopover() {
  const [open, setOpen] = useState(false)
  const { t, i18n } = useTranslation('support')
  const navigate = useNavigate()
  const isArabic = i18n.language.startsWith('ar')

  const { data } = useMyNotifications(false, true)
  const markRead = useMarkNotificationRead()
  const markAll = useMarkAllNotificationsRead()

  const unreadCount = data?.unreadCount ?? 0
  const items = data?.items.items ?? []

  return (
    <Popover open={open} onOpenChange={setOpen}>
      <PopoverTrigger
        render={
          <Button
            type="button"
            variant="outline"
            size="sm"
            aria-label={t('notifications.title')}
            className="relative shrink-0 px-2.5"
          />
        }
      >
        <BellIcon className="size-4" />
        {unreadCount > 0 && (
          <span className="bg-primary text-primary-foreground absolute -top-1.5 -end-1.5 flex h-4 min-w-4 items-center justify-center rounded-full px-1 text-[10px] font-bold">
            {unreadCount > 99 ? '99+' : unreadCount}
          </span>
        )}
      </PopoverTrigger>
      <PopoverContent align="end" className="w-80 p-0 sm:w-96">
        <div className="flex items-center justify-between border-b px-4 py-3">
          <div className="flex items-center gap-2">
            <span className="text-sm font-semibold">
              {t('notifications.title')}
            </span>
            {unreadCount > 0 && (
              <span className="bg-primary/10 text-primary rounded-full px-2 py-0.5 text-xs font-medium">
                {t('notifications.unreadCount', { count: unreadCount })}
              </span>
            )}
          </div>
          {unreadCount > 0 && (
            <Button
              type="button"
              variant="ghost"
              size="xs"
              disabled={markAll.isPending}
              onClick={() => markAll.mutate()}
              className="gap-1 text-xs"
            >
              <CheckCheckIcon className="size-3.5" />
              {t('notifications.markAllRead')}
            </Button>
          )}
        </div>
        <div className="max-h-80 divide-y overflow-y-auto">
          {items.length === 0 ? (
            <p className="text-muted-foreground px-4 py-8 text-center text-sm">
              {t('notifications.empty')}
            </p>
          ) : (
            items.map((item) => (
              <button
                key={item.id}
                type="button"
                onClick={() => {
                  if (!item.isRead) {
                    markRead.mutate(item.id)
                  }
                  setOpen(false)
                  if (item.deepLink) {
                    void navigate({ to: item.deepLink })
                  }
                }}
                className={cn(
                  'hover:bg-muted/60 flex w-full flex-col gap-1 px-4 py-3 text-start transition-colors',
                  !item.isRead && 'bg-primary/5',
                )}
              >
                <div className="flex items-start justify-between gap-2">
                  <span className="text-sm font-medium">
                    {isArabic ? item.titleAr : item.titleEn}
                  </span>
                  {!item.isRead && (
                    <span className="bg-primary mt-1.5 size-2 shrink-0 rounded-full" />
                  )}
                </div>
                <span className="text-muted-foreground line-clamp-2 text-xs">
                  {isArabic ? item.bodyAr : item.bodyEn}
                </span>
                <span className="text-muted-foreground/80 text-[11px]">
                  {formatLocalDateTime(item.createdAtUtc, i18n.language)}
                </span>
              </button>
            ))
          )}
        </div>
      </PopoverContent>
    </Popover>
  )
}
