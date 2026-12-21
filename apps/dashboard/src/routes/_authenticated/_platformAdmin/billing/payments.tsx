import { createFileRoute } from '@tanstack/react-router'
import { BillingPaymentsPage } from '#/feature/billing/components/BillingPaymentsPage'

export const Route = createFileRoute('/_authenticated/_platformAdmin/billing/payments')({
  component: BillingPaymentsPage,
})
