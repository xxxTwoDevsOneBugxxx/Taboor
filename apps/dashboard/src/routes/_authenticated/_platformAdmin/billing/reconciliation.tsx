import { createFileRoute } from '@tanstack/react-router'
import { BillingReconciliationPage } from '#/feature/billing/components/BillingReconciliationPage'

export const Route = createFileRoute('/_authenticated/_platformAdmin/billing/reconciliation')({
  component: BillingReconciliationPage,
})
