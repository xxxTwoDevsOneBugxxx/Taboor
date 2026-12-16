import * as React from 'react'
import { createFileRoute, useNavigate } from '@tanstack/react-router'
import { useMutation, useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import {
  AlertCircleIcon,
  CheckCircle2Icon,
  EyeIcon,
  EyeOffIcon,
  MailCheckIcon,
  ShieldCheckIcon,
} from 'lucide-react'
import BrandPanel from '#/feature/auth/Components/BrandPanel'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
import { Label } from '#/components/ui/label'
import { Spinner } from '#/components/ui/spinner'
import { usersApi } from '#/feature/users/api/users-api'
import { usePublicPlatformConfig } from '#/feature/settings/hooks/use-platform-settings'
import { createNewPasswordSchema } from '#/feature/auth/auth-schema'
import { PasswordPolicyChecklist } from '#/feature/auth/Components/PasswordPolicyChecklist'

interface AcceptInvitationSearch {
  token?: string
}

export const Route = createFileRoute('/accept-invitation')({
  validateSearch: (
    search: Record<string, unknown>,
  ): AcceptInvitationSearch => ({
    token:
      typeof search.token === 'string' && search.token.trim()
        ? search.token.trim()
        : undefined,
  }),
  component: AcceptInvitationPage,
})

function AcceptInvitationPage() {
  const { token } = Route.useSearch()
  const { t, i18n } = useTranslation('users')
  const { t: tAuth } = useTranslation('auth')
  const navigate = useNavigate()
  const isRtl = i18n.dir() === 'rtl'
  const { data: publicConfig } = usePublicPlatformConfig()

  const [newPassword, setNewPassword] = React.useState('')
  const [confirmPassword, setConfirmPassword] = React.useState('')
  const [showPassword, setShowPassword] = React.useState(false)
  const [showConfirm, setShowConfirm] = React.useState(false)
  const [fieldErrors, setFieldErrors] = React.useState<Record<string, string>>(
    {},
  )
  const [serverError, setServerError] = React.useState<string | null>(null)
  const [completed, setCompleted] = React.useState(false)

  const validationQuery = useQuery({
    queryKey: ['public-invitation-validate', token],
    queryFn: () => usersApi.validateInvitation(token ?? ''),
    enabled: Boolean(token),
    retry: false,
  })

  const acceptMutation = useMutation({
    mutationFn: () => usersApi.acceptInvitation(token ?? '', newPassword),
    onSuccess: () => {
      setCompleted(true)
      setServerError(null)
    },
    onError: (err: Error) => {
      setServerError(err.message || t('publicInvitation.acceptFailed'))
    },
  })

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault()
    setFieldErrors({})
    setServerError(null)

    const parsed = createNewPasswordSchema(
      tAuth,
      publicConfig?.security,
    ).safeParse({
      newPassword,
      confirmPassword,
    })

    if (!parsed.success) {
      const nextErrors: Record<string, string> = {}
      for (const issue of parsed.error.issues) {
        const key = String(issue.path[0] ?? 'newPassword')
        if (!nextErrors[key]) {
          nextErrors[key] = issue.message
        }
      }
      setFieldErrors(nextErrors)
      return
    }

    acceptMutation.mutate()
  }

  return (
    <div dir={isRtl ? 'rtl' : 'ltr'} className="flex h-dvh overflow-hidden">
      <BrandPanel />

      <div className="flex flex-1 items-center justify-center overflow-y-auto bg-background p-6 sm:p-10">
        <div className="w-full max-w-md space-y-6">
          {!token ? (
            <div className="space-y-4 rounded-xl border bg-card p-6 text-center shadow-sm">
              <div className="mx-auto flex size-12 items-center justify-center rounded-full bg-destructive/10 text-destructive">
                <AlertCircleIcon className="size-6" />
              </div>
              <div className="space-y-1.5">
                <h1 className="text-xl font-semibold">
                  {t('publicInvitation.missingTokenTitle')}
                </h1>
                <p className="text-sm text-muted-foreground">
                  {t('publicInvitation.missingTokenDescription')}
                </p>
              </div>
              <Button
                className="w-full"
                onClick={() => navigate({ to: '/login' })}
              >
                {t('publicInvitation.backToLogin')}
              </Button>
            </div>
          ) : validationQuery.isLoading ? (
            <div className="flex flex-col items-center justify-center gap-3 rounded-xl border bg-card p-10 text-center shadow-sm">
              <Spinner className="size-7 text-primary" />
              <p className="text-sm text-muted-foreground">
                {t('publicInvitation.validating')}
              </p>
            </div>
          ) : validationQuery.isError || !validationQuery.data?.isValid ? (
            <div className="space-y-4 rounded-xl border bg-card p-6 text-center shadow-sm">
              <div className="mx-auto flex size-12 items-center justify-center rounded-full bg-destructive/10 text-destructive">
                <AlertCircleIcon className="size-6" />
              </div>
              <div className="space-y-1.5">
                <h1 className="text-xl font-semibold">
                  {t('publicInvitation.invalidTitle')}
                </h1>
                <p className="text-sm text-muted-foreground">
                  {validationQuery.data?.reason ||
                    t('publicInvitation.invalidDescription')}
                </p>
              </div>
              <Button
                className="w-full"
                onClick={() => navigate({ to: '/login' })}
              >
                {t('publicInvitation.backToLogin')}
              </Button>
            </div>
          ) : completed ? (
            <div className="space-y-4 rounded-xl border bg-card p-6 text-center shadow-sm">
              <div className="mx-auto flex size-12 items-center justify-center rounded-full bg-emerald-500/15 text-emerald-600 dark:text-emerald-400">
                <CheckCircle2Icon className="size-6" />
              </div>
              <div className="space-y-1.5">
                <h1 className="text-xl font-semibold">
                  {t('publicInvitation.successTitle')}
                </h1>
                <p className="text-sm text-muted-foreground">
                  {t('publicInvitation.successDescription')}
                </p>
              </div>
              <Button
                className="w-full"
                onClick={() => navigate({ to: '/login' })}
              >
                {t('publicInvitation.goToLogin')}
              </Button>
            </div>
          ) : (
            <div className="space-y-6 rounded-xl border bg-card p-6 shadow-sm sm:p-8">
              <div className="space-y-2">
                <div className="inline-flex items-center gap-2 rounded-full bg-primary/10 px-3 py-1 text-xs font-medium text-primary">
                  <MailCheckIcon className="size-3.5" />
                  <span>{t('publicInvitation.badge')}</span>
                </div>
                <h1 className="text-2xl font-bold tracking-tight">
                  {t('publicInvitation.title')}
                </h1>
                <p className="text-sm text-muted-foreground">
                  {t('publicInvitation.description', {
                    name:
                      validationQuery.data.fullName ||
                      validationQuery.data.email ||
                      '',
                  })}
                </p>
              </div>

              {validationQuery.data.email && (
                <div className="rounded-lg border bg-muted/40 px-3.5 py-2.5 text-sm">
                  <div className="text-xs text-muted-foreground">
                    {t('publicInvitation.accountEmail')}
                  </div>
                  <div className="font-medium break-all" dir="ltr">
                    {validationQuery.data.email}
                  </div>
                </div>
              )}

              {serverError && (
                <div className="flex items-start gap-2 rounded-lg border border-destructive/30 bg-destructive/10 p-3 text-sm text-destructive">
                  <AlertCircleIcon className="mt-0.5 size-4 shrink-0" />
                  <span>{serverError}</span>
                </div>
              )}

              <form onSubmit={handleSubmit} className="space-y-4">
                <div className="space-y-1.5">
                  <Label htmlFor="accept-new-password">
                    {t('publicInvitation.newPassword')}
                  </Label>
                  <div className="relative">
                    <Input
                      id="accept-new-password"
                      type={showPassword ? 'text' : 'password'}
                      value={newPassword}
                      onChange={(e) => setNewPassword(e.target.value)}
                      placeholder={t('publicInvitation.passwordPlaceholder')}
                      autoComplete="new-password"
                      className="pe-10"
                    />
                    <button
                      type="button"
                      onClick={() => setShowPassword((prev) => !prev)}
                      className="absolute inset-y-0 end-0 flex items-center px-3 text-muted-foreground hover:text-foreground"
                      aria-label={t('publicInvitation.togglePassword')}
                    >
                      {showPassword ? (
                        <EyeOffIcon className="size-4" />
                      ) : (
                        <EyeIcon className="size-4" />
                      )}
                    </button>
                  </div>
                  {fieldErrors.newPassword && (
                    <p className="text-xs text-destructive">
                      {fieldErrors.newPassword}
                    </p>
                  )}
                  <PasswordPolicyChecklist
                    password={newPassword}
                    policy={publicConfig?.security}
                  />
                </div>

                <div className="space-y-1.5">
                  <Label htmlFor="accept-confirm-password">
                    {t('publicInvitation.confirmPassword')}
                  </Label>
                  <div className="relative">
                    <Input
                      id="accept-confirm-password"
                      type={showConfirm ? 'text' : 'password'}
                      value={confirmPassword}
                      onChange={(e) => setConfirmPassword(e.target.value)}
                      placeholder={t('publicInvitation.confirmPlaceholder')}
                      autoComplete="new-password"
                      className="pe-10"
                    />
                    <button
                      type="button"
                      onClick={() => setShowConfirm((prev) => !prev)}
                      className="absolute inset-y-0 end-0 flex items-center px-3 text-muted-foreground hover:text-foreground"
                      aria-label={t('publicInvitation.togglePassword')}
                    >
                      {showConfirm ? (
                        <EyeOffIcon className="size-4" />
                      ) : (
                        <EyeIcon className="size-4" />
                      )}
                    </button>
                  </div>
                  {fieldErrors.confirmPassword && (
                    <p className="text-xs text-destructive">
                      {fieldErrors.confirmPassword}
                    </p>
                  )}
                </div>

                <Button
                  type="submit"
                  className="w-full"
                  disabled={acceptMutation.isPending}
                >
                  {acceptMutation.isPending ? (
                    <>
                      <Spinner className="me-2 size-4" />
                      {t('publicInvitation.submitting')}
                    </>
                  ) : (
                    <>
                      <ShieldCheckIcon className="me-2 size-4" />
                      {t('publicInvitation.submit')}
                    </>
                  )}
                </Button>
              </form>
            </div>
          )}
        </div>
      </div>
    </div>
  )
}
