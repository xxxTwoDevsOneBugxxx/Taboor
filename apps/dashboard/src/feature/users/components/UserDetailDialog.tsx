import * as React from 'react'
import {
  ChevronDownIcon,
  LogOutIcon,
  ShieldAlertIcon,
  Trash2Icon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from '#/components/ui/alert-dialog'
import { Avatar, AvatarFallback } from '#/components/ui/avatar'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import {
  Collapsible,
  CollapsibleContent,
  CollapsibleTrigger,
} from '#/components/ui/collapsible'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
import { ScrollArea } from '#/components/ui/scroll-area'
import { SegmentedControl } from '#/components/ui/segmented-control'
import { Skeleton } from '#/components/ui/skeleton'
import { Spinner } from '#/components/ui/spinner'
import { Tabs, TabsContent } from '#/components/ui/tabs'
import { HistoryChangeList } from '#/feature/history/components/HistoryChangeList'
import { useIntentionalViewTracking } from '#/feature/history/hooks/use-intentional-view-tracking'
import { formatLocalDateTime } from '#/lib/date-format'
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import {
  usePlatformUser,
  useRevokeAllUserSessions,
  useRevokeUserSession,
  useUserActivity,
  useUserSessions,
} from '../hooks/use-users'
import type { UserAccountStatus, UserListItem } from '../users-types'

function getInitials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return 'U'
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase()
  return `${parts[0][0]}${parts[parts.length - 1][0]}`.toUpperCase()
}

export function getUserStatusBadgeVariant(
  status: UserAccountStatus,
): 'success' | 'info' | 'warning' | 'destructive' | 'muted' {
  switch (status) {
    case 'Active':
      return 'success'
    case 'Invited':
      return 'info'
    case 'InvitationExpired':
      return 'warning'
    case 'Blocked':
    case 'Deleted':
      return 'destructive'
    case 'InvitationCancelled':
    default:
      return 'muted'
  }
}

interface UserDetailDialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  user: UserListItem | null
}

export function UserDetailDialog({
  open,
  onOpenChange,
  user,
}: UserDetailDialogProps) {
  const { t, i18n } = useTranslation('users')

  const canViewSessions = useHasPlatformPermission('Platform.Users.ViewSessions')
  const canRevokeSessions = useHasPlatformPermission(
    'Platform.Users.RevokeSessions',
  )
  const canViewActivity = useHasPlatformPermission('Platform.Users.ViewActivity')

  const [activeTab, setActiveTab] = React.useState('overview')
  const [permissionsExpanded, setPermissionsExpanded] = React.useState(false)
  const [activityPage, setActivityPage] = React.useState(1)
  const [sessionToRevoke, setSessionToRevoke] = React.useState<string | null>(
    null,
  )
  const [confirmRevokeAll, setConfirmRevokeAll] = React.useState(false)

  const { data: detail, isLoading } = usePlatformUser(
    open && user ? user.id : null,
  )

  const userViewPayload = React.useMemo(
    () =>
      user
        ? {
            moduleKey: 'users' as const,
            entityType: 'User',
            entityId: user.id,
            resourceName: user.fullName || user.email,
            targetUserId: user.id,
          }
        : null,
    [user],
  )
  useIntentionalViewTracking(
    open && Boolean(user),
    userViewPayload,
    open && user ? `user-detail:${user.id}` : null,
  )
  const { data: sessions, isLoading: isSessionsLoading } = useUserSessions(
    open && user && canViewSessions && activeTab === 'security'
      ? user.id
      : null,
  )
  const { data: activity, isLoading: isActivityLoading } = useUserActivity(
    open && user && canViewActivity && activeTab === 'activity'
      ? user.id
      : null,
    activityPage,
    10,
  )

  const revokeSession = useRevokeUserSession()
  const revokeAllSessions = useRevokeAllUserSessions()

  React.useEffect(() => {
    if (open) {
      setActiveTab('overview')
      setPermissionsExpanded(false)
      setActivityPage(1)
      setSessionToRevoke(null)
      setConfirmRevokeAll(false)
    }
  }, [open, user?.id])

  if (!user) return null

  const formatDate = (iso: string | null | undefined) =>
    iso ? formatLocalDateTime(iso, i18n.language) : '—'

  return (
    <>
      <Dialog open={open} onOpenChange={onOpenChange}>
        <DialogContent className="flex h-[min(86dvh,620px)] w-[min(95vw,860px)] max-w-[min(95vw,860px)] flex-col overflow-hidden sm:max-w-[min(95vw,860px)]">
          <DialogHeader className="shrink-0">
            <div className="flex items-center gap-3.5 text-start">
              <Avatar className="size-11 shrink-0">
                <AvatarFallback className="bg-primary/10 font-semibold text-primary">
                  {getInitials(detail?.fullName ?? user.fullName)}
                </AvatarFallback>
              </Avatar>
              <div className="min-w-0">
                <div className="flex flex-wrap items-center gap-2">
                  <DialogTitle dir="auto" className="truncate">
                    {detail?.fullName ?? user.fullName}
                  </DialogTitle>
                  <Badge
                    variant={getUserStatusBadgeVariant(
                      detail?.status ?? user.status,
                    )}
                  >
                    {t(`status.${detail?.status ?? user.status}`)}
                  </Badge>
                </div>
                <DialogDescription className="mt-0.5 truncate text-start">
                  <span dir="ltr" className="inline-block">
                    {detail?.email ?? user.email}
                  </span>
                </DialogDescription>
              </div>
            </div>
          </DialogHeader>

          {isLoading || !detail ? (
            <div className="flex min-h-0 flex-1 flex-col gap-3 overflow-hidden py-2">
              <Skeleton className="h-10 w-full shrink-0" />
              <Skeleton className="min-h-0 w-full flex-1" />
            </div>
          ) : (
            <Tabs
              value={activeTab}
              onValueChange={setActiveTab}
              className="flex min-h-0 flex-1 flex-col gap-3 overflow-hidden"
            >
              <SegmentedControl
                asTabs
                fullWidth
                value={activeTab}
                onValueChange={setActiveTab}
                ariaLabel={detail.fullName}
                className="shrink-0 overflow-x-auto"
                options={[
                  { value: 'overview', label: t('details.tabs.overview') },
                  { value: 'memberships', label: t('details.tabs.memberships') },
                  { value: 'security', label: t('details.tabs.security') },
                  ...(canViewActivity
                    ? [{ value: 'activity', label: t('details.tabs.activity') }]
                    : []),
                  ...(detail.latestInvitation
                    ? [{ value: 'invitation', label: t('details.tabs.invitation') }]
                    : []),
                ]}
              />

              <ScrollArea className="min-h-0 flex-1">
                <div className="py-1 pe-3">
                <TabsContent value="overview" className="space-y-4">
                  <dl className="grid gap-x-8 gap-y-5 rounded-lg border border-border bg-surface-subtle/40 p-5 sm:grid-cols-2">
                    <div className="space-y-1 text-start">
                      <dt className="text-xs font-medium text-muted-foreground">
                        {t('form.fullName')}
                      </dt>
                      <dd dir="auto" className="text-sm font-semibold text-foreground">
                        {detail.fullName}
                      </dd>
                    </div>
                    <div className="space-y-1 text-start">
                      <dt className="text-xs font-medium text-muted-foreground">
                        {t('form.email')}
                      </dt>
                      <dd className="text-sm font-medium text-foreground">
                        <span dir="ltr" className="inline-block break-all">
                          {detail.email}
                        </span>
                        {detail.pendingEmail && (
                          <span className="ms-2 inline-block text-xs text-warning">
                            ({t('details.pendingEmail', { email: detail.pendingEmail })})
                          </span>
                        )}
                      </dd>
                    </div>
                    <div className="space-y-1 text-start">
                      <dt className="text-xs font-medium text-muted-foreground">
                        {t('form.phoneNumber')}
                      </dt>
                      <dd className="text-sm font-medium text-foreground">
                        <span dir="ltr" className="inline-block">
                          {detail.phoneNumber || '—'}
                        </span>
                      </dd>
                    </div>
                    <div className="space-y-1 text-start">
                      <dt className="text-xs font-medium text-muted-foreground">
                        {t('form.nationalId')}
                      </dt>
                      <dd className="text-sm font-medium text-foreground">
                        <span dir="ltr" className="inline-block">
                          {detail.maskedNationalId || '—'}
                        </span>
                      </dd>
                    </div>
                    <div className="space-y-1 text-start">
                      <dt className="text-xs font-medium text-muted-foreground">
                        {t('form.preferredLanguage')}
                      </dt>
                      <dd className="text-sm font-medium text-foreground">
                        {detail.preferredLanguage === 'ar'
                          ? t('languages.ar')
                          : t('languages.en')}
                      </dd>
                    </div>
                    <div className="space-y-1 text-start">
                      <dt className="text-xs font-medium text-muted-foreground">
                        {t('columns.emailVerification')}
                      </dt>
                      <dd className="text-sm font-medium text-foreground">
                        {detail.emailConfirmed
                          ? t('badges.verified')
                          : t('badges.unverified')}
                      </dd>
                    </div>
                    <div className="space-y-1 text-start">
                      <dt className="text-xs font-medium text-muted-foreground">
                        {t('columns.createdAt')}
                      </dt>
                      <dd className="text-sm font-medium text-foreground">
                        {formatDate(detail.createdAt)}
                      </dd>
                    </div>
                    <div className="space-y-1 text-start">
                      <dt className="text-xs font-medium text-muted-foreground">
                        {t('details.updatedAt')}
                      </dt>
                      <dd className="text-sm font-medium text-foreground">
                        {formatDate(detail.updatedAt)}
                      </dd>
                    </div>
                  </dl>

                  <div className="space-y-4 rounded-lg border border-border bg-surface-subtle/40 p-5">
                    <div className="space-y-2 text-start">
                      <h4 className="text-xs font-medium text-muted-foreground">
                        {t('details.assignedRoles')}
                      </h4>
                      {detail.roles.length === 0 ? (
                        <p className="text-sm text-muted-foreground">
                          {t('details.noRoles')}
                        </p>
                      ) : (
                        <div className="flex flex-wrap gap-2">
                          {detail.roles.map((r) => (
                            <Badge
                              key={r.id}
                              variant={r.isActive ? 'secondary' : 'muted'}
                            >
                              {r.name}
                              {!r.isActive && ` (${t('badges.inactive')})`}
                              {r.isSystemRole && ` · ${t('badges.system')}`}
                            </Badge>
                          ))}
                        </div>
                      )}
                    </div>

                    <Collapsible
                      open={permissionsExpanded}
                      onOpenChange={setPermissionsExpanded}
                      className="border-t border-border/70 pt-3"
                    >
                      <CollapsibleTrigger
                        render={
                          <button
                            type="button"
                            className="flex w-full items-center justify-between gap-2 text-start text-xs font-medium text-muted-foreground transition-colors hover:text-foreground"
                          >
                            <span>
                              {t('details.effectivePermissions')} (
                              {detail.effectivePermissions.length})
                            </span>
                            <ChevronDownIcon
                              className={`size-4 shrink-0 transition-transform duration-200 ${
                                permissionsExpanded ? 'rotate-180' : ''
                              }`}
                            />
                          </button>
                        }
                      />
                      <CollapsibleContent className="pt-3">
                        {detail.effectivePermissions.length === 0 ? (
                          <p className="text-sm text-muted-foreground">
                            {t('details.noPermissions')}
                          </p>
                        ) : (
                          <div className="flex flex-wrap gap-1.5">
                            {detail.effectivePermissions.map((perm) => (
                              <Badge
                                key={perm}
                                variant="outline"
                                className="font-mono text-[11px]"
                              >
                                {perm}
                              </Badge>
                            ))}
                          </div>
                        )}
                      </CollapsibleContent>
                    </Collapsible>
                  </div>
                </TabsContent>

                <TabsContent value="memberships">
                  {detail.memberships.length === 0 ? (
                    <div className="rounded-lg border border-dashed border-border p-6 text-center text-sm text-muted-foreground">
                      {t('memberships.empty')}
                    </div>
                  ) : (
                    <div className="space-y-2">
                      {detail.memberships.map((m) => (
                        <div
                          key={m.membershipId}
                          className="flex items-center justify-between rounded-lg border border-border bg-card p-3"
                        >
                          <div>
                            <p dir="auto" className="font-semibold">
                              {m.tenantName}
                            </p>
                            <p className="text-xs text-muted-foreground">
                              /{m.tenantSlug}
                              {m.jobTitle ? ` · ${m.jobTitle}` : ''}
                            </p>
                          </div>
                          <div className="flex items-center gap-2">
                            <Badge variant="info">
                              {t(`memberships.roles.${m.role}`)}
                            </Badge>
                            <Badge variant={m.isActive ? 'success' : 'muted'}>
                              {m.isActive
                                ? t('badges.active')
                                : t('badges.inactive')}
                            </Badge>
                          </div>
                        </div>
                      ))}
                    </div>
                  )}
                </TabsContent>

                <TabsContent value="security" className="space-y-4">
                  <dl className="grid gap-3 rounded-lg border border-border bg-surface-subtle/40 p-4 sm:grid-cols-2">
                    <div>
                      <dt className="text-xs text-muted-foreground">
                        {t('details.passwordStatus')}
                      </dt>
                      <dd className="mt-0.5 text-sm font-medium">
                        {detail.hasPassword
                          ? t('details.passwordConfigured')
                          : t('details.passwordNotSet')}
                      </dd>
                    </div>
                    <div>
                      <dt className="text-xs text-muted-foreground">
                        {t('columns.lastLogin')}
                      </dt>
                      <dd className="mt-0.5 text-sm font-medium">
                        {formatDate(detail.lastLoginAt)}
                      </dd>
                    </div>
                    <div>
                      <dt className="text-xs text-muted-foreground">
                        {t('details.failedAttempts')}
                      </dt>
                      <dd className="mt-0.5 text-sm font-medium">
                        {detail.accessFailedCount}
                        {detail.isLockedOut &&
                          ` (${t('details.lockedUntil', { date: formatDate(detail.lockoutEnd) })})`}
                      </dd>
                    </div>
                    <div>
                      <dt className="text-xs text-muted-foreground">
                        {t('details.blockingInfo')}
                      </dt>
                      <dd className="mt-0.5 text-sm font-medium">
                        {detail.isBlocked
                          ? `${detail.blockReason || t('status.Blocked')} (${detail.blockedUntil ? formatDate(detail.blockedUntil) : t('block.neverExpires')})`
                          : t('details.notBlocked')}
                      </dd>
                    </div>
                  </dl>

                  {canViewSessions && (
                    <div className="space-y-2.5">
                      <div className="flex items-center justify-between">
                        <h4 className="text-xs font-semibold uppercase tracking-wider text-muted-foreground">
                          {t('details.activeSessions')}
                        </h4>
                        {canRevokeSessions &&
                          (sessions?.length ?? 0) > 0 && (
                            <Button
                              type="button"
                              variant="destructive"
                              size="sm"
                              onClick={() => setConfirmRevokeAll(true)}
                            >
                              <LogOutIcon className="me-1.5 size-3.5" />
                              {t('actions.revokeAllSessions')}
                            </Button>
                          )}
                      </div>

                      {isSessionsLoading ? (
                        <Skeleton className="h-20 w-full" />
                      ) : !sessions || sessions.length === 0 ? (
                        <p className="rounded-lg border border-dashed border-border p-4 text-center text-sm text-muted-foreground">
                          {t('details.noSessions')}
                        </p>
                      ) : (
                        <div className="space-y-2">
                          {sessions.map((s) => (
                            <div
                              key={s.sessionId}
                              className="flex items-center justify-between gap-3 rounded-lg border border-border bg-card p-3"
                            >
                              <div className="min-w-0 flex-1 text-xs">
                                <p className="font-semibold text-foreground">
                                  {s.deviceName ||
                                    [s.browser, s.operatingSystem]
                                      .filter(Boolean)
                                      .join(' · ') ||
                                    s.clientType ||
                                    t('details.unknownDevice')}
                                </p>
                                <p className="text-muted-foreground">
                                  {[
                                    s.clientType,
                                    s.ipAddress,
                                    `${t('details.lastActive')}: ${formatDate(s.lastActiveAt)}`,
                                    `${t('details.expires')}: ${formatDate(s.expiresAt)}`,
                                  ]
                                    .filter(Boolean)
                                    .join(' · ')}
                                </p>
                              </div>
                              {canRevokeSessions && (
                                <Button
                                  type="button"
                                  variant="destructive"
                                  size="icon"
                                  className="size-8"
                                  aria-label={t('actions.revokeSession')}
                                  onClick={() =>
                                    setSessionToRevoke(s.sessionId)
                                  }
                                >
                                  <Trash2Icon className="size-3.5" />
                                </Button>
                              )}
                            </div>
                          ))}
                        </div>
                      )}
                    </div>
                  )}
                </TabsContent>

                {canViewActivity && (
                  <TabsContent value="activity" className="space-y-3">
                    {isActivityLoading ? (
                      <Skeleton className="h-32 w-full" />
                    ) : !activity || activity.items.length === 0 ? (
                      <div className="rounded-lg border border-dashed border-border p-6 text-center text-sm text-muted-foreground">
                        {t('details.noActivity')}
                      </div>
                    ) : (
                      <>
                        <div className="space-y-2">
                          {activity.items.map((log) => (
                            <div
                              key={log.id}
                              className="rounded-lg border border-border bg-card p-3 text-xs"
                            >
                              <div className="flex items-center justify-between gap-2">
                                <span className="font-semibold text-foreground">
                                  {log.eventTitle || log.action}
                                </span>
                                <span className="text-muted-foreground">
                                  {formatDate(log.createdAt)}
                                </span>
                              </div>
                              <p className="mt-1 text-muted-foreground">
                                {log.actorNameSnapshot ||
                                  log.actorEmailSnapshot ||
                                  'System'}{' '}
                                · {log.outcome}
                                {log.ipAddress ? ` · ${log.ipAddress}` : ''}
                              </p>
                              {log.changes && log.changes.length > 0 && (
                                <div className="mt-2">
                                  <HistoryChangeList
                                    changes={log.changes}
                                    compact
                                  />
                                </div>
                              )}
                            </div>
                          ))}
                        </div>
                        {activity.totalPages > 1 && (
                          <div className="flex items-center justify-end gap-2">
                            <Button
                              type="button"
                              variant="outline"
                              size="sm"
                              disabled={activityPage <= 1}
                              onClick={() =>
                                setActivityPage((p) => Math.max(1, p - 1))
                              }
                            >
                              {t('pagination.previous')}
                            </Button>
                            <span className="text-xs text-muted-foreground">
                              {t('pagination.page', {
                                page: activityPage,
                                totalPages: activity.totalPages,
                              })}
                            </span>
                            <Button
                              type="button"
                              variant="outline"
                              size="sm"
                              disabled={activityPage >= activity.totalPages}
                              onClick={() => setActivityPage((p) => p + 1)}
                            >
                              {t('pagination.next')}
                            </Button>
                          </div>
                        )}
                      </>
                    )}
                  </TabsContent>
                )}

                {detail.latestInvitation && (
                  <TabsContent value="invitation">
                    <dl className="grid gap-4 rounded-lg border border-border bg-surface-subtle/40 p-4 sm:grid-cols-2">
                      <div>
                        <dt className="text-xs text-muted-foreground">
                          {t('details.invitationStatus')}
                        </dt>
                        <dd className="mt-0.5 text-sm font-medium">
                          {detail.latestInvitation.status}
                          {detail.latestInvitation.isExpired &&
                            ` (${t('status.InvitationExpired')})`}
                        </dd>
                      </div>
                      <div>
                        <dt className="text-xs text-muted-foreground">
                          {t('details.invitedEmail')}
                        </dt>
                        <dd dir="ltr" className="mt-0.5 text-sm font-medium">
                          {detail.latestInvitation.invitedEmail}
                        </dd>
                      </div>
                      <div>
                        <dt className="text-xs text-muted-foreground">
                          {t('details.invitedBy')}
                        </dt>
                        <dd className="mt-0.5 text-sm font-medium">
                          {detail.latestInvitation.invitedByName || '—'}
                        </dd>
                      </div>
                      <div>
                        <dt className="text-xs text-muted-foreground">
                          {t('details.invitationExpires')}
                        </dt>
                        <dd className="mt-0.5 text-sm font-medium">
                          {formatDate(detail.latestInvitation.expiresAt)}
                        </dd>
                      </div>
                      <div>
                        <dt className="text-xs text-muted-foreground">
                          {t('details.invitationSentAt')}
                        </dt>
                        <dd className="mt-0.5 text-sm font-medium">
                          {formatDate(detail.latestInvitation.sentAt)}
                        </dd>
                      </div>
                      <div>
                        <dt className="text-xs text-muted-foreground">
                          {t('details.invitationAcceptedAt')}
                        </dt>
                        <dd className="mt-0.5 text-sm font-medium">
                          {formatDate(detail.latestInvitation.acceptedAt)}
                        </dd>
                      </div>
                      {detail.latestInvitation.deliveryFailed && (
                        <div className="sm:col-span-2">
                          <div className="flex items-start gap-2 rounded-md border border-destructive/30 bg-destructive/5 p-3 text-xs text-destructive">
                            <ShieldAlertIcon className="mt-0.5 size-4 shrink-0" />
                            <span>
                              {detail.latestInvitation.deliveryError ||
                                t('toasts.createdEmailFailed')}
                            </span>
                          </div>
                        </div>
                      )}
                    </dl>
                  </TabsContent>
                )}
                </div>
              </ScrollArea>
            </Tabs>
          )}
        </DialogContent>
      </Dialog>

      <AlertDialog
        open={Boolean(sessionToRevoke)}
        onOpenChange={(next) => !next && setSessionToRevoke(null)}
      >
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>
              {t('lifecycle.revokeSession.title')}
            </AlertDialogTitle>
            <AlertDialogDescription>
              {t('lifecycle.revokeSession.description')}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel disabled={revokeSession.isPending}>
              {t('form.cancel')}
            </AlertDialogCancel>
            <AlertDialogAction
              variant="destructive"
              disabled={revokeSession.isPending}
              onClick={() => {
                if (!sessionToRevoke) return
                revokeSession.mutate(
                  { id: user.id, sessionId: sessionToRevoke },
                  { onSuccess: () => setSessionToRevoke(null) },
                )
              }}
            >
              {revokeSession.isPending ? (
                <Spinner />
              ) : (
                t('lifecycle.revokeSession.confirm')
              )}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>

      <AlertDialog open={confirmRevokeAll} onOpenChange={setConfirmRevokeAll}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>
              {t('lifecycle.revokeAllSessions.title')}
            </AlertDialogTitle>
            <AlertDialogDescription>
              {t('lifecycle.revokeAllSessions.description', {
                name: user.fullName,
              })}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel disabled={revokeAllSessions.isPending}>
              {t('form.cancel')}
            </AlertDialogCancel>
            <AlertDialogAction
              variant="destructive"
              disabled={revokeAllSessions.isPending}
              onClick={() =>
                revokeAllSessions.mutate(user.id, {
                  onSuccess: () => setConfirmRevokeAll(false),
                })
              }
            >
              {revokeAllSessions.isPending ? (
                <Spinner />
              ) : (
                t('lifecycle.revokeAllSessions.confirm')
              )}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </>
  )
}
