import { z } from 'zod'
import type { TFunction } from 'i18next'

function optionalNonNegativeInt(t: TFunction) {
  return z
    .number({ message: t('plans:form.mustBeInteger') })
    .int({ message: t('plans:form.mustBeInteger') })
    .min(0, { message: t('plans:form.minZero') })
    .nullable()
}

export const createPlanFormSchema = (t: TFunction) =>
  z
    .object({
      name: z
        .string()
        .trim()
        .min(1, { message: t('plans:form.nameRequired') })
        .max(100, { message: t('plans:form.nameMax') }),
      description: z
        .string()
        .max(500, { message: t('plans:form.descriptionMax') })
        .optional()
        .or(z.literal('')),
      isActive: z.boolean(),
      monthlyEnabled: z.boolean(),
      monthlyPrice: z
        .number({ message: t('plans:form.priceRequired') })
        .min(0, { message: t('plans:form.priceMin') })
        .nullable(),
      yearlyEnabled: z.boolean(),
      yearlyPrice: z
        .number({ message: t('plans:form.priceRequired') })
        .min(0, { message: t('plans:form.priceMin') })
        .nullable(),
      maxBranches: optionalNonNegativeInt(t),
      maxStaff: optionalNonNegativeInt(t),
      maxStaffPerBranch: optionalNonNegativeInt(t),
      maxServices: optionalNonNegativeInt(t),
      maxServicesPerBranch: optionalNonNegativeInt(t),
      maxCounters: optionalNonNegativeInt(t),
      maxCountersPerBranch: optionalNonNegativeInt(t),
      maxMonthlyTickets: optionalNonNegativeInt(t),
      maxMonthlyAppointments: optionalNonNegativeInt(t),
    })
    .superRefine((data, ctx) => {
      if (!data.monthlyEnabled && !data.yearlyEnabled) {
        ctx.addIssue({
          code: z.ZodIssueCode.custom,
          message: t('plans:form.atLeastOneBillingOption'),
          path: ['monthlyEnabled'],
        })
      }

      if (data.monthlyEnabled && (data.monthlyPrice === null || Number.isNaN(data.monthlyPrice))) {
        ctx.addIssue({
          code: z.ZodIssueCode.custom,
          message: t('plans:form.priceRequired'),
          path: ['monthlyPrice'],
        })
      }

      if (data.yearlyEnabled && (data.yearlyPrice === null || Number.isNaN(data.yearlyPrice))) {
        ctx.addIssue({
          code: z.ZodIssueCode.custom,
          message: t('plans:form.priceRequired'),
          path: ['yearlyPrice'],
        })
      }

      if (
        data.maxStaff !== null &&
        data.maxStaffPerBranch !== null &&
        data.maxStaffPerBranch > data.maxStaff
      ) {
        ctx.addIssue({
          code: z.ZodIssueCode.custom,
          message: t('plans:form.staffPerBranchExceedsTotal'),
          path: ['maxStaffPerBranch'],
        })
      }

      if (
        data.maxServices !== null &&
        data.maxServicesPerBranch !== null &&
        data.maxServicesPerBranch > data.maxServices
      ) {
        ctx.addIssue({
          code: z.ZodIssueCode.custom,
          message: t('plans:form.servicesPerBranchExceedsTotal'),
          path: ['maxServicesPerBranch'],
        })
      }

      if (
        data.maxCounters !== null &&
        data.maxCountersPerBranch !== null &&
        data.maxCountersPerBranch > data.maxCounters
      ) {
        ctx.addIssue({
          code: z.ZodIssueCode.custom,
          message: t('plans:form.countersPerBranchExceedsTotal'),
          path: ['maxCountersPerBranch'],
        })
      }
    })

export type PlanFormValues = z.infer<ReturnType<typeof createPlanFormSchema>>
