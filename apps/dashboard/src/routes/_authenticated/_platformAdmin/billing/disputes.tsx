import { createFileRoute } from '@tanstack/react-router'
import { BillingDisputesPage } from '#/feature/billing/components/BillingDisputesPage'

export const Route = createFileRoute('/_authenticated/_platformAdmin/billing/disputes')({
  component: BillingDisputesPage,
})
