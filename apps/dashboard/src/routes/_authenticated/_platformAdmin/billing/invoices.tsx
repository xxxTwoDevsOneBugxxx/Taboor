import { createFileRoute } from '@tanstack/react-router'
import { BillingInvoicesPage } from '#/feature/billing/components/BillingInvoicesPage'

export const Route = createFileRoute('/_authenticated/_platformAdmin/billing/invoices')({
  component: BillingInvoicesPage,
})
