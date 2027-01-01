import { createFileRoute } from '@tanstack/react-router'
import { BillingGatewaysPage } from '#/feature/billing/components/BillingGatewaysPage'

export const Route = createFileRoute('/_authenticated/_platformAdmin/billing/gateways')({
  component: BillingGatewaysPage,
})
