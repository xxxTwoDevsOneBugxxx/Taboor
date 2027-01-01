import * as React from 'react'
import {
  ArrowDownUpIcon,
  BanIcon,
  BuildingIcon,
  CheckCircle2Icon,
  ChevronLeftIcon,
  ChevronRightIcon,
  EyeIcon,
  KeyRoundIcon,
  LogOutIcon,
  MailCheckIcon,
  MailIcon,
  PencilIcon,
  RotateCcwIcon,
  SearchIcon,
  SendIcon,
  ShieldAlertIcon,
  SlidersHorizontalIcon,
  Trash2Icon,
  UsersIcon,
  XCircleIcon,
  XIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Avatar, AvatarFallback } from '#/components/ui/avatar'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from '#/components/ui/popover'
import { ResponsiveRowActions } from '#/components/ui/responsive-row-actions'
import type { RowActionItem } from '#/components/ui/responsive-row-actions'
import { SegmentedControl } from '#/components/ui/segmented-control'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { Skeleton } from '#/components/ui/skeleton'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '#/components/ui/table'
import { useAuthStore } from '#/feature/auth/auth-store'
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import { usePlatformUsers } from '../hooks/use-users'
import type { UserAccountStatus, UserListItem } from '../users-types'
import { BlockUserDialog } from './BlockUserDialog'
import { ChangeUserEmailDialog } from './ChangeUserEmailDialog'
import { ManageUserMembershipsDialog } from './ManageUserMembershipsDialog'
import { ManageUserRolesDialog } from './ManageUserRolesDialog'
import { RoleMultiSelect } from './RoleMultiSelect'
import { getUserStatusBadgeVariant, UserDetailDialog } from './UserDetailDialog'
import { UserFormDialog } from './UserFormDialog'
import { UserLifecycleDialogs } from './UserLifecycleDialogs'
import type { UserLifecycleAction } from './UserLifecycleDialogs'
import { UsersSummaryCards } from './UsersSummaryCards'

function getInitials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return 'U'
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase()
  return `${parts[0][0]}${parts[parts.length - 1][0]}`.toUpperCase()
}

function hasBusinessContext(user: UserListItem): boolean {
  if (user.membershipsCount > 0) return true
  return user.roles.some((r) => {
    const name = r.name.toLowerCase()
    return name === 'business' || name.includes('business') || name.includes('staff')
  })
}

export function UsersTable() {
  const { t, i18n } = useTranslation('users')
  const isRtl = i18n.dir() === 'rtl'
  const currentUserId = useAuthStore((s) => s.user?.id)

  const canEdit = useHasPlatformPermission('Platform.Users.Edit')
  const canChangeEmail = useHasPlatformPermission('Platform.Users.ChangeEmail')
  const canManageRoles = useHasPlatformPermission('Platform.Users.ManageRoles')
  const canManageMemberships = useHasPlatformPermission(
    'Platform.Users.ManageMemberships',
  )
  const canResendInvitation = useHasPlatformPermission(
    'Platform.Users.ResendInvitation',
  )
  const canCancelInvitation = useHasPlatformPermission(
    'Platform.Users.CancelInvitation',
  )
  const canBlock = useHasPlatformPermission('Platform.Users.Block')
  const canUnblock = useHasPlatformPermission('Platform.Users.Unblock')
  const canResetPassword = useHasPlatformPermission(
    'Platform.Users.ResetPassword',
  )
  const canRevokeSessions = useHasPlatformPermission(
    'Platform.Users.RevokeSessions',
  )
  const canDelete = useHasPlatformPermission('Platform.Users.Delete')
  const canViewDeleted = useHasPlatformPermission('Platform.Users.ViewDeleted')
  const canRestore = useHasPlatformPermission('Platform.Users.Restore')
  const canPermanentDelete = useHasPlatformPermission(
    'Platform.Users.PermanentDelete',
  )

  const [viewMode, setViewMode] = React.useState<'all' | 'deleted'>('all')
  const [searchInput, setSearchInput] = React.useState('')
  const [debouncedSearch, setDebouncedSearch] = React.useState('')
  const [statusFilter, setStatusFilter] = React.useState<
    UserAccountStatus | 'all'
  >('all')
  const [selectedRoleIds, setSelectedRoleIds] = React.useState<string[]>([])
  const [emailFilter, setEmailFilter] = React.useState<
    'all' | 'verified' | 'unverified'
  >('all')
  const [sortBy, setSortBy] = React.useState<
    'fullName' | 'email' | 'createdAt' | 'lastLoginAt' | 'deletedAt'
  >('createdAt')
  const [sortDescending, setSortDescending] = React.useState(true)
  const [pageNumber, setPageNumber] = React.useState(1)
  const pageSize = 10

  const [detailUser, setDetailUser] = React.useState<UserListItem | null>(null)
  const [editUser, setEditUser] = React.useState<UserListItem | null>(null)
  const [rolesUser, setRolesUser] = React.useState<UserListItem | null>(null)
  const [membershipsUser, setMembershipsUser] =
    React.useState<UserListItem | null>(null)
  const [emailUser, setEmailUser] = React.useState<UserListItem | null>(null)
  const [blockUser, setBlockUser] = React.useState<UserListItem | null>(null)
  const [lifecycleState, setLifecycleState] = React.useState<{
    user: UserListItem | null
    action: UserLifecycleAction
  }>({ user: null, action: null })

  React.useEffect(() => {
    const timer = setTimeout(() => {
      setDebouncedSearch(searchInput)
      setPageNumber(1)
    }, 250)
    return () => clearTimeout(timer)
  }, [searchInput])

  const deletedOnly = viewMode === 'deleted' && canViewDeleted

  const { data, isLoading, isError, refetch } = usePlatformUsers({
    pageNumber,
    pageSize,
    search: debouncedSearch,
    status: deletedOnly ? 'all' : statusFilter,
    roleIds: selectedRoleIds,
    emailConfirmed:
      emailFilter === 'all' ? null : emailFilter === 'verified',
    deletedOnly,
    sortBy: deletedOnly && sortBy === 'createdAt' ? 'deletedAt' : sortBy,
    sortDescending,
  })

  const toggleSort = (
    column: 'fullName' | 'email' | 'createdAt' | 'lastLoginAt' | 'deletedAt',
  ) => {
    if (sortBy === column) {
      setSortDescending((prev) => !prev)
    } else {
      setSortBy(column)
      setSortDescending(column === 'createdAt' || column === 'deletedAt')
    }
    setPageNumber(1)
  }

  const hasFilters =
    Boolean(searchInput.trim()) ||
    (!deletedOnly && statusFilter !== 'all') ||
    selectedRoleIds.length > 0 ||
    emailFilter !== 'all'

  const resetFilters = () => {
    setSearchInput('')
    setDebouncedSearch('')
    setStatusFilter('all')
    setSelectedRoleIds([])
    setEmailFilter('all')
    setPageNumber(1)
  }

  const formatDate = (iso: string | null) => {
    if (!iso) return '—'
    return new Date(iso).toLocaleDateString(
      i18n.language.startsWith('ar') ? 'ar-EG' : 'en-US',
      { year: 'numeric', month: 'short', day: 'numeric' },
    )
  }

  return (
    <>
      <div className="space-y-4">
        <UsersSummaryCards
          selectedStatus={statusFilter}
          isDeletedView={deletedOnly}
          onSelectStatus={(nextStatus) => {
            setViewMode('all')
            setStatusFilter(nextStatus)
            setPageNumber(1)
          }}
        />

        <div className="min-w-0 overflow-hidden rounded-xl border border-border bg-card shadow-xs">
        {/* Fluid Container-Responsive Toolbar */}
        {(() => {
          const activeSecondaryCount =
            (!deletedOnly && statusFilter !== 'all' ? 1 : 0) +
            (selectedRoleIds.length > 0 ? 1 : 0) +
            (emailFilter !== 'all' ? 1 : 0)

          const statusSelect = !deletedOnly ? (
            <Select
              value={statusFilter}
              onValueChange={(val) => {
                setStatusFilter(val as UserAccountStatus | 'all')
                setPageNumber(1)
              }}
            >
              <SelectTrigger className="w-full @4xl/toolbar:w-[138px] @6xl/toolbar:w-[164px] [&_[data-slot=select-value]]:truncate">
                <SelectValue placeholder={t('filters.statusPlaceholder')}>
                  {(val) =>
                    !val || val === 'all'
                      ? t('filters.allStatuses')
                      : t(`status.${String(val)}`)
                  }
                </SelectValue>
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{t('filters.allStatuses')}</SelectItem>
                <SelectItem value="Active">{t('status.Active')}</SelectItem>
                <SelectItem value="Invited">{t('status.Invited')}</SelectItem>
                <SelectItem value="InvitationExpired">
                  {t('status.InvitationExpired')}
                </SelectItem>
                <SelectItem value="InvitationCancelled">
                  {t('status.InvitationCancelled')}
                </SelectItem>
                <SelectItem value="Blocked">{t('status.Blocked')}</SelectItem>
              </SelectContent>
            </Select>
          ) : null

          const rolesSelect = (
            <RoleMultiSelect
              selectedRoleIds={selectedRoleIds}
              onChange={(ids) => {
                setSelectedRoleIds(ids)
                setPageNumber(1)
              }}
              placeholder={t('filters.rolesPlaceholder')}
              showChips={false}
              className="w-full @4xl/toolbar:w-[148px] @6xl/toolbar:w-[184px]"
            />
          )

          const emailSelect = (
            <Select
              value={emailFilter}
              onValueChange={(val) => {
                setEmailFilter(val as 'all' | 'verified' | 'unverified')
                setPageNumber(1)
              }}
            >
              <SelectTrigger className="w-full @4xl/toolbar:w-[156px] @6xl/toolbar:w-[188px] [&_[data-slot=select-value]]:truncate">
                <SelectValue>
                  {(val) =>
                    val === 'verified'
                      ? t('badges.verified')
                      : val === 'unverified'
                        ? t('badges.unverified')
                        : t('filters.allEmailStates')
                  }
                </SelectValue>
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">
                  {t('filters.allEmailStates')}
                </SelectItem>
                <SelectItem value="verified">
                  {t('badges.verified')}
                </SelectItem>
                <SelectItem value="unverified">
                  {t('badges.unverified')}
                </SelectItem>
              </SelectContent>
            </Select>
          )

          return (
            <div
              data-slot="users-toolbar"
              className="@container/toolbar flex flex-wrap @xl/toolbar:flex-nowrap items-center justify-between gap-2 @5xl/toolbar:gap-3 border-b border-border bg-surface-subtle/50 p-3 @3xl/toolbar:p-4"
            >
              <div className="flex min-w-0 flex-1 flex-wrap @xl/toolbar:flex-nowrap items-center gap-2 @5xl/toolbar:gap-2.5">
                {canViewDeleted && (
                  <SegmentedControl
                    value={viewMode}
                    onValueChange={(next) => {
                      setViewMode(next)
                      setPageNumber(1)
                    }}
                    ariaLabel={t('filters.view')}
                    className="shrink-0"
                    options={[
                      { value: 'all', label: t('views.allUsers') },
                      { value: 'deleted', label: t('views.deletedUsers') },
                    ]}
                  />
                )}

                <div className="relative min-w-0 w-full @xl/toolbar:w-auto @xl/toolbar:min-w-[160px] @xl/toolbar:flex-1 @5xl/toolbar:min-w-[200px] max-w-md">
                  <SearchIcon className="pointer-events-none absolute start-3.5 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
                  <Input
                    value={searchInput}
                    onChange={(e) => setSearchInput(e.target.value)}
                    placeholder={t('searchPlaceholder')}
                    className="ps-10 pe-9 truncate"
                  />
                  {searchInput && (
                    <button
                      type="button"
                      onClick={() => setSearchInput('')}
                      aria-label={t('filters.clearSearch')}
                      className="absolute end-3 top-1/2 -translate-y-1/2 text-muted-foreground hover:text-foreground"
                    >
                      <XIcon className="size-3.5" />
                    </button>
                  )}
                </div>

                {/* Inline secondary filters on wide/medium-wide containers */}
                <div className="hidden @4xl/toolbar:flex shrink-0 items-center gap-2 @6xl/toolbar:gap-2.5">
                  {statusSelect}
                  {rolesSelect}
                  {emailSelect}
                </div>

                {/* Consolidated Popover filters on narrow containers */}
                <div className="flex @4xl/toolbar:hidden shrink-0 items-center">
                  <Popover>
                    <PopoverTrigger
                      render={
                        <Button
                          type="button"
                          variant="outline"
                          size="sm"
                          className="h-9 gap-1.5"
                        />
                      }
                    >
                      <SlidersHorizontalIcon className="size-3.5" />
                      <span>{t('filters.button')}</span>
                      {activeSecondaryCount > 0 && (
                        <Badge
                          variant="secondary"
                          className="ms-0.5 px-1.5 py-0 text-[11px] tabular-nums"
                        >
                          {activeSecondaryCount}
                        </Badge>
                      )}
                    </PopoverTrigger>
                    <PopoverContent align="end" className="w-72 space-y-3 p-4">
                      {!deletedOnly && (
                        <div className="space-y-1.5">
                          <Label className="text-xs font-medium text-muted-foreground">
                            {t('filters.statusPlaceholder')}
                          </Label>
                          {statusSelect}
                        </div>
                      )}
                      <div className="space-y-1.5">
                        <Label className="text-xs font-medium text-muted-foreground">
                          {t('filters.roles')}
                        </Label>
                        {rolesSelect}
                      </div>
                      <div className="space-y-1.5">
                        <Label className="text-xs font-medium text-muted-foreground">
                          {t('filters.emailVerification')}
                        </Label>
                        {emailSelect}
                      </div>
                    </PopoverContent>
                  </Popover>
                </div>
              </div>

              {hasFilters && (
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={resetFilters}
                  className="shrink-0 gap-1.5"
                >
                  <XIcon className="size-3.5" />
                  {t('filters.reset')}
                </Button>
              )}
            </div>
          )
        })()}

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
            <UsersIcon className="mx-auto size-10 text-muted-foreground/60" />
            <p className="mt-3 text-base font-semibold text-foreground">
              {deletedOnly ? t('emptyDeleted.title') : t('empty.title')}
            </p>
            <p className="mt-1 text-sm text-muted-foreground">
              {deletedOnly
                ? t('emptyDeleted.description')
                : t('empty.description')}
            </p>
          </div>
        ) : (
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead className="min-w-[140px] @lg/table:min-w-[200px]">
                  <button
                    type="button"
                    onClick={() => toggleSort('fullName')}
                    className="inline-flex items-center gap-1.5 font-semibold uppercase tracking-wider text-inherit hover:text-foreground whitespace-nowrap"
                  >
                    {t('columns.user')}
                    <ArrowDownUpIcon className="size-3.5 shrink-0 text-muted-foreground" />
                  </button>
                </TableHead>
                {!deletedOnly && (
                  <TableHead className="hidden @2xl/table:table-cell whitespace-nowrap">
                    {t('columns.phone')}
                  </TableHead>
                )}
                <TableHead className="hidden @lg/table:table-cell whitespace-nowrap">
                  {t('columns.roles')}
                </TableHead>
                {!deletedOnly ? (
                  <>
                    <TableHead className="hidden @3xl/table:table-cell text-center whitespace-nowrap">
                      {t('columns.memberships')}
                    </TableHead>
                    <TableHead className="whitespace-nowrap">
                      {t('columns.status')}
                    </TableHead>
                    <TableHead className="hidden @5xl/table:table-cell whitespace-nowrap">
                      {t('columns.emailVerification')}
                    </TableHead>
                    <TableHead className="hidden @7xl/table:table-cell whitespace-nowrap">
                      <button
                        type="button"
                        onClick={() => toggleSort('lastLoginAt')}
                        className="inline-flex items-center gap-1.5 font-semibold uppercase tracking-wider text-inherit hover:text-foreground whitespace-nowrap"
                      >
                        {t('columns.lastLogin')}
                        <ArrowDownUpIcon className="size-3.5 shrink-0 text-muted-foreground" />
                      </button>
                    </TableHead>
                    <TableHead className="hidden @5xl/table:table-cell whitespace-nowrap">
                      <button
                        type="button"
                        onClick={() => toggleSort('createdAt')}
                        className="inline-flex items-center gap-1.5 font-semibold uppercase tracking-wider text-inherit hover:text-foreground whitespace-nowrap"
                      >
                        {t('columns.createdAt')}
                        <ArrowDownUpIcon className="size-3.5 shrink-0 text-muted-foreground" />
                      </button>
                    </TableHead>
                  </>
                ) : (
                  <>
                    <TableHead className="whitespace-nowrap">
                      <button
                        type="button"
                        onClick={() => toggleSort('deletedAt')}
                        className="inline-flex items-center gap-1.5 font-semibold uppercase tracking-wider text-inherit hover:text-foreground whitespace-nowrap"
                      >
                        {t('columns.deletedAt')}
                        <ArrowDownUpIcon className="size-3.5 shrink-0 text-muted-foreground" />
                      </button>
                    </TableHead>
                    <TableHead className="hidden @2xl/table:table-cell whitespace-nowrap">
                      {t('columns.deletedBy')}
                    </TableHead>
                  </>
                )}
                <TableHead className="w-px text-end whitespace-nowrap">
                  {t('columns.actions')}
                </TableHead>
              </TableRow>
            </TableHeader>

            <TableBody>
              {data.items.map((user) => {
                const isSelf = currentUserId === user.id
                const isInvitedState =
                  !user.isActivated &&
                  !user.isDeleted &&
                  (user.status === 'Invited' ||
                    user.status === 'InvitationExpired' ||
                    user.status === 'InvitationCancelled')

                const rowActions: RowActionItem[] = deletedOnly
                  ? [
                      {
                        id: 'view-details',
                        label: t('actions.viewDetails'),
                        icon: EyeIcon,
                        priority: 1,
                        onSelect: () => setDetailUser(user),
                      },
                      {
                        id: 'restore',
                        label: t('actions.restore'),
                        icon: RotateCcwIcon,
                        priority: 2,
                        visible: canRestore,
                        onSelect: () =>
                          setLifecycleState({ user, action: 'restore' }),
                      },
                      {
                        id: 'permanent-delete',
                        label: t('actions.permanentDelete'),
                        icon: Trash2Icon,
                        priority: 3,
                        visible: canPermanentDelete && !isSelf,
                        variant: 'destructive',
                        separatorBefore: true,
                        onSelect: () =>
                          setLifecycleState({ user, action: 'permanentDelete' }),
                      },
                    ]
                  : [
                      {
                        id: 'view-details',
                        label: t('actions.viewDetails'),
                        icon: EyeIcon,
                        priority: 1,
                        onSelect: () => setDetailUser(user),
                      },
                      {
                        id: 'edit',
                        label: t('actions.edit'),
                        icon: PencilIcon,
                        priority: 2,
                        visible: canEdit,
                        onSelect: () => setEditUser(user),
                      },
                      {
                        id: 'manage-roles',
                        label: t('actions.manageRoles'),
                        icon: KeyRoundIcon,
                        priority: 3,
                        visible: canManageRoles,
                        onSelect: () => setRolesUser(user),
                      },
                      {
                        id: 'manage-memberships',
                        label: t('actions.manageMemberships'),
                        icon: BuildingIcon,
                        priority: 4,
                        visible:
                          canManageMemberships && hasBusinessContext(user),
                        onSelect: () => setMembershipsUser(user),
                      },
                      {
                        id: 'change-email',
                        label: t('actions.changeEmail'),
                        icon: MailIcon,
                        priority: 5,
                        visible: canChangeEmail,
                        onSelect: () => setEmailUser(user),
                      },
                      {
                        id: 'resend-invitation',
                        label: t('actions.resendInvitation'),
                        icon: SendIcon,
                        priority: 6,
                        visible: canResendInvitation && isInvitedState,
                        separatorBefore: true,
                        onSelect: () =>
                          setLifecycleState({
                            user,
                            action: 'resendInvitation',
                          }),
                      },
                      {
                        id: 'cancel-invitation',
                        label: t('actions.cancelInvitation'),
                        icon: XCircleIcon,
                        priority: 7,
                        visible:
                          canCancelInvitation && user.status === 'Invited',
                        onSelect: () =>
                          setLifecycleState({
                            user,
                            action: 'cancelInvitation',
                          }),
                      },
                      {
                        id: 'reset-password',
                        label: t('actions.resetPassword'),
                        icon: ShieldAlertIcon,
                        priority: 8,
                        visible:
                          canResetPassword &&
                          user.isActivated &&
                          !user.isBlocked,
                        separatorBefore: true,
                        onSelect: () =>
                          setLifecycleState({ user, action: 'resetPassword' }),
                      },
                      {
                        id: 'revoke-sessions',
                        label: t('actions.revokeAllSessions'),
                        icon: LogOutIcon,
                        priority: 9,
                        visible: canRevokeSessions && user.isActivated,
                        onSelect: () =>
                          setLifecycleState({
                            user,
                            action: 'revokeAllSessions',
                          }),
                      },
                      {
                        id: 'block',
                        label: user.isBlocked
                          ? t('actions.updateBlockDuration')
                          : t('actions.block'),
                        icon: BanIcon,
                        priority: 10,
                        visible: canBlock && !isSelf,
                        separatorBefore: true,
                        onSelect: () => setBlockUser(user),
                      },
                      {
                        id: 'unblock',
                        label: t('actions.unblock'),
                        icon: CheckCircle2Icon,
                        priority: 11,
                        visible: canUnblock && user.isBlocked,
                        onSelect: () =>
                          setLifecycleState({ user, action: 'unblock' }),
                      },
                      {
                        id: 'soft-delete',
                        label: t('actions.softDelete'),
                        icon: Trash2Icon,
                        priority: 12,
                        visible: canDelete && !isSelf,
                        variant: 'destructive',
                        separatorBefore: true,
                        onSelect: () =>
                          setLifecycleState({ user, action: 'softDelete' }),
                      },
                    ]

                return (
                  <TableRow key={user.id}>
                    <TableCell className="min-w-[140px] @lg/table:min-w-[200px]">
                      <div className="flex min-w-0 items-center gap-3">
                        <Avatar className="size-9 shrink-0">
                          <AvatarFallback className="bg-primary/10 text-xs font-semibold text-primary">
                            {getInitials(user.fullName)}
                          </AvatarFallback>
                        </Avatar>
                        <div className="min-w-0 flex-1">
                          <p
                            dir="auto"
                            title={user.fullName}
                            className="max-w-[210px] @4xl/table:max-w-[250px] @6xl/table:max-w-[300px] truncate font-semibold text-foreground"
                          >
                            {user.fullName}
                          </p>
                          <p
                            dir="ltr"
                            title={user.email}
                            className="max-w-[210px] @4xl/table:max-w-[250px] @6xl/table:max-w-[300px] truncate text-xs text-muted-foreground text-start"
                          >
                            {user.email}
                          </p>
                        </div>
                      </div>
                    </TableCell>

                    {!deletedOnly && (
                      <TableCell className="hidden @2xl/table:table-cell whitespace-nowrap text-muted-foreground">
                        <span
                          dir="ltr"
                          className="inline-block tabular-nums"
                        >
                          {user.phoneNumber || '—'}
                        </span>
                      </TableCell>
                    )}

                    <TableCell className="hidden @lg/table:table-cell">
                      <div className="flex flex-wrap items-center gap-1">
                        {user.roles.length === 0 ? (
                          <span className="text-xs text-muted-foreground">
                            —
                          </span>
                        ) : (
                          <>
                            {user.roles.slice(0, 2).map((r) => (
                              <Badge
                                key={r.id}
                                variant={r.isActive ? 'secondary' : 'muted'}
                                title={r.name}
                                className="max-w-32 truncate"
                              >
                                {r.name}
                              </Badge>
                            ))}
                            {user.roles.length > 2 && (
                              <Badge variant="outline" className="tabular-nums">
                                +{user.roles.length - 2}
                              </Badge>
                            )}
                          </>
                        )}
                      </div>
                    </TableCell>

                    {!deletedOnly ? (
                      <>
                        <TableCell className="hidden @3xl/table:table-cell text-center tabular-nums whitespace-nowrap">
                          <span className="font-medium text-foreground">
                            {user.membershipsCount}
                          </span>
                        </TableCell>
                        <TableCell className="whitespace-nowrap">
                          <Badge variant={getUserStatusBadgeVariant(user.status)}>
                            {t(`status.${user.status}`)}
                          </Badge>
                        </TableCell>
                        <TableCell className="hidden @5xl/table:table-cell whitespace-nowrap">
                          <Badge
                            variant={user.emailConfirmed ? 'success' : 'muted'}
                          >
                            {user.emailConfirmed ? (
                              <MailCheckIcon className="size-3" />
                            ) : null}
                            {user.emailConfirmed
                              ? t('badges.verified')
                              : t('badges.unverified')}
                          </Badge>
                        </TableCell>
                        <TableCell className="hidden @7xl/table:table-cell whitespace-nowrap tabular-nums text-muted-foreground">
                          {formatDate(user.lastLoginAt)}
                        </TableCell>
                        <TableCell className="hidden @5xl/table:table-cell whitespace-nowrap tabular-nums text-muted-foreground">
                          {formatDate(user.createdAt)}
                        </TableCell>
                      </>
                    ) : (
                      <>
                        <TableCell className="whitespace-nowrap tabular-nums text-muted-foreground">
                          {formatDate(user.deletedAt)}
                        </TableCell>
                        <TableCell className="hidden @2xl/table:table-cell max-w-[180px] truncate text-muted-foreground">
                          <span dir="auto" title={user.deletedByName ?? undefined}>
                            {user.deletedByName || '—'}
                          </span>
                        </TableCell>
                      </>
                    )}

                    <TableCell className="w-px text-end whitespace-nowrap">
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
          <div className="flex flex-wrap items-center justify-between gap-3 border-t border-border bg-surface-subtle/35 px-4 py-3 text-xs text-muted-foreground">
            <span className="font-medium">
              {t('pagination.showing', {
                from: (data.pageNumber - 1) * data.pageSize + 1,
                to: Math.min(data.pageNumber * data.pageSize, data.totalCount),
                total: data.totalCount,
              })}
            </span>
            <div className="flex items-center gap-2">
              <Button
                type="button"
                variant="outline"
                size="sm"
                disabled={data.pageNumber <= 1}
                onClick={() => setPageNumber((p) => Math.max(1, p - 1))}
              >
                {isRtl ? (
                  <ChevronRightIcon className="size-3.5" />
                ) : (
                  <ChevronLeftIcon className="size-3.5" />
                )}
                {t('pagination.previous')}
              </Button>
              <span className="rounded-md border border-border bg-card px-2.5 py-1 text-xs font-medium text-foreground">
                {t('pagination.page', {
                  page: data.pageNumber,
                  totalPages: data.totalPages,
                })}
              </span>
              <Button
                type="button"
                variant="outline"
                size="sm"
                disabled={data.pageNumber >= data.totalPages}
                onClick={() => setPageNumber((p) => p + 1)}
              >
                {t('pagination.next')}
                {isRtl ? (
                  <ChevronLeftIcon className="size-3.5" />
                ) : (
                  <ChevronRightIcon className="size-3.5" />
                )}
              </Button>
            </div>
          </div>
        )}
        </div>
      </div>

      <UserDetailDialog
        open={Boolean(detailUser)}
        onOpenChange={(open) => !open && setDetailUser(null)}
        user={detailUser}
      />

      <UserFormDialog
        open={Boolean(editUser)}
        onOpenChange={(open) => !open && setEditUser(null)}
        user={editUser}
      />

      <ManageUserRolesDialog
        open={Boolean(rolesUser)}
        onOpenChange={(open) => !open && setRolesUser(null)}
        user={rolesUser}
      />

      <ManageUserMembershipsDialog
        open={Boolean(membershipsUser)}
        onOpenChange={(open) => !open && setMembershipsUser(null)}
        user={membershipsUser}
      />

      <ChangeUserEmailDialog
        open={Boolean(emailUser)}
        onOpenChange={(open) => !open && setEmailUser(null)}
        user={emailUser}
      />

      <BlockUserDialog
        open={Boolean(blockUser)}
        onOpenChange={(open) => !open && setBlockUser(null)}
        user={blockUser}
      />

      <UserLifecycleDialogs
        user={lifecycleState.user}
        action={lifecycleState.action}
        onClose={() => setLifecycleState({ user: null, action: null })}
      />
    </>
  )
}
