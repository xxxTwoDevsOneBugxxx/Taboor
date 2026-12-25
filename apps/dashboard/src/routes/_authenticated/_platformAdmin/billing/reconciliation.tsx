import { createFileRoute } from '@tanstack/react-router'
import { BillingReconciliationPage } from '#/feature/billing/components/BillingReconciliationPage'
import { validateBillingReconciliationSearch } from '#/feature/billing/utils/billing-route-search'

export const Route = createFileRoute('/_authenticated/_platformAdmin/billing/reconciliation')({
  validateSearch: validateBillingReconciliationSearch,
  component: BillingReconciliationPage,
})
