import { createFileRoute } from '@tanstack/react-router'
import { BillingJobsPage } from '#/feature/billing/components/BillingJobsPage'

export const Route = createFileRoute('/_authenticated/_platformAdmin/billing/jobs')({
  component: BillingJobsPage,
})
