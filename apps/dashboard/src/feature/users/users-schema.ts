import { z } from 'zod'

export const createUserSchema = z.object({
  fullName: z.string().trim().min(1, 'required').max(150, 'max150'),
  email: z.string().trim().email('email').max(256, 'max256'),
  phoneNumber: z.string().trim().max(20, 'max20').optional(),
  nationalId: z.string().trim().max(30, 'max30').optional(),
  preferredLanguage: z.enum(['en', 'ar']).optional(),
  roleIds: z.array(z.string()).default([]),
})

export const editUserSchema = z.object({
  fullName: z.string().trim().min(1, 'required').max(150, 'max150'),
  phoneNumber: z.string().trim().max(20, 'max20').optional(),
  nationalId: z.string().trim().max(30, 'max30').optional(),
  preferredLanguage: z.enum(['en', 'ar']).optional(),
  roleIds: z.array(z.string()).default([]),
})

export const changeEmailSchema = z.object({
  newEmail: z.string().trim().email('email').max(256, 'max256'),
})

export const blockUserSchema = z.object({
  reason: z.string().trim().min(1, 'required').max(500, 'max500'),
  duration: z.enum([
    '1h',
    '6h',
    '24h',
    '3d',
    '7d',
    '14d',
    '30d',
    '90d',
    'custom',
    'indefinite',
  ]),
  customBlockedUntil: z.string().optional(),
})

export const acceptInvitationSchema = z
  .object({
    newPassword: z
      .string()
      .min(8, 'min8')
      .regex(/\d/, 'digit')
      .regex(/[A-Z]/, 'uppercase'),
    confirmPassword: z.string(),
  })
  .refine((data) => data.newPassword === data.confirmPassword, {
    message: 'mismatch',
    path: ['confirmPassword'],
  })
