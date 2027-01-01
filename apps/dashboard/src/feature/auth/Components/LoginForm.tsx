import { Logo } from '#/components/brand/logo'
import { Button } from '#/components/ui/button'
import {
  Field,
  FieldError,
  FieldGroup,
  FieldLabel,
} from '#/components/ui/field'
import { Input } from '#/components/ui/input'
import { Link, useNavigate } from '@tanstack/react-router'
import { isAxiosError } from 'axios'
import { CheckCircle2, Eye, EyeOff, Info } from 'lucide-react'
import { useMemo, useState } from 'react'
import { useLogin } from '../hooks/use-login'
import { Controller, useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { createLoginSchema } from '../auth-schema'
import type { LoginFormValues } from '../auth-schema'
import { Spinner } from '#/components/ui/spinner'
import { useTranslation } from 'react-i18next'
import {
  fetchPlatformPermissionsSafe,
  resolveSafeReturnTo,
} from '#/lib/auth-routing'
import { isEndUser, isPlatformAdmin } from '#/lib/isPlatformAdmin'
import { usePublicPlatformConfig } from '#/feature/settings/hooks/use-platform-settings'

interface LoginFormProps {
  initialEmail?: string
  status?: 'password-set' | 'password-reset'
  returnTo?: string
}

export default function LoginForm({
  initialEmail,
  status,
  returnTo,
}: LoginFormProps) {
  const navigate = useNavigate()
  const login = useLogin()
  const [showPassword, setShowPassword] = useState(false)
  const [notAuthorized, setNotAuthorized] = useState(false)
  const { t } = useTranslation('auth')
  const { data: publicConfig } = usePublicPlatformConfig()
  const emailPasswordDisabled =
    publicConfig?.authentication?.emailPasswordEnabled === false

  const resolver = useMemo(() => zodResolver(createLoginSchema(t)), [t])

  const form = useForm({
    resolver,
    defaultValues: {
      email: initialEmail ?? '',
      password: '',
    },
  })

  const onSubmit = (values: LoginFormValues) => {
    setNotAuthorized(false)
    login.mutate(values, {
      onSuccess: async (data) => {
        // Mobile end-user accounts ('Customer' / 'User') are not permitted on the web dashboard
        if (isEndUser(data.user)) {
          setNotAuthorized(true)
          // revoke the just-issued refresh cookie so session doesn't persist
          const { useAuthStore } = await import('../auth-store')
          const { apiClient } = await import('#/lib/client')
          useAuthStore.getState().clearAuth()
          try {
            await apiClient.post('/Auth/logout')
          } catch {
            // ignore logout failure — we already cleared local auth
          }
          return
        }

        const permissions = isPlatformAdmin(data.user)
          ? await fetchPlatformPermissionsSafe(data.user)
          : null
        const target = resolveSafeReturnTo(returnTo, data.user, permissions)
        navigate({ href: target })
      },
    })
  }

  return (
    <main className="flex flex-1 items-center justify-center bg-paper px-6 py-8 sm:px-12">
      <div className="w-full max-w-lg">
        <div className="mb-6 lg:hidden">
          <Logo size="sm" />
        </div>

        <span className="text-xs font-semibold tracking-widest text-teal uppercase">
          {t('brand.eyebrow')}
        </span>
        <h1 className="mt-3 text-3xl font-black tracking-tight text-ink sm:text-4xl">
          {t('brand.title')}
        </h1>
        <p className="mt-2 text-sm text-muted-foreground">
          {t('brand.subtitle')}
        </p>

        {status && (
          <div
            className="mt-5 flex items-center gap-2.5 rounded-xl border border-teal/30 bg-teal/10 px-4 py-3 text-sm font-medium text-ink"
            role="status"
          >
            <CheckCircle2 className="size-4 shrink-0 text-teal" />
            <span>
              {status === 'password-set'
                ? t('setPassword.successBanner')
                : t('resetPassword.successBanner')}
            </span>
          </div>
        )}

        {emailPasswordDisabled && (
          <div
            className="mt-5 flex items-start gap-2.5 rounded-xl border border-amber-500/30 bg-amber-500/10 px-4 py-3 text-sm text-ink"
            role="status"
          >
            <Info className="mt-0.5 size-4 shrink-0 text-amber-600" />
            <span>{t('form.emailPasswordDisabledNotice')}</span>
          </div>
        )}

        <form className="mt-7 space-y-4" onSubmit={form.handleSubmit(onSubmit)}>
          <FieldGroup>
            <Controller
              name="email"
              control={form.control}
              render={({ field, fieldState }) => (
                <Field data-invalid={fieldState.invalid}>
                  <FieldLabel htmlFor={field.name}>
                    {t('form.email')}
                  </FieldLabel>
                  <Input
                    {...field}
                    id={field.name}
                    autoComplete="email"
                    placeholder={t('form.emailPlaceholder')}
                    className="h-11 text-base"
                    aria-invalid={fieldState.invalid}
                  />
                  {fieldState.invalid && (
                    <FieldError errors={[fieldState.error]} />
                  )}
                </Field>
              )}
            />

            <Controller
              name="password"
              control={form.control}
              render={({ field, fieldState }) => (
                <Field data-invalid={fieldState.invalid}>
                  <FieldLabel htmlFor={field.name}>
                    {t('form.password')}
                  </FieldLabel>
                  <div className="relative">
                    <Input
                      {...field}
                      id={field.name}
                      type={showPassword ? 'text' : 'password'}
                      autoComplete="current-password"
                      placeholder={t('form.passwordPlaceholder')}
                      className="h-11 pe-11 text-base"
                      aria-invalid={fieldState.invalid}
                    />
                    <button
                      type="button"
                      onClick={() => setShowPassword((v) => !v)}
                      className="absolute top-1/2 end-3 -translate-y-1/2 rounded-md p-1 text-muted-foreground transition-colors hover:text-ink focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none"
                      aria-label={
                        showPassword
                          ? t('form.hidePassword')
                          : t('form.showPassword')
                      }
                    >
                      {showPassword ? (
                        <EyeOff className="size-4" />
                      ) : (
                        <Eye className="size-4" />
                      )}
                    </button>
                  </div>
                  {fieldState.invalid && (
                    <FieldError errors={[fieldState.error]} />
                  )}
                </Field>
              )}
            />
          </FieldGroup>

          <div className="flex items-center justify-between">
            <label className="flex cursor-pointer items-center gap-2 text-sm text-muted-foreground select-none">
              <input
                type="checkbox"
                name="remember"
                className="size-4 rounded border-input accent-teal"
              />
              {t('form.rememberMe')}
            </label>
            <Link
              to="/reset-password"
              className="text-sm font-medium text-teal transition-colors hover:text-ink"
            >
              {t('form.forgotPassword')}
            </Link>
          </div>

          <Button
            type="submit"
            className="h-12 w-full text-base"
            disabled={login.isPending}
          >
            {login.isPending ? (
              <>
                {t('form.submitting')}
                <Spinner />
              </>
            ) : (
              t('form.submit')
            )}
          </Button>

          {notAuthorized && (
            <p className="text-sm text-destructive" role="alert">
              {t('form.notAuthorized')}
            </p>
          )}

          {login.isError && !notAuthorized && (
            <p className="text-sm text-destructive" role="alert">
              {isAxiosError(login.error) &&
              login.error.response?.status === 403 &&
              typeof login.error.response.data?.message === 'string'
                ? login.error.response.data.message
                : t('form.invalidCredentials')}
            </p>
          )}
        </form>

        <p className="mt-6 text-center text-sm text-muted-foreground">
          {t('form.haveSetupCode')}{' '}
          <Link
            to="/set-password"
            className="font-medium text-teal transition-colors hover:text-ink"
          >
            {t('form.setPasswordLink')}
          </Link>
        </p>
      </div>
    </main>
  )
}
