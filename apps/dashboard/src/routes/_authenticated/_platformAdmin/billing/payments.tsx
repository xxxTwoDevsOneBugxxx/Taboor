import { createFileRoute } from '@tanstack/react-router'
import { BillingPaymentsPage } from '#/feature/billing/components/BillingPaymentsPage'
import {
  validateBillingPaymentsSearch,
} from '#/feature/billing/utils/billing-route-search'
import type { BillingPaymentsSearch } from '#/feature/billing/utils/billing-route-search'

export { validateBillingPaymentsSearch, type BillingPaymentsSearch }

export const Route = createFileRoute('/_authenticated/_platformAdmin/billing/payments')({
  validateSearch: validateBillingPaymentsSearch,
  component: BillingPaymentsPage,
})
