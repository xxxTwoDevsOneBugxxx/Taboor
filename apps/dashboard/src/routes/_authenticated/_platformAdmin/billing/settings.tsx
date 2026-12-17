import { createFileRoute } from '@tanstack/react-router'
import { BillingSettingsPage } from '#/feature/billing/components/BillingSettingsPage'

export const Route = createFileRoute('/_authenticated/_platformAdmin/billing/settings')({
  component: BillingSettingsPage,
})
