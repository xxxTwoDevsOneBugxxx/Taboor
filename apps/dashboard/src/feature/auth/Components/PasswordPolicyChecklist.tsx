import { CheckCircle2Icon, CircleIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import type { PublicPlatformSecurity } from '#/feature/settings/types/platform-settings.types'
import { cn } from '@/lib/utils'

export const DEFAULT_PUBLIC_PASSWORD_POLICY: PublicPlatformSecurity = {
  passwordMinLength: 8,
  passwordMaxLength: 128,
  passwordRequireUppercase: true,
  passwordRequireLowercase: false,
  passwordRequireDigit: true,
  passwordRequireNonAlphanumeric: false,
}

export function resolvePasswordPolicy(
  policy?: PublicPlatformSecurity | null,
): PublicPlatformSecurity {
  return policy ?? DEFAULT_PUBLIC_PASSWORD_POLICY
}

interface PasswordPolicyChecklistProps {
  password: string
  policy?: PublicPlatformSecurity | null
}

export function PasswordPolicyChecklist({
  password,
  policy,
}: PasswordPolicyChecklistProps) {
  const { t } = useTranslation('auth')
  const effective = resolvePasswordPolicy(policy)

  const rules: { id: string; label: string; met: boolean }[] = [
    {
      id: 'length',
      label: t('form.passwordPolicy.lengthRange', {
        min: effective.passwordMinLength,
        max: effective.passwordMaxLength,
      }),
      met:
        password.length >= effective.passwordMinLength &&
        password.length <= effective.passwordMaxLength,
    },
  ]

  if (effective.passwordRequireUppercase) {
    rules.push({
      id: 'uppercase',
      label: t('form.passwordPolicy.uppercase'),
      met: /[A-Z]/.test(password),
    })
  }

  if (effective.passwordRequireLowercase) {
    rules.push({
      id: 'lowercase',
      label: t('form.passwordPolicy.lowercase'),
      met: /[a-z]/.test(password),
    })
  }

  if (effective.passwordRequireDigit) {
    rules.push({
      id: 'digit',
      label: t('form.passwordPolicy.digit'),
      met: /[0-9]/.test(password),
    })
  }

  if (effective.passwordRequireNonAlphanumeric) {
    rules.push({
      id: 'special',
      label: t('form.passwordPolicy.special'),
      met: /[^a-zA-Z0-9]/.test(password),
    })
  }

  return (
    <ul
      className="mt-2 space-y-1 rounded-lg border border-border/70 bg-muted/30 px-3 py-2 text-xs"
      aria-label={t('form.passwordPolicy.title')}
    >
      {rules.map((rule) => (
        <li
          key={rule.id}
          className={cn(
            'flex items-center gap-1.5 transition-colors',
            rule.met ? 'text-emerald-700 dark:text-emerald-400' : 'text-muted-foreground',
          )}
        >
          {rule.met ? (
            <CheckCircle2Icon className="size-3.5 shrink-0" />
          ) : (
            <CircleIcon className="size-3.5 shrink-0 opacity-60" />
          )}
          <span>{rule.label}</span>
        </li>
      ))}
    </ul>
  )
}
