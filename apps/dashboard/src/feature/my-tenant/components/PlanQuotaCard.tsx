import { CreditCardIcon, LayersIcon, UsersIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { SubscriptionStatusBadge } from '#/feature/tenants/components/TenantStatusBadges'
import { formatLocalDate } from '#/lib/date-format'
import type { MyTenant } from '../types'

interface PlanQuotaCardProps {
  tenant: MyTenant
}

function QuotaMeter({
  label,
  used,
  limit,
  quotaText,
}: {
  label: string
  used: number
  limit: number | null
  quotaText: string
}) {
  const percentage =
    limit !== null && limit > 0
      ? Math.min(100, Math.round((used / limit) * 100))
      : 0
  const isNearLimit = limit !== null && limit > 0 && used >= limit

  return (
    <div className="space-y-1.5">
      <div className="flex items-center justify-between text-xs">
        <span className="text-muted-foreground">{label}</span>
        <span className="font-semibold tabular-nums text-foreground">
          {quotaText}
        </span>
      </div>
      <div className="h-2 w-full overflow-hidden rounded-full bg-muted">
        <div
          className={
            isNearLimit
              ? 'h-full rounded-full bg-amber-500 transition-all'
              : 'h-full rounded-full bg-primary transition-all'
          }
          style={{ width: `${percentage}%` }}
        />
      </div>
    </div>
  )
}

export function PlanQuotaCard({ tenant }: PlanQuotaCardProps) {
  const { t, i18n } = useTranslation('common')
  const isArabic = i18n.language.startsWith('ar')
  const dateLocale = isArabic ? 'ar-EG' : 'en-US'
  const subscription = tenant.subscription

  return (
    <section className="rounded-xl border bg-card p-5 shadow-2xs space-y-4">
      <div className="flex items-start justify-between gap-3 border-b pb-3.5">
        <div className="flex items-start gap-3">
          <div className="flex size-9 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary">
            <CreditCardIcon className="size-4" />
          </div>
          <div>
            <h2 className="text-base font-semibold text-foreground">
              {t('workspace.settings.planTitle')}
            </h2>
            <p className="text-xs text-muted-foreground">
              {t('workspace.settings.planSubtitle')}
            </p>
          </div>
        </div>
        {subscription && (
          <SubscriptionStatusBadge status={subscription.status} />
        )}
      </div>

      {subscription ? (
        <div className="space-y-4">
          <div className="flex items-baseline justify-between rounded-lg border bg-background/60 px-3.5 py-3">
            <div>
              <span className="text-[11px] text-muted-foreground block">
                {t('workspace.settings.planLabel')}
              </span>
              <span dir="auto" className="text-sm font-semibold text-foreground">
                {subscription.planName}
              </span>
            </div>
            <div className="text-end">
              <span className="text-base font-bold tabular-nums text-foreground">
                {subscription.price.toLocaleString()}
              </span>
              <span className="text-[11px] text-muted-foreground ms-1">
                {isArabic ? 'ج.م' : 'EGP'} ·{' '}
                {subscription.billingCycle === 'Yearly'
                  ? isArabic
                    ? 'سنوي'
                    : 'Yearly'
                  : isArabic
                    ? 'شهري'
                    : 'Monthly'}
              </span>
            </div>
          </div>

          <div className="flex items-center justify-between text-xs border-b pb-3">
            <span className="text-muted-foreground">
              {subscription.status === 'Trialing' && subscription.trialEndsAt
                ? t('workspace.settings.trialEndsAt')
                : t('workspace.settings.validUntil')}
            </span>
            <span className="font-mono font-medium text-foreground">
              {formatLocalDate(
                subscription.status === 'Trialing' && subscription.trialEndsAt
                  ? subscription.trialEndsAt
                  : subscription.endDate,
                dateLocale,
              )}
            </span>
          </div>

          <div className="space-y-3">
            <QuotaMeter
              label={t('workspace.settings.branchesQuota')}
              used={tenant.usage.branchesCount}
              limit={subscription.maxBranches}
              quotaText={
                subscription.maxBranches === null
                  ? `${tenant.usage.branchesCount} / ${isArabic ? 'غير محدود' : 'Unlimited'}`
                  : t('workspace.settings.quotaOf', {
                      used: tenant.usage.branchesCount,
                      limit: subscription.maxBranches,
                    })
              }
            />

            <QuotaMeter
              label={t('workspace.settings.servicesQuota')}
              used={tenant.usage.servicesCount}
              limit={subscription.maxServices}
              quotaText={
                subscription.maxServices === null
                  ? `${tenant.usage.servicesCount} / ${isArabic ? 'غير محدود' : 'Unlimited'}`
                  : t('workspace.settings.quotaOf', {
                      used: tenant.usage.servicesCount,
                      limit: subscription.maxServices,
                    })
              }
            />
          </div>

          <div className="grid grid-cols-2 gap-2.5 pt-2 border-t text-xs">
            <div className="rounded-lg border bg-background/60 p-2.5">
              <div className="flex items-center gap-1.5 text-[11px] text-muted-foreground">
                <LayersIcon className="size-3.5" />
                <span>{t('workspace.settings.maxServicesPerBranch')}</span>
              </div>
              <p className="mt-1 font-semibold tabular-nums text-foreground">
                {subscription.maxServicesPerBranch === null
                  ? isArabic
                    ? 'غير محدود'
                    : 'Unlimited'
                  : t('workspace.settings.perBranchLimit', {
                      limit: subscription.maxServicesPerBranch,
                    })}
              </p>
            </div>

            <div className="rounded-lg border bg-background/60 p-2.5">
              <div className="flex items-center gap-1.5 text-[11px] text-muted-foreground">
                <UsersIcon className="size-3.5" />
                <span>{t('workspace.settings.activeMembers')}</span>
              </div>
              <p className="mt-1 font-semibold tabular-nums text-foreground">
                {tenant.usage.membersCount}
              </p>
            </div>
          </div>
        </div>
      ) : (
        <p className="text-xs text-muted-foreground">
          {t('tenantDetails.fields.noSubscription')}
        </p>
      )}
    </section>
  )
}
