import { z } from 'zod'
import i18n from '#/lib/i18n'

export function createRoleSchema() {
  return z.object({
    name: z
      .string()
      .trim()
      .min(1, i18n.t('roles:form.validation.nameRequired'))
      .max(100, i18n.t('roles:form.validation.nameMaxLength')),
    description: z
      .string()
      .max(500, i18n.t('roles:form.validation.descriptionMaxLength'))
      .optional()
      .or(z.literal('')),
  })
}

export type RoleFormValues = z.infer<ReturnType<typeof createRoleSchema>>
