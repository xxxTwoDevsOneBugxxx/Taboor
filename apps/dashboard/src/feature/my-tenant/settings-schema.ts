import type { z } from 'zod'
import { updateTenantFormSchema } from '#/feature/tenants/tenant-schema'

export const createBusinessSettingsSchema = updateTenantFormSchema

export type BusinessSettingsFormValues = z.infer<
  ReturnType<typeof createBusinessSettingsSchema>
>
