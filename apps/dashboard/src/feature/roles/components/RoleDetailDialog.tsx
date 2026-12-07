import * as React from 'react'
import { ChevronDownIcon, ShieldCheckIcon, ShieldIcon, UsersIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
import { Skeleton } from '#/components/ui/skeleton'
import {
  useGroupedPermissions,
  useHasPlatformPermission,
  usePlatformRole,
} from '../hooks/use-roles'
import type { RoleListItem } from '../roles-types'

interface RoleDetailDialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  role: RoleListItem | null
  onOpenAssignedUsers?: (role: RoleListItem) => void
}

export function RoleDetailDialog({
  open,
  onOpenChange,
  role,
  onOpenAssignedUsers,
}: RoleDetailDialogProps) {
  const { t, i18n } = useTranslation('roles')
  const canViewUsers = useHasPlatformPermission(
    'Platform.Roles.ViewAssignedUsers',
  )

  const { data: detail, isLoading: isDetailLoading } = usePlatformRole(
    open && role ? role.id : null,
  )
  const { data: groupedCatalog } = useGroupedPermissions(open)

  const [collapsedGroups, setCollapsedGroups] = React.useState<Set<string>>(
    () => new Set(),
  )
  const initializedCollapseRef = React.useRef(false)

  const assignedSet = React.useMemo(
    () => new Set(detail?.permissions ?? []),
    [detail?.permissions],
  )

  const assignedGroups = React.useMemo(() => {
    if (!groupedCatalog || assignedSet.size === 0) return []
    return groupedCatalog
      .map((g) => ({
        ...g,
        permissions: g.permissions.filter((p) => assignedSet.has(p.key)),
      }))
      .filter((g) => g.permissions.length > 0)
  }, [groupedCatalog, assignedSet])

  React.useEffect(() => {
    if (!open) {
      initializedCollapseRef.current = false
      setCollapsedGroups(new Set())
      return
    }
    if (assignedGroups.length > 0 && !initializedCollapseRef.current) {
      initializedCollapseRef.current = true
      setCollapsedGroups(new Set(assignedGroups.map((g) => g.group)))
    }
  }, [open, assignedGroups])

  const toggleGroup = (groupKey: string) => {
    setCollapsedGroups((prev) => {
      const next = new Set(prev)
      if (next.has(groupKey)) {
        next.delete(groupKey)
      } else {
        next.add(groupKey)
      }
      return next
    })
  }

  const locale = i18n.language.startsWith('ar') ? 'ar-EG' : 'en-US'
  const formatDate = (iso: string | null | undefined) => {
    if (!iso) return t('details.neverUpdated')
    return new Date(iso).toLocaleString(locale, {
      dateStyle: 'medium',
      timeStyle: 'short',
    })
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="flex max-h-[88dvh] w-[min(95vw,760px)] max-w-[min(95vw,760px)] sm:max-w-[min(95vw,760px)] flex-col gap-0 overflow-hidden border-border p-0 shadow-lg">
        <DialogHeader className="shrink-0 border-b border-border px-6 py-4 pe-12 text-start">
          <div className="flex flex-wrap items-center gap-2.5">
            <DialogTitle
              dir="auto"
              className="text-lg font-bold text-foreground"
            >
              {detail?.name ?? role?.name ?? t('details.title')}
            </DialogTitle>
            {detail && (
              <>
                <Badge variant={detail.isSystemRole ? 'warning' : 'info'}>
                  {detail.isSystemRole ? (
                    <ShieldIcon className="size-3" />
                  ) : null}
                  {detail.isSystemRole
                    ? t('badges.system')
                    : t('badges.custom')}
                </Badge>
                <Badge variant={detail.isActive ? 'success' : 'muted'}>
                  <span
                    aria-hidden="true"
                    className={`size-1.5 rounded-full ${
                      detail.isActive
                        ? 'bg-success'
                        : 'bg-muted-foreground/60'
                    }`}
                  />
                  {detail.isActive ? t('badges.active') : t('badges.inactive')}
                </Badge>
              </>
            )}
          </div>
          <DialogDescription className="text-sm text-muted-foreground">
            {t('details.overview')}
          </DialogDescription>
        </DialogHeader>

        <div className="min-h-0 flex-1 space-y-6 overflow-y-auto px-6 py-5">
          {isDetailLoading ? (
            <div className="space-y-3">
              <Skeleton className="h-20 w-full" />
              <Skeleton className="h-28 w-full" />
            </div>
          ) : detail ? (
            <>
              {/* Clean Role Information Hierarchy */}
              <div className="space-y-4">
                <p dir="auto" className="text-sm leading-relaxed text-foreground">
                  {detail.description || t('details.noDescription')}
                </p>

                <dl className="grid grid-cols-2 gap-x-6 gap-y-3 border-y border-border py-4 text-sm sm:grid-cols-4">
                  <div>
                    <dt className="text-xs font-medium text-muted-foreground">
                      {t('columns.assignedUsers')}
                    </dt>
                    <dd className="mt-1 font-semibold tabular-nums text-foreground">
                      {detail.assignedUsersCount}
                    </dd>
                  </div>
                  <div>
                    <dt className="text-xs font-medium text-muted-foreground">
                      {t('columns.permissions')}
                    </dt>
                    <dd className="mt-1 font-semibold tabular-nums text-foreground">
                      {detail.permissions.length}
                    </dd>
                  </div>
                  <div>
                    <dt className="text-xs font-medium text-muted-foreground">
                      {t('details.createdAt')}
                    </dt>
                    <dd className="mt-1 text-xs font-medium text-foreground">
                      {formatDate(detail.createdAt)}
                    </dd>
                  </div>
                  <div>
                    <dt className="text-xs font-medium text-muted-foreground">
                      {t('details.updatedAt')}
                    </dt>
                    <dd className="mt-1 text-xs font-medium text-foreground">
                      {formatDate(detail.updatedAt)}
                    </dd>
                  </div>
                </dl>
              </div>

              {/* Read-Only Collapsible Assigned Permissions */}
              <div className="space-y-3">
                <div className="flex items-center gap-2">
                  <ShieldCheckIcon className="size-4 text-primary" />
                  <h3 className="text-sm font-semibold text-foreground">
                    {t('details.assignedPermissions')} (
                    {detail.permissions.length})
                  </h3>
                </div>

                {detail.permissions.length === 0 ? (
                  <p className="rounded-lg border border-dashed border-border p-4 text-center text-sm text-muted-foreground">
                    {t('details.noPermissions')}
                  </p>
                ) : (
                  <div className="space-y-2.5">
                    {assignedGroups.map((group) => {
                      const isExpanded = !collapsedGroups.has(group.group)
                      return (
                        <div
                          key={group.group}
                          className="overflow-hidden rounded-xl border border-border bg-card"
                        >
                          <button
                            type="button"
                            aria-expanded={isExpanded}
                            onClick={() => toggleGroup(group.group)}
                            className="flex w-full items-center justify-between gap-2 bg-surface-subtle/50 px-4 py-2.5 text-start hover:bg-surface-subtle"
                          >
                            <span className="flex items-center gap-2 text-sm font-semibold text-foreground">
                              <ChevronDownIcon
                                className={`size-4 text-muted-foreground transition-transform duration-150 ${
                                  isExpanded ? '' : '-rotate-90 rtl:rotate-90'
                                }`}
                              />
                              <span>{group.groupName}</span>
                            </span>
                            <span className="rounded-md border border-border bg-card px-2 py-0.5 text-xs font-semibold tabular-nums text-muted-foreground">
                              {group.permissions.length}
                            </span>
                          </button>

                          {isExpanded && (
                            <div className="divide-y divide-border/60 border-t border-border/70 px-4 py-1">
                              {group.permissions.map((perm) => (
                                <div key={perm.key} className="py-2.5">
                                  <p className="text-sm font-medium text-foreground">
                                    {perm.displayName}
                                  </p>
                                  {perm.description && (
                                    <p className="mt-0.5 text-xs text-muted-foreground">
                                      {perm.description}
                                    </p>
                                  )}
                                </div>
                              ))}
                            </div>
                          )}
                        </div>
                      )
                    })}
                  </div>
                )}
              </div>
            </>
          ) : null}
        </div>

        <DialogFooter className="shrink-0 flex-row items-center justify-between gap-3 border-t border-border bg-surface-subtle/40 px-6 py-4">
          {canViewUsers && role && onOpenAssignedUsers ? (
            <Button
              type="button"
              variant="outline"
              onClick={() => {
                onOpenChange(false)
                onOpenAssignedUsers(role)
              }}
              className="gap-2"
            >
              <UsersIcon className="size-4" />
              <span>{t('actions.viewAssignedUsers')}</span>
            </Button>
          ) : (
            <span />
          )}

          <Button
            type="button"
            variant="secondary"
            onClick={() => onOpenChange(false)}
          >
            {t('details.close')}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}
