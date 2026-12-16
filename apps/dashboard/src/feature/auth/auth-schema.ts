import { z } from 'zod'
import type { TFunction } from 'i18next'
import type { PublicPlatformSecurity } from '#/feature/settings/types/platform-settings.types'
import { resolvePasswordPolicy } from './Components/PasswordPolicyChecklist'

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

export const createNewPasswordSchema = (
  t: TFunction,
  policy?: PublicPlatformSecurity | null,
) => {
  const effective = resolvePasswordPolicy(policy)
  return z
    .object({
      newPassword: z
        .string()
        .superRefine((val, ctx) => {
          if (val.length < effective.passwordMinLength) {
            ctx.addIssue({
              code: 'custom',
              message: t('form.passwordPolicy.tooShort', {
                min: effective.passwordMinLength,
                defaultValue: t('form.passwordMin'),
              }),
            })
          }
          if (val.length > effective.passwordMaxLength) {
            ctx.addIssue({
              code: 'custom',
              message: t('form.passwordPolicy.tooLong', {
                max: effective.passwordMaxLength,
              }),
            })
          }
          if (effective.passwordRequireUppercase && !/[A-Z]/.test(val)) {
            ctx.addIssue({
              code: 'custom',
              message: t('form.passwordUppercase'),
            })
          }
          if (effective.passwordRequireLowercase && !/[a-z]/.test(val)) {
            ctx.addIssue({
              code: 'custom',
              message: t('form.passwordPolicy.lowercaseRequired'),
            })
          }
          if (effective.passwordRequireDigit && !/[0-9]/.test(val)) {
            ctx.addIssue({
              code: 'custom',
              message: t('form.passwordDigit'),
            })
          }
          if (
            effective.passwordRequireNonAlphanumeric &&
            !/[^a-zA-Z0-9]/.test(val)
          ) {
            ctx.addIssue({
              code: 'custom',
              message: t('form.passwordPolicy.specialRequired'),
            })
          }
        }),
      confirmPassword: z.string().min(1, t('form.confirmPasswordRequired')),
    })
    .refine((data) => data.newPassword === data.confirmPassword, {
      path: ['confirmPassword'],
      message: t('form.passwordsMismatch'),
    })
}

export type NewPasswordFormValues = z.infer<
  ReturnType<typeof createNewPasswordSchema>
>
