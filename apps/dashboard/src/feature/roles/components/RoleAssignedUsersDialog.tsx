import * as React from 'react'
import {
  ChevronLeftIcon,
  ChevronRightIcon,
  SearchIcon,
  UsersIcon,
  XIcon,
} from 'lucide-react'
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
import { Input } from '#/components/ui/input'
import { Skeleton } from '#/components/ui/skeleton'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '#/components/ui/table'
import {
  useHasPlatformPermission,
  useRoleAssignedUsers,
} from '../hooks/use-roles'
import type { RoleListItem } from '../roles-types'

interface RoleAssignedUsersDialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  role: RoleListItem | null
}

export function RoleAssignedUsersDialog({
  open,
  onOpenChange,
  role,
}: RoleAssignedUsersDialogProps) {
  const { t, i18n } = useTranslation('roles')
  const isRtl = i18n.language.startsWith('ar')
  const canViewUsers = useHasPlatformPermission(
    'Platform.Roles.ViewAssignedUsers',
  )

  const [search, setSearch] = React.useState('')
  const [pageNumber, setPageNumber] = React.useState(1)
  const pageSize = 10

  React.useEffect(() => {
    if (open) {
      setSearch('')
      setPageNumber(1)
    }
  }, [open, role?.id])

  const { data, isLoading, isError, refetch } = useRoleAssignedUsers(
    open && role ? role.id : null,
    { pageNumber, pageSize, search },
    open && canViewUsers,
  )

  const locale = isRtl ? 'ar-EG' : 'en-US'
  const formatDate = (iso: string) =>
    new Date(iso).toLocaleDateString(locale, { dateStyle: 'medium' })

  const from = data && data.totalCount > 0 ? (data.pageNumber - 1) * data.pageSize + 1 : 0
  const to = data ? Math.min(data.pageNumber * data.pageSize, data.totalCount) : 0

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="flex max-h-[88dvh] w-[min(95vw,900px)] max-w-[min(95vw,900px)] sm:max-w-[min(95vw,900px)] flex-col gap-0 overflow-hidden border-border p-0 shadow-lg">
        <DialogHeader className="shrink-0 border-b border-border px-6 py-4 pe-12 text-start">
          <div className="flex flex-wrap items-center gap-2.5">
            <UsersIcon className="size-4 text-primary" />
            <DialogTitle className="text-lg font-bold text-foreground">
              {t('details.assignedUsers')}
            </DialogTitle>
            {data && (
              <Badge variant="secondary" className="tabular-nums">
                {data.totalCount}
              </Badge>
            )}
          </div>
          <DialogDescription className="text-sm text-muted-foreground">
            {t('details.usersSubtitle', { name: role?.name ?? '' })}
          </DialogDescription>
        </DialogHeader>

        <div className="min-h-0 flex-1 space-y-4 overflow-y-auto px-6 py-5">
          {!canViewUsers ? (
            <div className="rounded-xl border border-dashed border-border p-8 text-center text-sm text-muted-foreground">
              {t('details.usersRestricted')}
            </div>
          ) : (
            <div className="overflow-hidden rounded-xl border border-border bg-card">
              <div className="flex items-center justify-between gap-3 border-b border-border p-4">
                <div className="relative w-full max-w-sm">
                  <SearchIcon className="pointer-events-none absolute top-1/2 start-3.5 size-4 -translate-y-1/2 text-muted-foreground" />
                  <Input
                    value={search}
                    onChange={(e) => {
                      setSearch(e.target.value)
                      setPageNumber(1)
                    }}
                    placeholder={t('details.usersSearchPlaceholder')}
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
              </div>

              {isLoading ? (
                <div className="space-y-2.5 p-4">
                  <Skeleton className="h-10 w-full" />
                  <Skeleton className="h-12 w-full" />
                  <Skeleton className="h-12 w-full" />
                </div>
              ) : isError ? (
                <div className="m-4 rounded-lg border border-destructive/30 bg-destructive/5 p-6 text-center">
                  <p className="text-sm font-semibold text-destructive">
                    {t('error.title')}
                  </p>
                  <Button
                    type="button"
                    variant="outline"
                    size="sm"
                    onClick={() => void refetch()}
                    className="mt-3"
                  >
                    {t('error.retry')}
                  </Button>
                </div>
              ) : !data || data.items.length === 0 ? (
                <div className="p-8 text-center text-sm text-muted-foreground">
                  {t('details.noUsers')}
                </div>
              ) : (
                <Table>
                  <TableHeader>
                    <TableRow>
                      <TableHead>{t('columns.name')}</TableHead>
                      <TableHead>Email</TableHead>
                      <TableHead>{t('columns.status')}</TableHead>
                      <TableHead className="hidden sm:table-cell">
                        {t('columns.createdAt')}
                      </TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {data.items.map((u) => (
                      <TableRow key={u.id}>
                        <TableCell dir="auto" className="font-semibold">
                          {u.fullName}
                        </TableCell>
                        <TableCell
                          dir="ltr"
                          className="text-start text-muted-foreground"
                        >
                          {u.email}
                        </TableCell>
                        <TableCell>
                          <Badge
                            variant={u.isBlocked ? 'destructive' : 'success'}
                          >
                            <span
                              aria-hidden="true"
                              className={`size-1.5 rounded-full ${
                                u.isBlocked ? 'bg-destructive' : 'bg-success'
                              }`}
                            />
                            {u.isBlocked
                              ? t('badges.blocked')
                              : t('badges.active')}
                          </Badge>
                        </TableCell>
                        <TableCell className="hidden tabular-nums text-muted-foreground sm:table-cell">
                          {formatDate(u.createdAt)}
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              )}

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
          )}
        </div>

        <DialogFooter className="shrink-0 flex-row items-center justify-end border-t border-border bg-surface-subtle/40 px-6 py-4">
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
