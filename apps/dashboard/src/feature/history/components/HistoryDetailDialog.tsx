import * as React from 'react'
import {
  ActivityIcon,
  ClockIcon,
  ExternalLinkIcon,
  GlobeIcon,
  HashIcon,
  LayersIcon,
  LockIcon,
  MessageSquareTextIcon,
  MonitorIcon,
  ShieldCheckIcon,
} from 'lucide-react'
import { Link } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import { Avatar, AvatarFallback } from '#/components/ui/avatar'
import { Badge } from '#/components/ui/badge'
import { Button, buttonVariants } from '#/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
import { Skeleton } from '#/components/ui/skeleton'
import { formatLocalDateTime } from '#/lib/date-format'
import { useHistoryDetail } from '../hooks/use-history'
import { HistoryChangeList } from './HistoryChangeList'

interface HistoryDetailDialogProps {
  historyId: string | null
  open: boolean
  onOpenChange: (open: boolean) => void
}

function getInitials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return 'S'
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase()
  return `${parts[0][0]}${parts[parts.length - 1][0]}`.toUpperCase()
}

function getActionBadgeVariant(
  actionKey: string,
): 'success' | 'info' | 'warning' | 'destructive' | 'muted' {
  switch (actionKey) {
    case 'create':
    case 'activate':
    case 'restore':
    case 'unblock':
      return 'success'
    case 'delete':
    case 'block':
    case 'suspend':
    case 'cancel':
      return 'destructive'
    case 'deactivate':
    case 'security':
      return 'warning'
    case 'view':
      return 'muted'
    default:
      return 'info'
  }
}

export function HistoryDetailDialog({
  historyId,
  open,
  onOpenChange,
}: HistoryDetailDialogProps) {
  const { t, i18n } = useTranslation('history')
  const [lastHistoryId, setLastHistoryId] = React.useState<string | null>(
    historyId,
  )

  if (open && historyId && historyId !== lastHistoryId) {
    setLastHistoryId(historyId)
  }

  const activeHistoryId = open ? historyId : lastHistoryId

  const { data: detail, isLoading, isError, refetch } = useHistoryDetail(
    activeHistoryId,
  )

  const hasLargeDetails = React.useMemo(() => {
    if (!detail) return false
    if (detail.changes.length >= 3) return true
    if (
      detail.changes.some(
        (c) =>
          (c.previousValue?.length ?? 0) >= 60 ||
          (c.newValue?.length ?? 0) >= 60 ||
          (c.previousValue?.includes('\n') ?? false) ||
          (c.newValue?.includes('\n') ?? false),
      )
    ) {
      return true
    }
    if ((detail.reason?.length ?? 0) >= 120) return true
    if (
      detail.metadata &&
      Object.entries(detail.metadata).some(
        ([k, v]) => k.length + (v?.length ?? 0) >= 60,
      )
    ) {
      return true
    }
    return false
  }, [detail])

  const dialogWidthClass = hasLargeDetails
    ? 'w-[min(95vw,980px)] max-w-[min(95vw,980px)] sm:max-w-[min(95vw,980px)]'
    : 'w-[min(95vw,760px)] max-w-[min(95vw,760px)] sm:max-w-[min(95vw,760px)]'

  const formatDateTime = (iso: string) =>
    formatLocalDateTime(iso, i18n.language, true)

  return (
    <Dialog
      open={open}
      onOpenChange={onOpenChange}
      onOpenChangeComplete={(nextOpen) => {
        if (!nextOpen) {
          setLastHistoryId(null)
        }
      }}
    >
      <DialogContent
        className={`flex max-h-[90dvh] flex-col gap-0 overflow-hidden border-border p-0 shadow-lg transition-[width,max-width] duration-200 ${dialogWidthClass}`}
      >
        <DialogHeader className="shrink-0 border-b border-border bg-surface-subtle/40 px-6 py-4 pe-12 text-start">
          <div className="flex flex-wrap items-center gap-2.5">
            <div className="flex size-9 shrink-0 items-center justify-center rounded-lg border border-border bg-card text-primary shadow-2xs">
              <ActivityIcon className="size-4" />
            </div>
            <div className="min-w-0 flex-1">
              <div className="flex flex-wrap items-center gap-2">
                <DialogTitle className="text-base font-bold text-foreground sm:text-lg">
                  {detail ? detail.eventTitle : t('detail.title')}
                </DialogTitle>
                {detail && (
                  <>
                    <Badge variant={getActionBadgeVariant(detail.actionKey)}>
                      {detail.actionLabel}
                    </Badge>
                    <Badge
                      variant={
                        detail.outcome === 'Success' ? 'success' : 'destructive'
                      }
                    >
                      {detail.outcomeLabel}
                    </Badge>
                  </>
                )}
              </div>
              <DialogDescription className="mt-0.5 text-xs text-muted-foreground">
                {detail
                  ? `${detail.moduleLabel} · ${detail.scopeLabel}`
                  : t('detail.subtitle')}
              </DialogDescription>
            </div>
          </div>
        </DialogHeader>

        <div className="min-h-0 flex-1 overflow-y-auto px-6 py-5">
          {isLoading && (
            <div className="space-y-4">
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                <Skeleton className="h-24 w-full rounded-xl" />
                <Skeleton className="h-24 w-full rounded-xl" />
              </div>
              <Skeleton className="h-36 w-full rounded-xl" />
              <Skeleton className="h-28 w-full rounded-xl" />
            </div>
          )}

          {isError && !detail && (
            <div className="flex flex-col items-center justify-center rounded-xl border border-dashed border-border py-12 text-center">
              <p className="text-sm font-semibold text-foreground">
                {t('states.errorTitle')}
              </p>
              <p className="mt-1 text-xs text-muted-foreground">
                {t('states.errorDescription')}
              </p>
              <Button
                type="button"
                variant="outline"
                size="sm"
                className="mt-4"
                onClick={() => void refetch()}
              >
                {t('states.retry')}
              </Button>
            </div>
          )}

          {detail && (
            <div className="space-y-6">
              {/* Actor & Resource Summary Cards */}
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                <div className="flex items-start gap-3 rounded-xl border border-border bg-card p-4 shadow-2xs">
                  <Avatar className="size-10 shrink-0 border border-border">
                    <AvatarFallback className="bg-primary/10 text-xs font-bold text-primary">
                      {getInitials(detail.actorDisplayName)}
                    </AvatarFallback>
                  </Avatar>
                  <div className="min-w-0 flex-1 space-y-1">
                    <div className="text-[11px] font-medium uppercase tracking-wide text-muted-foreground">
                      {t('detail.actor')}
                    </div>
                    <div className="truncate text-sm font-semibold text-foreground">
                      {detail.actorDisplayName}
                    </div>
                    {detail.actorEmail && (
                      <div className="truncate text-xs text-muted-foreground">
                        {detail.actorEmail}
                      </div>
                    )}
                    <div className="flex items-center gap-1.5 pt-1 text-xs text-muted-foreground tabular-nums">
                      <ClockIcon className="size-3.5 shrink-0" />
                      <span>{formatDateTime(detail.createdAt)}</span>
                    </div>
                  </div>
                </div>

                <div className="flex flex-col justify-between gap-3 rounded-xl border border-border bg-card p-4 shadow-2xs">
                  <div className="space-y-1">
                    <div className="flex items-center justify-between gap-2">
                      <span className="text-[11px] font-medium uppercase tracking-wide text-muted-foreground">
                        {t('detail.resource')}
                      </span>
                      <Badge variant="outline" className="text-[11px]">
                        <LayersIcon className="me-1 size-3" />
                        {detail.moduleLabel}
                      </Badge>
                    </div>
                    <div
                      className="break-words text-sm font-semibold text-foreground"
                      title={detail.resourceName || detail.entityId}
                    >
                      {detail.resourceName ||
                        (/^\d+$/.test(detail.entityId)
                          ? `#${detail.entityId}`
                          : /^[0-9a-f]{8}-[0-9a-f]{4}-/i.test(detail.entityId)
                            ? `${detail.entityId.slice(0, 8)}…`
                            : detail.entityId)}
                    </div>
                    {detail.resourceName && detail.entityId && (
                      <div className="truncate font-mono text-[11px] text-muted-foreground">
                        {detail.entityType}: {detail.entityId}
                      </div>
                    )}
                  </div>

                  {detail.canNavigateToResource && detail.resourceRoute && (
                    <div className="flex justify-end pt-1">
                      <Link
                        to={detail.resourceRoute as '/'}
                        onClick={() => onOpenChange(false)}
                        className={buttonVariants({
                          variant: 'outline',
                          size: 'sm',
                        })}
                      >
                        <ExternalLinkIcon className="me-1.5 size-3.5" />
                        {t('detail.openResource')}
                      </Link>
                    </div>
                  )}
                </div>
              </div>

              {/* Reason Callout (if any) */}
              {detail.reason && (
                <div className="flex items-start gap-2.5 rounded-xl border border-warning/30 bg-warning/10 p-3.5 text-xs">
                  <MessageSquareTextIcon className="mt-0.5 size-4 shrink-0 text-warning-foreground" />
                  <div className="min-w-0 space-y-0.5">
                    <div className="font-semibold text-foreground">
                      {t('detail.reason')}
                    </div>
                    <div className="break-words text-muted-foreground">
                      {detail.reason}
                    </div>
                  </div>
                </div>
              )}

              {/* Field Changes */}
              <section className="space-y-3">
                <div className="flex items-center justify-between gap-2">
                  <h4 className="text-sm font-semibold text-foreground">
                    {t('detail.changesTitle')}
                  </h4>
                  {detail.changes.length > 0 && (
                    <Badge variant="secondary" className="tabular-nums">
                      {detail.changes.length}
                    </Badge>
                  )}
                </div>
                <HistoryChangeList
                  changes={detail.changes}
                  emptyMessage={t('detail.noChanges')}
                />
              </section>

              {/* Technical & Security Metadata */}
              <section className="space-y-3">
                <h4 className="flex items-center gap-1.5 text-sm font-semibold text-foreground">
                  <LockIcon className="size-3.5 text-muted-foreground" />
                  {t('detail.technicalMetadata')}
                </h4>

                {!detail.canViewSensitiveData ? (
                  <div className="flex items-center gap-2.5 rounded-xl border border-dashed border-border bg-muted/30 p-3.5 text-xs text-muted-foreground">
                    <LockIcon className="size-4 shrink-0" />
                    <span>{t('detail.metadataRestricted')}</span>
                  </div>
                ) : (
                  <div className="grid grid-cols-1 gap-3 rounded-xl border border-border bg-surface-subtle/40 p-4 text-xs sm:grid-cols-2">
                    <div className="space-y-1">
                      <div className="flex items-center gap-1.5 text-muted-foreground">
                        <GlobeIcon className="size-3.5 shrink-0" />
                        <span>{t('detail.ipAddress')}</span>
                      </div>
                      <div className="rounded-md border border-border/70 bg-background px-2.5 py-1.5 font-mono text-[11px] text-foreground">
                        {detail.ipAddress || '—'}
                      </div>
                    </div>

                    <div className="space-y-1">
                      <div className="flex items-center gap-1.5 text-muted-foreground">
                        <HashIcon className="size-3.5 shrink-0" />
                        <span>{t('detail.correlationId')}</span>
                      </div>
                      <div className="break-all rounded-md border border-border/70 bg-background px-2.5 py-1.5 font-mono text-[11px] text-foreground">
                        {detail.correlationId || '—'}
                      </div>
                    </div>

                    <div className="space-y-1 sm:col-span-2">
                      <div className="flex items-center gap-1.5 text-muted-foreground">
                        <MonitorIcon className="size-3.5 shrink-0" />
                        <span>{t('detail.userAgent')}</span>
                      </div>
                      <div className="break-words rounded-md border border-border/70 bg-background px-2.5 py-1.5 font-mono text-[11px] text-foreground">
                        {detail.userAgent || '—'}
                      </div>
                    </div>

                    <div className="space-y-1 sm:col-span-2">
                      <div className="flex items-center gap-1.5 text-muted-foreground">
                        <ShieldCheckIcon className="size-3.5 shrink-0" />
                        <span>{t('detail.retention')}</span>
                      </div>
                      <div className="rounded-md border border-border/70 bg-background px-2.5 py-1.5 text-[11px] font-medium text-foreground">
                        {detail.retentionExpiresAt
                          ? t('detail.retentionExpires', {
                              date: formatDateTime(detail.retentionExpiresAt),
                              version: detail.retentionPolicyVersion,
                            })
                          : t('detail.retentionIndefinite', {
                              version: detail.retentionPolicyVersion,
                            })}
                      </div>
                    </div>
                  </div>
                )}

                {detail.metadata && Object.keys(detail.metadata).length > 0 && (
                  <div className="rounded-xl border border-border bg-surface-subtle/40 p-4 text-xs">
                    <div className="mb-2.5 font-semibold text-foreground">
                      {t('detail.additionalMetadata')}
                    </div>
                    <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-2">
                      {Object.entries(detail.metadata).map(([k, v]) => {
                        const isWide = (v?.length ?? 0) >= 50 || (v?.includes('\n') ?? false)
                        return (
                          <div
                            key={k}
                            className={`min-w-0 rounded-md border border-border/70 bg-background px-2.5 py-1.5 ${isWide ? 'sm:col-span-2' : ''}`}
                          >
                            <div className="text-[11px] text-muted-foreground">
                              {k}
                            </div>
                            <div className="mt-0.5 max-h-48 overflow-y-auto whitespace-pre-wrap break-words font-mono text-[11px] text-foreground">
                              {v ?? '—'}
                            </div>
                          </div>
                        )
                      })}
                    </div>
                  </div>
                )}
              </section>
            </div>
          )}
        </div>
      </DialogContent>
    </Dialog>
  )
}
