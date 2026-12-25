import { createFileRoute } from '@tanstack/react-router'
import { BillingDisputesPage } from '#/feature/billing/components/BillingDisputesPage'
import { validateBillingDisputesSearch } from '#/feature/billing/utils/billing-route-search'

export const Route = createFileRoute('/_authenticated/_platformAdmin/billing/disputes')({
  validateSearch: validateBillingDisputesSearch,
  component: BillingDisputesPage,
})
