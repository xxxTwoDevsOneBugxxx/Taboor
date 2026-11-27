import { z } from 'zod'
import type { TFunction } from 'i18next'

export const createLoginSchema = (t: TFunction) =>
  z.object({
    email: z.string().trim().email(t('form.emailInvalid')),
    password: z
      .string()
      .min(8, t('form.passwordMin'))
      .regex(/[A-Z]/, { message: t('form.passwordUppercase') }),
  })

export type LoginFormValues = z.infer<ReturnType<typeof createLoginSchema>>

export const createRequestCodeSchema = (t: TFunction) =>
  z.object({
    email: z.string().trim().email(t('form.emailInvalid')),
  })

export type RequestCodeFormValues = z.infer<
  ReturnType<typeof createRequestCodeSchema>
>

export const createVerifyCodeSchema = (t: TFunction) =>
  z.object({
    email: z.string().trim().email(t('form.emailInvalid')),
    code: z
      .string()
      .trim()
      .regex(/^\d{6}$/, t('form.codeInvalid')),
  })

export type VerifyCodeFormValues = z.infer<
  ReturnType<typeof createVerifyCodeSchema>
>

export const createNewPasswordSchema = (t: TFunction) =>
  z
    .object({
      newPassword: z
        .string()
        .min(8, t('form.passwordMin'))
        .regex(/[A-Z]/, { message: t('form.passwordUppercase') })
        .regex(/[0-9]/, { message: t('form.passwordDigit') }),
      confirmPassword: z.string().min(1, t('form.confirmPasswordRequired')),
    })
    .refine((data) => data.newPassword === data.confirmPassword, {
      path: ['confirmPassword'],
      message: t('form.passwordsMismatch'),
    })

export type NewPasswordFormValues = z.infer<
  ReturnType<typeof createNewPasswordSchema>
>
