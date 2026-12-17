import { createFileRoute } from '@tanstack/react-router'
import { BillingOverviewPage } from '#/feature/billing/components/BillingOverviewPage'

export const Route = createFileRoute('/_authenticated/_platformAdmin/billing/')({
  component: BillingOverviewPage,
})
