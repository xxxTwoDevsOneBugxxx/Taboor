import * as React from 'react'
import {
  ArrowDownUpIcon,
  BanIcon,
  BriefcaseBusinessIcon,
  ChevronLeftIcon,
  ChevronRightIcon,
  CircleCheckIcon,
  CrownIcon,
  EyeIcon,
  KeyRoundIcon,
  PencilIcon,
  SearchIcon,
  ShieldCheckIcon,
  ShieldIcon,
  Trash2Icon,
  UserRoundIcon,
  UsersIcon,
  XIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
import { ResponsiveRowActions } from '#/components/ui/responsive-row-actions'
import type { RowActionItem } from '#/components/ui/responsive-row-actions'
import { SegmentedControl } from '#/components/ui/segmented-control'
import { Skeleton } from '#/components/ui/skeleton'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '#/components/ui/table'
import { useHasPlatformPermission, usePlatformRoles } from '../hooks/use-roles'
import type { RoleListItem } from '../roles-types'
import { RoleAssignedUsersDialog } from './RoleAssignedUsersDialog'
import { RoleDetailDialog } from './RoleDetailDialog'
import { RoleFormDialog } from './RoleFormDialog'
import { RoleLifecycleDialogs } from './RoleLifecycleDialogs'
import type { RoleLifecycleAction } from './RoleLifecycleDialogs'
import { RolePermissionsDialog } from './RolePermissionsDialog'

function getRoleIcon(roleName: string) {
  switch (roleName.trim().toLowerCase()) {
    case 'admin':
      return CrownIcon
    case 'platformadmin':
      return ShieldCheckIcon
    case 'business':
      return BriefcaseBusinessIcon
    case 'customer':
      return UsersIcon
    case 'user':
      return UserRoundIcon
    default:
      return ShieldIcon
  }
}

export function RolesTable() {
  const { t, i18n } = useTranslation('roles')
  const isRtl = i18n.language.startsWith('ar')

  const canEdit = useHasPlatformPermission('Platform.Roles.Edit')
  const canActivate = useHasPlatformPermission('Platform.Roles.Activate')
  const canDeactivate = useHasPlatformPermission('Platform.Roles.Deactivate')
  const canDelete = useHasPlatformPermission('Platform.Roles.Delete')
  const canManagePermissions = useHasPlatformPermission(
    'Platform.Roles.ManagePermissions',
  )
  const canViewUsers = useHasPlatformPermission(
    'Platform.Roles.ViewAssignedUsers',
  )

  const [search, setSearch] = React.useState('')
  const [statusFilter, setStatusFilter] = React.useState<
    'all' | 'active' | 'inactive'
  >('all')
  const [typeFilter, setTypeFilter] = React.useState<
    'all' | 'system' | 'custom'
  >('all')
  const [sortBy, setSortBy] = React.useState<string>('name')
  const [sortDescending, setSortDescending] = React.useState(false)
  const [pageNumber, setPageNumber] = React.useState(1)
  const pageSize = 10

  const [detailRole, setDetailRole] = React.useState<RoleListItem | null>(null)
  const [assignedUsersRole, setAssignedUsersRole] =
    React.useState<RoleListItem | null>(null)
  const [editRole, setEditRole] = React.useState<RoleListItem | null>(null)
  const [permissionsRole, setPermissionsRole] =
    React.useState<RoleListItem | null>(null)
  const [lifecycleState, setLifecycleState] = React.useState<{
    role: RoleListItem | null
    action: RoleLifecycleAction
  }>({ role: null, action: null })

  const queryParams = React.useMemo(
    () => ({
      pageNumber,
      pageSize,
      search: search.trim() || undefined,
      isActive:
        statusFilter === 'all' ? null : statusFilter === 'active',
      isSystemRole:
        typeFilter === 'all' ? null : typeFilter === 'system',
      sortBy,
      sortDescending,
    }),
    [pageNumber, pageSize, search, statusFilter, typeFilter, sortBy, sortDescending],
  )

  const { data, isLoading, isError, refetch } = usePlatformRoles(queryParams)

  const toggleSort = (column: string) => {
    if (sortBy === column) {
      setSortDescending((prev) => !prev)
    } else {
      setSortBy(column)
      setSortDescending(false)
    }
    setPageNumber(1)
  }

  const resetFilters = () => {
    setSearch('')
    setStatusFilter('all')
    setTypeFilter('all')
    setPageNumber(1)
  }

  const hasFilters =
    search.trim().length > 0 || statusFilter !== 'all' || typeFilter !== 'all'

  const locale = i18n.language.startsWith('ar') ? 'ar-EG' : 'en-US'
  const formatDate = (iso: string) =>
    new Date(iso).toLocaleDateString(locale, { dateStyle: 'medium' })

  const getDeleteBlockedReason = (role: RoleListItem): string | null => {
    if (role.isSystemRole) return t('lifecycle.prohibitedSystem')
    if (role.isActive) return t('lifecycle.prohibitedActiveDelete')
    if (role.assignedUsersCount > 0) {
      return t('lifecycle.prohibitedAssignedDelete', {
        count: role.assignedUsersCount,
      })
    }
    return null
  }

  const from = data && data.totalCount > 0 ? (data.pageNumber - 1) * data.pageSize + 1 : 0
  const to = data ? Math.min(data.pageNumber * data.pageSize, data.totalCount) : 0

  return (
    <>
      <div className="rounded-xl border border-border bg-card overflow-hidden">
        {/* Toolbar */}
        <div className="flex flex-wrap items-center justify-between gap-3 border-b border-border bg-card p-4">
          <div className="flex flex-1 flex-wrap items-center gap-3">
            <div className="relative w-full sm:w-80 lg:w-96">
              <SearchIcon className="pointer-events-none absolute top-1/2 start-3.5 size-4 -translate-y-1/2 text-muted-foreground" />
              <Input
                value={search}
                onChange={(e) => {
                  setSearch(e.target.value)
                  setPageNumber(1)
                }}
                placeholder={t('searchPlaceholder')}
                className="ps-10 pe-9"
              />
              {search && (
                <button
                  type="button"
                  onClick={() => {
                    setSearch('')
                    setPageNumber(1)
                  }}
                  aria-label={t('filters.reset')}
                  className="absolute top-1/2 end-2.5 -translate-y-1/2 rounded p-1 text-muted-foreground hover:bg-muted hover:text-foreground"
                >
                  <XIcon className="size-3.5" />
                </button>
              )}
            </div>

            {/* Status Filter */}
            <SegmentedControl
              value={statusFilter}
              onValueChange={(status) => {
                setStatusFilter(status)
                setPageNumber(1)
              }}
              ariaLabel={t('filters.status')}
              options={[
                { value: 'all', label: t('filters.allStatuses') },
                { value: 'active', label: t('filters.active') },
                { value: 'inactive', label: t('filters.inactive') },
              ]}
            />

            {/* Type Filter */}
            <SegmentedControl
              value={typeFilter}
              onValueChange={(type) => {
                setTypeFilter(type)
                setPageNumber(1)
              }}
              ariaLabel={t('filters.type')}
              options={[
                { value: 'all', label: t('filters.allTypes') },
                { value: 'system', label: t('filters.system') },
                { value: 'custom', label: t('filters.custom') },
              ]}
            />
          </div>

          {hasFilters && (
            <Button
              type="button"
              variant="outline"
              size="sm"
              onClick={resetFilters}
              className="gap-1.5"
            >
              <XIcon className="size-3.5" />
              {t('filters.reset')}
            </Button>
          )}
        </div>

        {/* Table / States */}
        {isLoading ? (
          <div className="space-y-2.5 p-4">
            <Skeleton className="h-11 w-full" />
            <Skeleton className="h-13 w-full" />
            <Skeleton className="h-13 w-full" />
            <Skeleton className="h-13 w-full" />
          </div>
        ) : isError ? (
          <div className="m-4 rounded-lg border border-destructive/30 bg-destructive/5 p-8 text-center">
            <p className="text-base font-semibold text-destructive">
              {t('error.title')}
            </p>
            <p className="mt-1 text-sm text-muted-foreground">
              {t('error.description')}
            </p>
            <Button
              type="button"
              variant="outline"
              size="sm"
              onClick={() => void refetch()}
              className="mt-4"
            >
              {t('error.retry')}
            </Button>
          </div>
        ) : !data || data.items.length === 0 ? (
          <div className="m-4 rounded-lg border border-dashed border-border bg-surface-subtle/30 p-12 text-center">
            <ShieldCheckIcon className="mx-auto size-10 text-muted-foreground/60" />
            <p className="mt-3 text-base font-semibold text-foreground">
              {t('empty.title')}
            </p>
            <p className="mt-1 text-sm text-muted-foreground">
              {t('empty.description')}
            </p>
          </div>
        ) : (
          <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>
                    <button
                      type="button"
                      onClick={() => toggleSort('name')}
                      className="inline-flex items-center gap-1 font-medium hover:text-foreground"
                    >
                      {t('columns.name')}
                      <ArrowDownUpIcon className="size-3.5 text-muted-foreground" />
                    </button>
                  </TableHead>
                  <TableHead className="hidden lg:table-cell">
                    {t('columns.description')}
                  </TableHead>
                  <TableHead>{t('columns.type')}</TableHead>
                  <TableHead>{t('columns.status')}</TableHead>
                  <TableHead>
                    <button
                      type="button"
                      onClick={() => toggleSort('assignedUsersCount')}
                      className="inline-flex items-center gap-1 font-medium hover:text-foreground"
                    >
                      {t('columns.assignedUsers')}
                      <ArrowDownUpIcon className="size-3.5 text-muted-foreground" />
                    </button>
                  </TableHead>
                  <TableHead>
                    <button
                      type="button"
                      onClick={() => toggleSort('permissionsCount')}
                      className="inline-flex items-center gap-1 font-medium hover:text-foreground"
                    >
                      {t('columns.permissions')}
                      <ArrowDownUpIcon className="size-3.5 text-muted-foreground" />
                    </button>
                  </TableHead>
                  <TableHead className="hidden lg:table-cell">
                    <button
                      type="button"
                      onClick={() => toggleSort('createdAt')}
                      className="inline-flex items-center gap-1 font-medium hover:text-foreground"
                    >
                      {t('columns.createdAt')}
                      <ArrowDownUpIcon className="size-3.5 text-muted-foreground" />
                    </button>
                  </TableHead>
                  <TableHead className="w-px text-end">{t('columns.actions')}</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {data.items.map((role) => {
                  const deleteBlockedReason = getDeleteBlockedReason(role)
                  const RoleIcon = getRoleIcon(role.name)
                  const rowActions: RowActionItem[] = [
                    {
                      id: 'view-details',
                      label: t('actions.viewDetails'),
                      icon: EyeIcon,
                      priority: 1,
                      onSelect: () => setDetailRole(role),
                    },
                    {
                      id: 'edit',
                      label: t('actions.edit'),
                      icon: PencilIcon,
                      priority: 2,
                      visible: canEdit && !role.isSystemRole,
                      onSelect: () => setEditRole(role),
                    },
                    {
                      id: 'manage-permissions',
                      label: t('actions.managePermissions'),
                      icon: KeyRoundIcon,
                      priority: 3,
                      visible: canManagePermissions && !role.isSystemRole,
                      onSelect: () => setPermissionsRole(role),
                    },
                    {
                      id: 'assigned-users',
                      label: t('actions.viewAssignedUsers'),
                      icon: UsersIcon,
                      priority: 4,
                      visible: canViewUsers,
                      onSelect: () => setAssignedUsersRole(role),
                    },
                    {
                      id: 'activate',
                      label: t('actions.activate'),
                      icon: CircleCheckIcon,
                      priority: 5,
                      visible: !role.isSystemRole && !role.isActive && canActivate,
                      separatorBefore: true,
                      onSelect: () =>
                        setLifecycleState({
                          role,
                          action: 'activate',
                        }),
                    },
                    {
                      id: 'deactivate',
                      label: t('actions.deactivate'),
                      icon: BanIcon,
                      priority: 5,
                      visible: !role.isSystemRole && role.isActive && canDeactivate,
                      separatorBefore: true,
                      onSelect: () =>
                        setLifecycleState({
                          role,
                          action: 'deactivate',
                        }),
                    },
                    {
                      id: 'delete',
                      label: t('actions.delete'),
                      icon: Trash2Icon,
                      priority: 6,
                      visible: canDelete && !role.isSystemRole,
                      disabled: Boolean(deleteBlockedReason),
                      disabledReason: deleteBlockedReason ?? undefined,
                      variant: 'destructive',
                      separatorBefore: true,
                      onSelect: () =>
                        setLifecycleState({
                          role,
                          action: 'delete',
                        }),
                    },
                  ]

                  return (
                    <TableRow key={role.id}>
                      <TableCell>
                        <div className="flex items-center gap-3">
                          <span className="flex size-8.5 shrink-0 items-center justify-center rounded-lg border border-border/70 bg-secondary/60 text-primary">
                            <RoleIcon className="size-4" />
                          </span>
                          <span
                            dir="auto"
                            className="font-semibold text-foreground"
                          >
                            {role.name}
                          </span>
                        </div>
                      </TableCell>
                      <TableCell className="hidden max-w-[260px] 2xl:max-w-md truncate text-muted-foreground lg:table-cell">
                        <span dir="auto">{role.description || '—'}</span>
                      </TableCell>
                      <TableCell>
                        <Badge
                          variant={role.isSystemRole ? 'warning' : 'info'}
                        >
                          {role.isSystemRole ? (
                            <ShieldIcon className="size-3" />
                          ) : null}
                          {role.isSystemRole
                            ? t('badges.system')
                            : t('badges.custom')}
                        </Badge>
                      </TableCell>
                      <TableCell>
                        <Badge variant={role.isActive ? 'success' : 'muted'}>
                          <span
                            aria-hidden="true"
                            className={`size-1.5 rounded-full ${
                              role.isActive
                                ? 'bg-success'
                                : 'bg-muted-foreground/60'
                            }`}
                          />
                          {role.isActive
                            ? t('badges.active')
                            : t('badges.inactive')}
                        </Badge>
                      </TableCell>
                      <TableCell className="font-medium tabular-nums text-foreground">
                        {role.assignedUsersCount}
                      </TableCell>
                      <TableCell>
                        <span className="inline-flex min-w-[2.25rem] items-center justify-center rounded-md border border-border bg-secondary/50 px-2 py-0.5 text-xs font-semibold tabular-nums text-foreground">
                          {role.permissionsCount}
                        </span>
                      </TableCell>
                      <TableCell className="hidden text-muted-foreground tabular-nums lg:table-cell">
                        {formatDate(role.createdAt)}
                      </TableCell>
                      <TableCell className="w-px text-end">
                        <ResponsiveRowActions
                          actions={rowActions}
                          menuLabel={t('actions.openMenu')}
                        />
                      </TableCell>
                    </TableRow>
                  )
                })}
              </TableBody>
            </Table>
        )}

        {/* Pagination */}
        {data && data.totalCount > 0 && (
          <div className="flex flex-wrap items-center justify-between gap-3 border-t border-border bg-surface-subtle/40 px-4 py-3 text-sm text-muted-foreground">
            <span className="font-medium">
              {t('pagination.showing', {
                from,
                to,
                total: data.totalCount,
              })}
            </span>
            <div className="flex items-center gap-2">
              <Button
                type="button"
                variant="outline"
                size="sm"
                disabled={data.pageNumber <= 1}
                onClick={() => setPageNumber((p) => p - 1)}
                className="gap-1"
              >
                {isRtl ? (
                  <ChevronRightIcon className="size-4" />
                ) : (
                  <ChevronLeftIcon className="size-4" />
                )}
                <span>{t('pagination.previous')}</span>
              </Button>
              <span className="rounded-md border border-border bg-card px-2.5 py-1 text-xs font-semibold tabular-nums text-foreground">
                {t('pagination.page', {
                  page: data.pageNumber,
                  totalPages: data.totalPages || 1,
                })}
              </span>
              <Button
                type="button"
                variant="outline"
                size="sm"
                disabled={data.pageNumber >= data.totalPages}
                onClick={() => setPageNumber((p) => p + 1)}
                className="gap-1"
              >
                <span>{t('pagination.next')}</span>
                {isRtl ? (
                  <ChevronLeftIcon className="size-4" />
                ) : (
                  <ChevronRightIcon className="size-4" />
                )}
              </Button>
            </div>
          </div>
        )}
      </div>

      <RoleDetailDialog
        open={Boolean(detailRole)}
        onOpenChange={(open) => !open && setDetailRole(null)}
        role={detailRole}
        onOpenAssignedUsers={(r) => setAssignedUsersRole(r)}
      />

      <RoleAssignedUsersDialog
        open={Boolean(assignedUsersRole)}
        onOpenChange={(open) => !open && setAssignedUsersRole(null)}
        role={assignedUsersRole}
      />

      <RoleFormDialog
        open={Boolean(editRole)}
        onOpenChange={(open) => !open && setEditRole(null)}
        role={editRole}
      />

      <RolePermissionsDialog
        open={Boolean(permissionsRole)}
        onOpenChange={(open) => !open && setPermissionsRole(null)}
        role={permissionsRole}
      />

      <RoleLifecycleDialogs
        role={lifecycleState.role}
        action={lifecycleState.action}
        onClose={() => setLifecycleState({ role: null, action: null })}
      />
    </>
  )
}
