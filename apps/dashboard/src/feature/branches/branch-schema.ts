import type { TFunction } from 'i18next'
import { z } from 'zod'
import { DAYS_OF_WEEK } from './branches-types'
import type { BranchWorkingHour } from './branches-types'

const TIME_PATTERN = /^([01]\d|2[0-3]):[0-5]\d$/
const EGYPTIAN_PHONE_PATTERN =
  /^(?:(?:\+20|0020|0)1[0125]\d{8}|(?:\+20|0020|0)(?:2\d{8}|[3-9]\d{7,8}))$/

function isValidEgyptianPhone(value: string): boolean {
  const normalized = value.trim().replace(/[\s\-()]+/g, '')
  return EGYPTIAN_PHONE_PATTERN.test(normalized)
}

export function createDefaultWorkingHours(): BranchWorkingHour[] {
  return DAYS_OF_WEEK.map((dayOfWeek) =>
    dayOfWeek === 'Friday'
      ? { dayOfWeek, isOpen: false, openTime: null, closeTime: null }
      : { dayOfWeek, isOpen: true, openTime: '09:00', closeTime: '21:00' },
  )
}

function isValidHttpUrl(value?: string | null): boolean {
  if (!value || value.trim().length === 0) return true
  try {
    const parsed = new URL(value.trim())
    return parsed.protocol === 'http:' || parsed.protocol === 'https:'
  } catch {
    return false
  }
}

export const createBranchFormSchema = (t: TFunction<'branches'>) =>
  z
    .object({
      name: z
        .string()
        .trim()
        .min(1, { message: t('validation.nameRequired') })
        .max(150, { message: t('validation.nameMax') }),
      address: z
        .string()
        .trim()
        .min(1, { message: t('validation.addressRequired') })
        .max(300, { message: t('validation.addressMax') }),
      city: z
        .string()
        .max(100, { message: t('validation.cityMax') })
        .optional()
        .or(z.literal('')),
      phone: z
        .string()
        .trim()
        .min(1, { message: t('validation.phoneRequired') })
        .max(20, { message: t('validation.phoneMax') })
        .refine(isValidEgyptianPhone, {
          message: t('validation.phoneInvalid'),
        }),
      latitude: z
        .number()
        .min(-90, { message: t('validation.invalidCoordinates') })
        .max(90, { message: t('validation.invalidCoordinates') })
        .nullable()
        .optional(),
      longitude: z
        .number()
        .min(-180, { message: t('validation.invalidCoordinates') })
        .max(180, { message: t('validation.invalidCoordinates') })
        .nullable()
        .optional(),
      googleMapsUrl: z
        .string()
        .max(500, { message: t('validation.googleMapsUrlMax') })
        .refine(isValidHttpUrl, {
          message: t('validation.googleMapsUrlInvalid'),
        })
        .optional()
        .or(z.literal('')),
      workingHours: z
        .array(
          z.object({
            dayOfWeek: z.enum(DAYS_OF_WEEK),
            isOpen: z.boolean(),
            openTime: z.string().nullable().optional(),
            closeTime: z.string().nullable().optional(),
          }),
        )
        .length(7, { message: t('validation.workingHoursCount') })
        .superRefine((items, ctx) => {
          items.forEach((item, index) => {
            if (!item.isOpen) return

            const hasValidOpen =
              typeof item.openTime === 'string' &&
              TIME_PATTERN.test(item.openTime)
            const hasValidClose =
              typeof item.closeTime === 'string' &&
              TIME_PATTERN.test(item.closeTime)

            if (!hasValidOpen) {
              ctx.addIssue({
                code: 'custom',
                message: t('validation.openTimeRequired'),
                path: [index, 'openTime'],
              })
            }

            if (!hasValidClose) {
              ctx.addIssue({
                code: 'custom',
                message: t('validation.closeTimeRequired'),
                path: [index, 'closeTime'],
              })
            }

            if (
              hasValidOpen &&
              hasValidClose &&
              item.closeTime! <= item.openTime!
            ) {
              ctx.addIssue({
                code: 'custom',
                message: t('validation.closeAfterOpen'),
                path: [index, 'closeTime'],
              })
            }
          })
        }),
    })
    .superRefine((data, ctx) => {
      const hasLat = typeof data.latitude === 'number'
      const hasLng = typeof data.longitude === 'number'

      if (hasLat !== hasLng) {
        ctx.addIssue({
          code: 'custom',
          message: t('validation.coordinatesPairRequired'),
          path: hasLat ? ['longitude'] : ['latitude'],
        })
      }
    })

export type BranchFormValues = z.infer<ReturnType<typeof createBranchFormSchema>>
