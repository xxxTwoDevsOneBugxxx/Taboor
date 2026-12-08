import {
  Building2Icon,
  LayersIcon,
  UsersIcon,
  UserCheckIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import {
  Card,
  CardContent,
  CardFooter,
  CardHeader,
} from '#/components/ui/card'
import {
  Tooltip,
  TooltipContent,
  TooltipTrigger,
} from '#/components/ui/tooltip'
import {
  buildPlanActions
  
  
} from './plan-actions'
import type {PlanActionHandlers, PlanActionPermissions} from './plan-actions';
import type { Plan } from '../plans-types'

interface PlanCardProps {
  plan: Plan
  permissions: PlanActionPermissions
  canViewSubscribers: boolean
  handlers: PlanActionHandlers
}

function formatLimit(
  value: number | null,
  unlimitedLabel: string,
): { text: string; isUnlimited: boolean } {
  if (value === null) {
    return { text: unlimitedLabel, isUnlimited: true }
  }
  return { text: value.toLocaleString(), isUnlimited: false }
}

export function PlanCard({
  plan,
  permissions,
  canViewSubscribers,
  handlers,
}: PlanCardProps) {
  const { t } = useTranslation('plans')
  const actions = buildPlanActions(plan, permissions, handlers, t)

  const branches = formatLimit(plan.limits.maxBranches, t('unlimited'))
  const staff = formatLimit(plan.limits.maxStaff, t('unlimited'))
  const services = formatLimit(plan.limits.maxServices, t('unlimited'))

  return (
    <Card
      className={`flex h-full flex-col justify-between transition-colors duration-150 ${
        plan.isActive
          ? 'border-border hover:border-primary/40'
          : 'border-border/70 bg-card/75'
      }`}
    >
      <CardHeader className="space-y-1.5 pb-3">
        <div className="flex items-start justify-between gap-2">
          <div className="min-w-0 flex-1">
            <h3
              dir="auto"
              title={plan.name}
              className="truncate text-lg font-semibold tracking-tight text-foreground"
            >
              {plan.name}
            </h3>
            <p
              dir="auto"
              title={plan.description ?? undefined}
              className="mt-0.5 min-h-8 line-clamp-2 text-xs text-muted-foreground"
            >
              {plan.description || '\u00A0'}
            </p>
          </div>
          <Badge variant={plan.isActive ? 'success' : 'muted'} className="shrink-0">
            <span
              aria-hidden="true"
              className={`size-1.5 rounded-full ${
                plan.isActive ? 'bg-success' : 'bg-muted-foreground/60'
              }`}
            />
            {plan.isActive ? t('active') : t('inactive')}
          </Badge>
        </div>
      </CardHeader>

      <CardContent className="flex-1 space-y-4 pt-0">
        {/* Monthly & Yearly Pricing */}
        <div className="grid grid-cols-2 gap-2.5 rounded-lg border border-border/80 bg-muted/30 p-3">
          <div className="min-w-0 space-y-0.5">
            <span className="block text-[11px] font-medium text-muted-foreground">
              {t('monthly')}
            </span>
            {plan.monthlyPrice !== null ? (
              <div className="flex items-baseline gap-1">
                <span className="text-lg font-bold tabular-nums text-foreground">
                  {plan.monthlyPrice === 0
                    ? t('free')
                    : plan.monthlyPrice.toLocaleString()}
                </span>
                {plan.monthlyPrice > 0 && (
                  <span className="text-[11px] font-medium text-muted-foreground">
                    {t('egp')}
                  </span>
                )}
              </div>
            ) : (
              <span className="text-xs font-medium text-muted-foreground">
                {t('pricing.unavailable')}
              </span>
            )}
          </div>

          <div className="min-w-0 space-y-0.5 border-s border-border/70 ps-2.5">
            <div className="flex items-center justify-between gap-1">
              <span className="text-[11px] font-medium text-muted-foreground">
                {t('yearly')}
              </span>
              {plan.annualSavingsPercent !== null &&
                plan.annualSavingsPercent > 0 && (
                  <Badge
                    variant="success"
                    className="px-1.5 py-0 text-[10px] tabular-nums"
                  >
                    {t('pricing.savePercent', {
                      percent: Math.round(plan.annualSavingsPercent),
                    })}
                  </Badge>
                )}
            </div>
            {plan.yearlyPrice !== null ? (
              <div className="flex items-baseline gap-1">
                <span className="text-lg font-bold tabular-nums text-foreground">
                  {plan.yearlyPrice === 0
                    ? t('free')
                    : plan.yearlyPrice.toLocaleString()}
                </span>
                {plan.yearlyPrice > 0 && (
                  <span className="text-[11px] font-medium text-muted-foreground">
                    {t('egp')}
                  </span>
                )}
              </div>
            ) : (
              <span className="text-xs font-medium text-muted-foreground">
                {t('pricing.unavailable')}
              </span>
            )}
          </div>
        </div>

        {/* Key Resource Limits (3 primary limits; full 9 in Plan Details) */}
        <div className="space-y-2 text-xs">
          <div className="flex items-center justify-between gap-2">
            <span className="flex items-center gap-2 text-muted-foreground">
              <Building2Icon className="size-3.5 text-primary" />
              {t('branchesLimit')}
            </span>
            {branches.isUnlimited ? (
              <Tooltip>
                <TooltipTrigger
                  render={
                    <span
                      tabIndex={0}
                      className="cursor-help font-semibold text-foreground"
                    />
                  }
                >
                  {branches.text}
                </TooltipTrigger>
                <TooltipContent>{t('tooltips.unlimited')}</TooltipContent>
              </Tooltip>
            ) : (
              <span className="font-semibold tabular-nums text-foreground">
                {branches.text}
              </span>
            )}
          </div>

          <div className="flex items-center justify-between gap-2">
            <span className="flex items-center gap-2 text-muted-foreground">
              <UserCheckIcon className="size-3.5 text-primary" />
              {t('staffLimit')}
            </span>
            {staff.isUnlimited ? (
              <Tooltip>
                <TooltipTrigger
                  render={
                    <span
                      tabIndex={0}
                      className="cursor-help font-semibold text-foreground"
                    />
                  }
                >
                  {staff.text}
                </TooltipTrigger>
                <TooltipContent>{t('tooltips.unlimited')}</TooltipContent>
              </Tooltip>
            ) : (
              <span className="font-semibold tabular-nums text-foreground">
                {staff.text}
              </span>
            )}
          </div>

          <div className="flex items-center justify-between gap-2">
            <span className="flex items-center gap-2 text-muted-foreground">
              <LayersIcon className="size-3.5 text-primary" />
              {t('servicesLimit')}
            </span>
            {services.isUnlimited ? (
              <Tooltip>
                <TooltipTrigger
                  render={
                    <span
                      tabIndex={0}
                      className="cursor-help font-semibold text-foreground"
                    />
                  }
                >
                  {services.text}
                </TooltipTrigger>
                <TooltipContent>{t('tooltips.unlimited')}</TooltipContent>
              </Tooltip>
            ) : (
              <span className="font-semibold tabular-nums text-foreground">
                {services.text}
              </span>
            )}
          </div>

          {canViewSubscribers && (
            <div className="flex items-center justify-between gap-2 border-t border-border/60 pt-2">
              <span className="flex items-center gap-2 text-muted-foreground">
                <UsersIcon className="size-3.5 text-primary" />
                {t('subscribers')}
              </span>
              <span className="font-semibold tabular-nums text-foreground">
                {(plan.activeSubscribersCount ?? 0).toLocaleString()}
              </span>
            </div>
          )}
        </div>
      </CardContent>

      <CardFooter className="flex items-center justify-end gap-1.5 border-t border-border/70 pt-3">
        {actions.map((action) => {
          const Icon = action.icon
          const buttonEl = (
            <Button
              type="button"
              variant={
                action.id === 'view-details' || action.id === 'edit'
                  ? 'outline'
                  : 'ghost'
              }
              size="icon-sm"
              aria-label={action.label}
              disabled={action.disabled}
              onClick={action.onSelect}
              className={
                action.variant === 'destructive'
                  ? 'text-destructive hover:bg-destructive/10 hover:text-destructive'
                  : undefined
              }
            >
              <Icon className="size-3.5" />
            </Button>
          )

          return (
            <Tooltip key={action.id}>
              <TooltipTrigger
                render={
                  action.disabled ? (
                    <span tabIndex={0} className="inline-flex cursor-not-allowed" />
                  ) : (
                    <span className="inline-flex" />
                  )
                }
              >
                {buttonEl}
              </TooltipTrigger>
              <TooltipContent>
                {action.disabledReason ?? action.tooltip ?? action.label}
              </TooltipContent>
            </Tooltip>
          )
        })}
      </CardFooter>
    </Card>
  )
}
