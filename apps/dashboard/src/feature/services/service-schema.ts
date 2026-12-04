import type { TFunction } from 'i18next'
import { z } from 'zod'

export const TICKET_PREFIX_REGEX = /^[A-Za-z]{1,4}$/

export const createServiceFormSchema = (t: TFunction<'services'>) =>
  z.object({
    name: z
      .string()
      .trim()
      .min(2, { message: t('form.nameMin') })
      .max(120, { message: t('form.nameMax') }),
    description: z
      .string()
      .max(500, { message: t('form.descriptionMax') })
      .optional()
      .or(z.literal('')),
    ticketPrefix: z
      .string()
      .trim()
      .min(1, { message: t('form.ticketPrefixRequired') })
      .regex(TICKET_PREFIX_REGEX, { message: t('form.ticketPrefixInvalid') }),
    estimatedDurationMinutes: z
      .number({ message: t('form.durationRequired') })
      .int({ message: t('form.durationRange') })
      .min(1, { message: t('form.durationRange') })
      .max(480, { message: t('form.durationRange') }),
    price: z
      .string()
      .optional()
      .refine(
        (val) => {
          if (!val || val.trim() === '') return true
          const parsed = Number(val)
          return Number.isFinite(parsed) && parsed >= 0
        },
        { message: t('form.priceInvalid') },
      ),
    branchIds: z.array(z.string()),
  })

export type ServiceFormValues = z.infer<ReturnType<typeof createServiceFormSchema>>
