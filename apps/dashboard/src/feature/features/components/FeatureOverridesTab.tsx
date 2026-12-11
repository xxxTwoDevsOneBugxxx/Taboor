import * as React from 'react'
import {
  PencilIcon,
  PlusIcon,
  SearchIcon,
  Trash2Icon,
  XIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
import { ResponsiveRowActions } from '#/components/ui/responsive-row-actions'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '#/components/ui/table'
import { formatLocalDateTime } from '#/lib/date-format'
import { useHasPlatformPermission } from '#/feature/roles/hooks/use-roles'
import { useFeatureOverrides } from '../hooks/use-features'
import type {
  FeatureOverrideItem,
  FeatureOverrideScope,
  FeatureOverrideState,
} from '../types/feature-types'
import {
  FeatureAccessModeBadge,
  FeatureOverrideStateBadge,
} from './FeatureStatusBadges'
import { FeatureOverrideDialog } from './FeatureOverrideDialog'
import { RevokeOverrideDialog } from './RevokeOverrideDialog'
import { TablePaginationBar } from './TablePaginationBar'

interface FeatureOverridesTabProps {
  scope: FeatureOverrideScope
}

export function FeatureOverridesTab({ scope }: FeatureOverridesTabProps) {
  const { t, i18n } = useTranslation('features')
  const canManage = useHasPlatformPermission(
    scope === 'Branch'
      ? 'Platform.Features.ManageBranchOverrides'
      : 'Platform.Features.ManageTenantOverrides',
  )

  const [search, setSearch] = React.useState('')
  const [stateFilter, setStateFilter] = React.useState<
    FeatureOverrideState | 'ALL'
  >('ALL')
  const [activeOnly, setActiveOnly] = React.useState(true)
  const [pageNumber, setPageNumber] = React.useState(1)

  const { data, isLoading, isError } = useFeatureOverrides({
    scope,
    state: stateFilter === 'ALL' ? undefined : stateFilter,
    activeOnly,
    search: search.trim() || undefined,
    pageNumber,
    pageSize: 10,
  })

  const [createOpen, setCreateOpen] = React.useState(false)
  const [editing, setEditing] = React.useState<FeatureOverrideItem | null>(null)
  const [revoking, setRevoking] = React.useState<FeatureOverrideItem | null>(
    null,
  )

  const items = data?.items ?? []

  React.useEffect(() => {
    if (data && data.totalPages > 0 && pageNumber > data.totalPages) {
      setPageNumber(data.totalPages)
    }
  }, [data, pageNumber])

  return (
    <div className="space-y-4">
      <div className="flex flex-col gap-3 rounded-xl border border-border bg-card p-3 shadow-2xs lg:flex-row lg:flex-nowrap lg:items-center lg:justify-between">
        <div className="relative min-w-[200px] flex-1">
          <SearchIcon className="pointer-events-none absolute top-1/2 start-3 size-4 -translate-y-1/2 text-muted-foreground" />
          <Input
            value={search}
            onChange={(e) => {
              setSearch(e.target.value)
              setPageNumber(1)
            }}
            placeholder={t('filters.searchOverrides')}
            className="ps-9 pe-9"
          />
          {search && (
            <button
              type="button"
              onClick={() => {
                setSearch('')
                setPageNumber(1)
              }}
              aria-label={t('filters.clearSearch')}
              className="absolute top-1/2 end-2.5 -translate-y-1/2 text-muted-foreground hover:text-foreground"
            >
              <XIcon className="size-4" />
            </button>
          )}
        </div>

        <div className="flex flex-wrap items-center gap-2 lg:flex-nowrap lg:shrink-0">
          <Select
            value={stateFilter}
            onValueChange={(v) => {
              setStateFilter(v ?? 'ALL')
              setPageNumber(1)
            }}
          >
            <SelectTrigger className="w-[150px]">
              <SelectValue>
                {stateFilter === 'ALL'
                  ? t('filters.allStates')
                  : t(`overrideState.${stateFilter}`)}
              </SelectValue>
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="ALL">{t('filters.allStates')}</SelectItem>
              <SelectItem value="Enabled">
                {t('overrideState.Enabled')}
              </SelectItem>
              <SelectItem value="Disabled">
                {t('overrideState.Disabled')}
              </SelectItem>
            </SelectContent>
          </Select>

          <Select
            value={activeOnly ? 'active' : 'all'}
            onValueChange={(v) => {
              setActiveOnly(v !== 'all')
              setPageNumber(1)
            }}
          >
            <SelectTrigger className="w-[180px]">
              <SelectValue>
                {activeOnly
                  ? t('filters.activeOnly')
                  : t('filters.includeExpiredRevoked')}
              </SelectValue>
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="active">{t('filters.activeOnly')}</SelectItem>
              <SelectItem value="all">
                {t('filters.includeExpiredRevoked')}
              </SelectItem>
            </SelectContent>
          </Select>

          {canManage && (
            <Button onClick={() => setCreateOpen(true)}>
              <PlusIcon className="me-1.5 size-4" />
              {scope === 'Branch'
                ? t('actions.addBranchOverride')
                : t('actions.addTenantOverride')}
            </Button>
          )}
        </div>
      </div>

      <div className="overflow-hidden rounded-xl border border-border bg-card shadow-2xs">
        <Table>
          <TableHeader>
            <TableRow>
              <TableHead>{t('table.tenant')}</TableHead>
              {scope === 'Branch' && <TableHead>{t('table.branch')}</TableHead>}
              <TableHead>{t('table.feature')}</TableHead>
              <TableHead>{t('table.overrideState')}</TableHead>
              <TableHead>{t('table.effectiveAccess')}</TableHead>
              <TableHead>{t('table.expiration')}</TableHead>
              <TableHead>{t('table.reason')}</TableHead>
              <TableHead className="text-end">{t('table.actions')}</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {isLoading ? (
              <TableRow>
                <TableCell
                  colSpan={scope === 'Branch' ? 8 : 7}
                  className="py-10 text-center text-muted-foreground"
                >
                  ...
                </TableCell>
              </TableRow>
            ) : isError ? (
              <TableRow>
                <TableCell
                  colSpan={scope === 'Branch' ? 8 : 7}
                  className="py-10 text-center text-destructive"
                >
                  {t('toasts.error')}
                </TableCell>
              </TableRow>
            ) : items.length === 0 ? (
              <TableRow>
                <TableCell
                  colSpan={scope === 'Branch' ? 8 : 7}
                  className="py-10 text-center text-muted-foreground"
                >
                  {t('empty.overrides')}
                </TableCell>
              </TableRow>
            ) : (
              items.map((ov) => (
                <TableRow key={ov.id}>
                  <TableCell className="font-medium">{ov.tenantName}</TableCell>
                  {scope === 'Branch' && (
                    <TableCell>{ov.branchName ?? t('table.none')}</TableCell>
                  )}
                  <TableCell>
                    <div className="font-medium">{ov.featureName}</div>
                    <div className="font-mono text-[11px] text-muted-foreground">
                      {ov.featureKey}
                    </div>
                  </TableCell>
                  <TableCell>
                    <FeatureOverrideStateBadge state={ov.state} />
                  </TableCell>
                  <TableCell>
                    <FeatureAccessModeBadge mode={ov.effectiveAccessMode} />
                    <div className="mt-1 max-w-[220px] text-xs text-muted-foreground">
                      {ov.effectiveReasonMessage}
                    </div>
                  </TableCell>
                  <TableCell className="text-xs text-muted-foreground">
                    {ov.expiresAt
                      ? formatLocalDateTime(ov.expiresAt, i18n.language)
                      : t('table.noExpiration')}
                  </TableCell>
                  <TableCell className="max-w-[200px] truncate text-xs text-muted-foreground">
                    {ov.reason}
                  </TableCell>
                  <TableCell className="text-end">
                    <ResponsiveRowActions
                      menuLabel={t('table.actions')}
                      actions={[
                        {
                          id: 'edit',
                          label: t('actions.editOverride'),
                          icon: PencilIcon,
                          visible: canManage && ov.isActive && !ov.isExpired,
                          onSelect: () => setEditing(ov),
                        },
                        {
                          id: 'revoke',
                          label: t('actions.revokeOverride'),
                          icon: Trash2Icon,
                          variant: 'destructive',
                          visible: canManage && ov.isActive && !ov.isExpired,
                          onSelect: () => setRevoking(ov),
                        },
                      ]}
                    />
                  </TableCell>
                </TableRow>
              ))
            )}
          </TableBody>
        </Table>
        {data && (
          <TablePaginationBar
            pageNumber={data.pageNumber}
            pageSize={data.pageSize}
            totalCount={data.totalCount}
            totalPages={data.totalPages}
            onPageChange={setPageNumber}
          />
        )}
      </div>

      <FeatureOverrideDialog
        scope={scope}
        editingOverride={editing}
        open={createOpen || Boolean(editing)}
        onOpenChange={(next) => {
          if (!next) {
            setCreateOpen(false)
            setEditing(null)
          }
        }}
      />

      <RevokeOverrideDialog
        override={revoking}
        open={Boolean(revoking)}
        onOpenChange={(next) => {
          if (!next) setRevoking(null)
        }}
      />
    </div>
  )
}
