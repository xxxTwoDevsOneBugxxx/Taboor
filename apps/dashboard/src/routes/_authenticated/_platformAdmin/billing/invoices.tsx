import { createFileRoute } from '@tanstack/react-router'
import { BillingInvoicesPage } from '#/feature/billing/components/BillingInvoicesPage'
import { validateBillingInvoicesSearch } from '#/feature/billing/utils/billing-route-search'

export const Route = createFileRoute('/_authenticated/_platformAdmin/billing/invoices')({
  validateSearch: validateBillingInvoicesSearch,
  component: BillingInvoicesPage,
})
