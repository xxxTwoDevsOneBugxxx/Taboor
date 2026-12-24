import type * as React from 'react'
import { Link } from '@tanstack/react-router'
import {
  AlertCircleIcon,
  ArrowUpRightIcon,
  Building2Icon,
  CreditCardIcon,
  LifeBuoyIcon,
  WalletIcon,
  ZapIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import {
  Card,
  CardContent,
  CardDescription,
  CardHeader,
  CardTitle,
} from '#/components/ui/card'
import { useMyPlatformPermissions } from '#/feature/roles/hooks/use-roles'
import { Skeleton } from '#/components/ui/skeleton'

interface QuickActionItem {
  key: string
  labelKey: string
  to: string
  icon: React.ComponentType<{ className?: string }>
  requiredAnyPermissions: readonly string[]
}

const QUICK_ACTIONS: readonly QuickActionItem[] = [
  {
    key: 'tenants',
    labelKey: 'quickActions.tenants',
    to: '/tenants',
    icon: Building2Icon,
    requiredAnyPermissions: ['Platform.Tenants.View'],
  },
  {
    key: 'subscriptions',
    labelKey: 'quickActions.subscriptions',
    to: '/subscriptions',
    icon: CreditCardIcon,
    requiredAnyPermissions: ['Platform.Subscriptions.View'],
  },
  {
    key: 'support',
    labelKey: 'quickActions.support',
    to: '/support-tickets',
    icon: LifeBuoyIcon,
    requiredAnyPermissions: [
      'Platform.Support.ViewAll',
      'Platform.Support.ViewAssigned',
      'Platform.Support.ViewUnassigned',
    ],
  },
  {
    key: 'billing',
    labelKey: 'quickActions.billing',
    to: '/billing',
    icon: WalletIcon,
    requiredAnyPermissions: ['Platform.Billing.View'],
  },
  {
    key: 'failedPayments',
    labelKey: 'quickActions.failedPayments',
    to: '/billing/payments',
    icon: AlertCircleIcon,
    requiredAnyPermissions: ['Platform.Billing.View'],
  },
]

export function DashboardQuickActions() {
  const { t } = useTranslation('platformDashboard')
  const { data: permissions, isLoading } = useMyPlatformPermissions()

  if (isLoading) {
    return (
      <Card className="@container min-w-0 gap-4" aria-busy="true">
        <CardHeader className="px-4 pt-4 sm:px-6 sm:pt-6">
          <Skeleton className="h-5 w-36 max-w-full" />
          <Skeleton className="h-4 w-60 max-w-full" />
        </CardHeader>
        <CardContent className="grid grid-cols-1 gap-2.5 px-4 pb-4 @xl:grid-cols-2 sm:px-6 sm:pb-6">
          {Array.from({ length: 4 }, (_, index) => (
            <Skeleton key={index} className="h-12 w-full" />
          ))}
        </CardContent>
      </Card>
    )
  }

  if (!permissions || permissions.length === 0) {
    return null
  }

  const allowed = QUICK_ACTIONS.filter((action) =>
    action.requiredAnyPermissions.some((perm) => permissions.includes(perm)),
  )

  if (allowed.length === 0) {
    return null
  }

  return (
    <Card
      data-testid="dashboard-quick-actions-card"
      className="@container flex h-full min-w-0 flex-col gap-4"
    >
      <CardHeader className="px-4 pt-4 sm:px-6 sm:pt-6">
        <CardTitle className="flex items-center gap-2 text-base">
          <ZapIcon className="size-4 text-primary" />
          {t('quickActions.title')}
        </CardTitle>
        <CardDescription>{t('quickActions.subtitle')}</CardDescription>
      </CardHeader>
      <CardContent className="min-w-0 flex-1 px-4 pb-4 sm:px-6 sm:pb-6">
        <div className="grid grid-cols-1 gap-2.5 @xl:grid-cols-2">
          {allowed.map((action, idx) => {
            const Icon = action.icon
            const isTrailingOdd =
              allowed.length % 2 === 1 && idx === allowed.length - 1
            return (
              <Link
                key={action.key}
                to={action.to}
                className={`group flex min-w-0 items-center justify-between gap-2.5 rounded-lg border border-border/70 px-3 py-2.5 text-sm font-medium text-foreground transition-colors hover:border-primary/40 hover:bg-muted/40 focus-visible:border-primary focus-visible:outline-none ${isTrailingOdd ? '@xl:col-span-2' : ''}`}
              >
                <span className="flex min-w-0 items-center gap-2.5">
                  <span className="flex size-8 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary transition-colors group-hover:bg-primary/15">
                    <Icon className="size-4" aria-hidden="true" />
                  </span>
                  <span className="truncate">{t(action.labelKey)}</span>
                </span>
                <ArrowUpRightIcon
                  className="size-4 shrink-0 text-muted-foreground transition-transform group-hover:text-foreground rtl:-scale-x-100"
                  aria-hidden="true"
                />
              </Link>
            )
          })}
        </div>
      </CardContent>
    </Card>
  )
}
