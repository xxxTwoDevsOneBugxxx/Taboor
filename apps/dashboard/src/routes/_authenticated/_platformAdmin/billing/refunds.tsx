import { createFileRoute } from '@tanstack/react-router'
import { BillingRefundsPage } from '#/feature/billing/components/BillingRefundsPage'
import { validateBillingRefundsSearch } from '#/feature/billing/utils/billing-route-search'

export const Route = createFileRoute('/_authenticated/_platformAdmin/billing/refunds')({
  validateSearch: validateBillingRefundsSearch,
  component: BillingRefundsPage,
})
