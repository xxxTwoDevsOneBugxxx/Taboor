import { ArrowDownUpIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import { ResponsiveRowActions } from '#/components/ui/responsive-row-actions'
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '#/components/ui/table'
import {
  Tooltip,
  TooltipContent,
  TooltipTrigger,
} from '#/components/ui/tooltip'
import {
  buildPlanActions
  
  
} from './plan-actions'
import type {PlanActionHandlers, PlanActionPermissions} from './plan-actions';
import type { Plan, PlansQueryParams } from '../plans-types'

interface PlansTableProps {
  plans: Plan[]
  permissions: PlanActionPermissions
  canViewSubscribers: boolean
  handlers: PlanActionHandlers
  sortBy: NonNullable<PlansQueryParams['sortBy']>
  onToggleSort: (column: NonNullable<PlansQueryParams['sortBy']>) => void
}

export function PlansTable({
  plans,
  permissions,
  canViewSubscribers,
  handlers,
  onToggleSort,
}: PlansTableProps) {
  const { t, i18n } = useTranslation('plans')
  const locale = i18n.language.startsWith('ar') ? 'ar-EG' : 'en-US'

  const formatDate = (iso: string) =>
    new Date(iso).toLocaleDateString(locale, { dateStyle: 'medium' })

  const formatPrice = (amount: number | null) => {
    if (amount === null) return '—'
    if (amount === 0) return t('free')
    return `${amount.toLocaleString()} ${t('egp')}`
  }

  const renderLimitCell = (val: number | null) => {
    if (val === null) {
      return (
        <Tooltip>
          <TooltipTrigger
            render={
              <span tabIndex={0} className="cursor-help font-medium text-foreground" />
            }
          >
            {t('unlimited')}
          </TooltipTrigger>
          <TooltipContent>{t('tooltips.unlimited')}</TooltipContent>
        </Tooltip>
      )
    }
    return <span className="font-medium text-foreground">{val.toLocaleString()}</span>
  }

  return (
    <div className="@container/table min-w-0 overflow-hidden rounded-xl border border-border bg-card shadow-xs">
      <Table>
        <TableHeader>
          <TableRow>
            <TableHead className="min-w-[140px]">
              <button
                type="button"
                onClick={() => onToggleSort('name')}
                className="inline-flex items-center gap-1.5 font-semibold uppercase tracking-wider text-inherit hover:text-foreground whitespace-nowrap"
              >
                {t('columns.plan')}
                <ArrowDownUpIcon className="size-3.5 shrink-0 text-muted-foreground" />
              </button>
            </TableHead>
            <TableHead className="hidden @2xl/table:table-cell whitespace-nowrap">
              <button
                type="button"
                onClick={() => onToggleSort('monthlyPrice')}
                className="inline-flex items-center gap-1.5 font-semibold uppercase tracking-wider text-inherit hover:text-foreground whitespace-nowrap"
              >
                {t('columns.monthlyPrice')}
                <ArrowDownUpIcon className="size-3.5 shrink-0 text-muted-foreground" />
              </button>
            </TableHead>
            <TableHead className="hidden @3xl/table:table-cell whitespace-nowrap">
              <button
                type="button"
                onClick={() => onToggleSort('yearlyPrice')}
                className="inline-flex items-center gap-1.5 font-semibold uppercase tracking-wider text-inherit hover:text-foreground whitespace-nowrap"
              >
                {t('columns.yearlyPrice')}
                <ArrowDownUpIcon className="size-3.5 shrink-0 text-muted-foreground" />
              </button>
            </TableHead>
            <TableHead className="hidden @lg/table:table-cell text-center whitespace-nowrap">
              {t('columns.branches')}
            </TableHead>
            <TableHead className="hidden @4xl/table:table-cell text-center whitespace-nowrap">
              {t('columns.staff')}
            </TableHead>
            <TableHead className="hidden @4xl/table:table-cell text-center whitespace-nowrap">
              {t('columns.services')}
            </TableHead>
            {canViewSubscribers && (
              <TableHead className="hidden @3xl/table:table-cell text-center whitespace-nowrap">
                <button
                  type="button"
                  onClick={() => onToggleSort('subscribers')}
                  className="inline-flex items-center justify-center gap-1.5 font-semibold uppercase tracking-wider text-inherit hover:text-foreground whitespace-nowrap"
                >
                  {t('columns.subscribers')}
                  <ArrowDownUpIcon className="size-3.5 shrink-0 text-muted-foreground" />
                </button>
              </TableHead>
            )}
            <TableHead className="whitespace-nowrap">{t('columns.status')}</TableHead>
            <TableHead className="hidden @7xl/table:table-cell whitespace-nowrap">
              <button
                type="button"
                onClick={() => onToggleSort('createdAt')}
                className="inline-flex items-center gap-1.5 font-semibold uppercase tracking-wider text-inherit hover:text-foreground whitespace-nowrap"
              >
                {t('columns.createdAt')}
                <ArrowDownUpIcon className="size-3.5 shrink-0 text-muted-foreground" />
              </button>
            </TableHead>
            <TableHead className="w-px text-end whitespace-nowrap">
              {t('columns.actions')}
            </TableHead>
          </TableRow>
        </TableHeader>

        <TableBody>
          {plans.map((plan) => {
            const actions = buildPlanActions(plan, permissions, handlers, t)
            return (
              <TableRow key={plan.id}>
                <TableCell className="min-w-[140px]">
                  <div className="min-w-0">
                    <p
                      dir="auto"
                      title={plan.name}
                      className="max-w-[150px] @6xl/table:max-w-[200px] truncate font-semibold text-foreground"
                    >
                      {plan.name}
                    </p>
                    <p
                      dir="auto"
                      title={plan.description ?? undefined}
                      className="max-w-[150px] @6xl/table:max-w-[200px] truncate text-xs text-muted-foreground"
                    >
                      {plan.description || '—'}
                    </p>
                  </div>
                </TableCell>
                <TableCell className="hidden @2xl/table:table-cell whitespace-nowrap tabular-nums text-foreground">
                  {formatPrice(plan.monthlyPrice)}
                </TableCell>
                <TableCell className="hidden @3xl/table:table-cell whitespace-nowrap tabular-nums text-foreground">
                  <div className="flex items-center gap-1.5">
                    <span>{formatPrice(plan.yearlyPrice)}</span>
                    {plan.annualSavingsPercent !== null &&
                      plan.annualSavingsPercent > 0 && (
                        <Badge
                          variant="success"
                          className="px-1.5 py-0 text-[10px] tabular-nums"
                        >
                          -{Math.round(plan.annualSavingsPercent)}%
                        </Badge>
                      )}
                  </div>
                </TableCell>
                <TableCell className="hidden @lg/table:table-cell text-center tabular-nums whitespace-nowrap">
                  {renderLimitCell(plan.limits.maxBranches)}
                </TableCell>
                <TableCell className="hidden @4xl/table:table-cell text-center tabular-nums whitespace-nowrap">
                  {renderLimitCell(plan.limits.maxStaff)}
                </TableCell>
                <TableCell className="hidden @4xl/table:table-cell text-center tabular-nums whitespace-nowrap">
                  {renderLimitCell(plan.limits.maxServices)}
                </TableCell>
                {canViewSubscribers && (
                  <TableCell className="hidden @3xl/table:table-cell text-center font-medium tabular-nums whitespace-nowrap text-foreground">
                    {(plan.activeSubscribersCount ?? 0).toLocaleString()}
                  </TableCell>
                )}
                <TableCell className="whitespace-nowrap">
                  <Badge variant={plan.isActive ? 'success' : 'muted'}>
                    {plan.isActive ? t('active') : t('inactive')}
                  </Badge>
                </TableCell>
                <TableCell className="hidden @7xl/table:table-cell whitespace-nowrap tabular-nums text-muted-foreground">
                  {formatDate(plan.createdAt)}
                </TableCell>
                <TableCell className="w-px text-end whitespace-nowrap">
                  <ResponsiveRowActions
                    actions={actions}
                    menuLabel={t('actions.openMenu')}
                    intermediateCount={1}
                  />
                </TableCell>
              </TableRow>
            )
          })}
        </TableBody>
      </Table>
    </div>
  )
}
