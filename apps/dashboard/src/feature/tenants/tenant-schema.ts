import type { TFunction } from 'i18next'
import { z } from 'zod'

const SLUG_REGEX = /^[a-z0-9]+(?:-[a-z0-9]+)*$/

export function slugify(input: string): string {
  return input
    .toLowerCase()
    .trim()
    .replace(/[^a-z0-9\s-]/g, '')
    .replace(/[\s_-]+/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, 100)
}

function isValidOptionalHttpUrl(val?: string): boolean {
  if (!val || !val.trim()) return true
  try {
    const uri = new URL(val.trim())
    return uri.protocol === 'http:' || uri.protocol === 'https:'
  } catch {
    return false
  }
}

export function updateTenantFormSchema(t: TFunction) {
  return z.object({
    name: z
      .string()
      .trim()
      .min(1, t('tenantForm.validation.nameRequired'))
      .max(150, t('tenantForm.validation.nameMax')),
    contactEmail: z
      .string()
      .trim()
      .min(1, t('tenantForm.validation.contactEmailRequired'))
      .email(t('tenantForm.validation.emailInvalid'))
      .max(255, t('tenantForm.validation.emailMax')),
    contactPhone: z
      .string()
      .trim()
      .min(1, t('tenantForm.validation.contactPhoneRequired'))
      .max(20, t('tenantForm.validation.phoneMax')),
    logoUrl: z
      .string()
      .trim()
      .max(500, t('tenantForm.validation.logoMax'))
      .refine(isValidOptionalHttpUrl, t('tenantForm.validation.logoInvalid'))
      .optional()
      .or(z.literal('')),
  })
}

export function createTenantFormSchema(t: TFunction) {
  return updateTenantFormSchema(t)
    .extend({
      slug: z
        .string()
        .trim()
        .min(1, t('tenantForm.validation.slugRequired'))
        .max(100, t('tenantForm.validation.slugMax'))
        .regex(SLUG_REGEX, t('tenantForm.validation.slugInvalid')),
      ownerFullName: z
        .string()
        .trim()
        .min(1, t('tenantForm.validation.ownerNameRequired'))
        .max(150, t('tenantForm.validation.nameMax')),
      ownerEmail: z
        .string()
        .trim()
        .min(1, t('tenantForm.validation.ownerEmailRequired'))
        .email(t('tenantForm.validation.emailInvalid'))
        .max(255, t('tenantForm.validation.emailMax')),
      ownerPhone: z
        .string()
        .trim()
        .min(1, t('tenantForm.validation.ownerPhoneRequired'))
        .max(20, t('tenantForm.validation.phoneMax')),
      ownerJobTitle: z
        .string()
        .trim()
        .max(100, t('tenantForm.validation.jobTitleMax'))
        .optional()
        .or(z.literal('')),
      planId: z
        .number({ message: t('tenantForm.validation.planRequired') })
        .int()
        .min(1, t('tenantForm.validation.planRequired')),
      isTrial: z.boolean(),
      trialDays: z
        .number()
        .int()
        .min(1, t('tenantForm.validation.trialDaysRange'))
        .max(365, t('tenantForm.validation.trialDaysRange'))
        .optional(),
      billingCycle: z.enum(['default', 'Monthly', 'Yearly']),
    })
}

export type CreateTenantFormValues = z.infer<
  ReturnType<typeof createTenantFormSchema>
>
export type UpdateTenantFormValues = z.infer<
  ReturnType<typeof updateTenantFormSchema>
>
