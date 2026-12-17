import { createFileRoute } from '@tanstack/react-router'
import { BillingRefundsPage } from '#/feature/billing/components/BillingRefundsPage'

export const Route = createFileRoute('/_authenticated/_platformAdmin/billing/refunds')({
  component: BillingRefundsPage,
})
