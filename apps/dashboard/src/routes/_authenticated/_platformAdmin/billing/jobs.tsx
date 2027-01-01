import { createFileRoute } from '@tanstack/react-router'
import { BillingJobsPage } from '#/feature/billing/components/BillingJobsPage'
import { validateBillingJobsSearch } from '#/feature/billing/utils/billing-route-search'

export const Route = createFileRoute('/_authenticated/_platformAdmin/billing/jobs')({
  validateSearch: validateBillingJobsSearch,
  component: BillingJobsPage,
})
