import { useEffect, useMemo, useState } from 'react'
import { Controller, useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { Link, useNavigate } from '@tanstack/react-router'
import { isAxiosError } from 'axios'
import type { AxiosError } from 'axios'
import { REGEXP_ONLY_DIGITS } from 'input-otp'
import { ArrowLeft, CheckCircle2, Eye, EyeOff } from 'lucide-react'
import { useTranslation } from 'react-i18next'

import { Logo } from '#/components/brand/logo'
import { PasswordPolicyChecklist } from './PasswordPolicyChecklist'
import { Button } from '#/components/ui/button'
import {
  Field,
  FieldError,
  FieldGroup,
  FieldLabel,
} from '#/components/ui/field'
import { Input } from '#/components/ui/input'
import {
  InputOTP,
  InputOTPGroup,
  InputOTPSeparator,
  InputOTPSlot,
} from '#/components/ui/input-otp'
import { Spinner } from '#/components/ui/spinner'
import type { ApiResponse } from '#/types/api'
import {
  createNewPasswordSchema,
  createRequestCodeSchema,
  createVerifyCodeSchema,
} from '../auth-schema'
import type {
  NewPasswordFormValues,
  RequestCodeFormValues,
  VerifyCodeFormValues,
} from '../auth-schema'
import {
  useForgotPassword,
  useResetPassword,
  useVerifyResetCode,
} from '../hooks/use-password-flow'
import { usePublicPlatformConfig } from '#/feature/settings/hooks/use-platform-settings'

interface PasswordFlowFormProps {
  mode: 'set' | 'reset'
  initialEmail?: string
  initialCode?: string
}

type FlowStep = 'email' | 'verify' | 'password'

function extractApiErrorMessage(error: unknown, fallback: string): string {
  const data = (error as AxiosError<ApiResponse<unknown> & { detail?: string }> | undefined)
    ?.response?.data
  if (!data || typeof data !== 'object') return fallback
  return (
    data.message ||
    data.error ||
    data.errors?.[0] ||
    data.detail ||
    fallback
  )
}

export default function PasswordFlowForm({
  mode,
  initialEmail,
  initialCode,
}: PasswordFlowFormProps) {
  const navigate = useNavigate()
  const { t } = useTranslation('auth')
  const ns = mode === 'set' ? 'setPassword' : 'resetPassword'

  const [step, setStep] = useState<FlowStep>(
    mode === 'set' ? 'verify' : 'email',
  )
  const [email, setEmail] = useState(initialEmail ?? '')
  const [isEditingEmail, setIsEditingEmail] = useState(
    mode === 'set' && !initialEmail,
  )
  const [verifiedCode, setVerifiedCode] = useState('')
  const [errorMessage, setErrorMessage] = useState<string | null>(null)
  const [infoMessage, setInfoMessage] = useState<string | null>(null)
  const [showNewPassword, setShowNewPassword] = useState(false)
  const [showConfirmPassword, setShowConfirmPassword] = useState(false)
  const [cooldownRemaining, setCooldownRemaining] = useState(0)

  const { data: publicConfig } = usePublicPlatformConfig()
  const configuredCooldown =
    publicConfig?.authentication?.otpResendCooldownSeconds ?? 0

  useEffect(() => {
    if (cooldownRemaining <= 0) return
    const timer = window.setInterval(() => {
      setCooldownRemaining((prev) => (prev > 1 ? prev - 1 : 0))
    }, 1000)
    return () => window.clearInterval(timer)
  }, [cooldownRemaining])

  const applyCooldownFromError = (err: unknown) => {
    if (isAxiosError(err) && err.response?.status === 429) {
      const retryHeader = Number(err.response.headers['retry-after'])
      if (Number.isFinite(retryHeader) && retryHeader > 0) {
        setCooldownRemaining(Math.ceil(retryHeader))
        return
      }
      if (configuredCooldown > 0) {
        setCooldownRemaining(configuredCooldown)
      }
    }
  }

  const forgotPassword = useForgotPassword()
  const verifyResetCode = useVerifyResetCode()
  const resetPassword = useResetPassword()

  const requestCodeResolver = useMemo(
    () => zodResolver(createRequestCodeSchema(t)),
    [t],
  )
  const verifyCodeResolver = useMemo(
    () => zodResolver(createVerifyCodeSchema(t)),
    [t],
  )
  const newPasswordResolver = useMemo(
    () => zodResolver(createNewPasswordSchema(t, publicConfig?.security)),
    [publicConfig?.security, t],
  )

  const emailForm = useForm<RequestCodeFormValues>({
    resolver: requestCodeResolver,
    defaultValues: { email: initialEmail ?? '' },
  })

  const verifyForm = useForm<VerifyCodeFormValues>({
    resolver: verifyCodeResolver,
    defaultValues: {
      email: initialEmail ?? '',
      code: initialCode ?? '',
    },
  })

  const passwordForm = useForm<NewPasswordFormValues>({
    resolver: newPasswordResolver,
    defaultValues: {
      newPassword: '',
      confirmPassword: '',
    },
  })

  const handleRequestCode = (values: RequestCodeFormValues) => {
    const normalizedEmail = values.email.trim()
    setErrorMessage(null)
    setInfoMessage(null)

    forgotPassword.mutate(
      { email: normalizedEmail },
      {
        onSuccess: () => {
          setEmail(normalizedEmail)
          verifyForm.setValue('email', normalizedEmail)
          setStep('verify')
          if (configuredCooldown > 0) {
            setCooldownRemaining(configuredCooldown)
          }
        },
        onError: (err) => {
          applyCooldownFromError(err)
          setErrorMessage(extractApiErrorMessage(err, t('form.genericError')))
        },
      },
    )
  }

  const handleVerifyCode = (values: VerifyCodeFormValues) => {
    const normalizedEmail = values.email.trim()
    const normalizedCode = values.code.trim()
    setErrorMessage(null)
    setInfoMessage(null)

    verifyResetCode.mutate(
      { email: normalizedEmail, code: normalizedCode },
      {
        onSuccess: () => {
          setEmail(normalizedEmail)
          setVerifiedCode(normalizedCode)
          setStep('password')
        },
        onError: (err) => {
          setErrorMessage(extractApiErrorMessage(err, t('form.genericError')))
        },
      },
    )
  }

  const handleResendCode = async () => {
    setErrorMessage(null)
    setInfoMessage(null)

    let targetEmail = email.trim()
    if (mode === 'set') {
      const valid = await verifyForm.trigger('email')
      if (!valid) return
      targetEmail = verifyForm.getValues('email').trim()
    }

    forgotPassword.mutate(
      { email: targetEmail },
      {
        onSuccess: () => {
          setEmail(targetEmail)
          setIsEditingEmail(false)
          setInfoMessage(t(`${ns}.codeResent`))
          if (configuredCooldown > 0) {
            setCooldownRemaining(configuredCooldown)
          }
        },
        onError: (err) => {
          applyCooldownFromError(err)
          setErrorMessage(extractApiErrorMessage(err, t('form.genericError')))
        },
      },
    )
  }

  const handleSetNewPassword = (values: NewPasswordFormValues) => {
    setErrorMessage(null)
    setInfoMessage(null)

    resetPassword.mutate(
      {
        email,
        code: verifiedCode,
        newPassword: values.newPassword,
        confirmPassword: values.confirmPassword,
      },
      {
        onSuccess: () => {
          navigate({
            to: '/login',
            search: {
              email,
              status: mode === 'set' ? 'password-set' : 'password-reset',
            },
          })
        },
        onError: (err) => {
          setErrorMessage(extractApiErrorMessage(err, t('form.genericError')))
        },
      },
    )
  }

  const headingTitle =
    step === 'password'
      ? t(`${ns}.passwordTitle`)
      : step === 'verify' && mode === 'reset'
        ? t('resetPassword.verifyTitle')
        : t(`${ns}.title`)

  const headingSubtitle =
    step === 'password'
      ? t(`${ns}.passwordSubtitle`)
      : step === 'verify'
        ? t(`${ns}.verifySubtitle`)
        : t('resetPassword.emailSubtitle')

  return (
    <main className="flex flex-1 items-center justify-center bg-paper px-6 py-8 sm:px-12">
      <div className="w-full max-w-lg">
        <div className="mb-6 lg:hidden">
          <Logo size="sm" />
        </div>

        <span className="text-xs font-semibold tracking-widest text-teal uppercase">
          {t(`${ns}.eyebrow`)}
        </span>
        <h1 className="mt-3 text-3xl font-black tracking-tight text-ink sm:text-4xl">
          {headingTitle}
        </h1>
        <p className="mt-2 text-sm text-muted-foreground">{headingSubtitle}</p>

        {infoMessage && (
          <div
            className="mt-5 flex items-center gap-2.5 rounded-xl border border-teal/30 bg-teal/10 px-4 py-3 text-sm font-medium text-ink"
            role="status"
          >
            <CheckCircle2 className="size-4 shrink-0 text-teal" />
            <span>{infoMessage}</span>
          </div>
        )}

        {step === 'email' && (
          <form
            className="mt-7 space-y-4"
            onSubmit={emailForm.handleSubmit(handleRequestCode)}
          >
            <FieldGroup>
              <Controller
                name="email"
                control={emailForm.control}
                render={({ field, fieldState }) => (
                  <Field data-invalid={fieldState.invalid}>
                    <FieldLabel htmlFor="reset-email">
                      {t('form.email')}
                    </FieldLabel>
                    <Input
                      {...field}
                      id="reset-email"
                      type="email"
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
            </FieldGroup>

            <Button
              type="submit"
              className="h-12 w-full text-base"
              disabled={forgotPassword.isPending}
            >
              {forgotPassword.isPending ? (
                <>
                  {t('resetPassword.sendingCode')}
                  <Spinner />
                </>
              ) : (
                t('resetPassword.emailSubmit')
              )}
            </Button>

            {errorMessage && (
              <p className="text-sm text-destructive" role="alert">
                {errorMessage}
              </p>
            )}

            <p className="text-center text-sm text-muted-foreground">
              {t('form.haveSetupCode')}{' '}
              <Link
                to="/set-password"
                className="font-medium text-teal transition-colors hover:text-ink"
              >
                {t('form.setPasswordLink')}
              </Link>
            </p>
          </form>
        )}

        {step === 'verify' && (
          <form
            className="mt-7 space-y-4"
            onSubmit={verifyForm.handleSubmit(handleVerifyCode)}
          >
            <FieldGroup>
              {isEditingEmail ? (
                <Controller
                  name="email"
                  control={verifyForm.control}
                  render={({ field, fieldState }) => (
                    <Field data-invalid={fieldState.invalid}>
                      <FieldLabel htmlFor="verify-email">
                        {t('form.email')}
                      </FieldLabel>
                      <Input
                        {...field}
                        id="verify-email"
                        type="email"
                        autoFocus
                        autoComplete="email"
                        placeholder={t('form.emailPlaceholder')}
                        className="h-11 text-base"
                        aria-invalid={fieldState.invalid}
                        onChange={(e) => {
                          field.onChange(e)
                          setEmail(e.target.value)
                        }}
                      />
                      {fieldState.invalid && (
                        <FieldError errors={[fieldState.error]} />
                      )}
                    </Field>
                  )}
                />
              ) : (
                <div className="flex items-center justify-between rounded-xl border border-input bg-white/60 px-3.5 py-2.5 text-sm">
                  <span className="truncate font-medium text-ink" dir="ltr">
                    {email}
                  </span>
                  <button
                    type="button"
                    onClick={() => {
                      setErrorMessage(null)
                      setInfoMessage(null)
                      if (mode === 'reset') {
                        setStep('email')
                      } else {
                        setIsEditingEmail(true)
                      }
                    }}
                    className="shrink-0 font-medium text-teal transition-colors hover:text-ink"
                  >
                    {t('form.change')}
                  </button>
                </div>
              )}

              <Controller
                name="code"
                control={verifyForm.control}
                render={({ field, fieldState }) => (
                  <Field data-invalid={fieldState.invalid}>
                    <FieldLabel htmlFor="verify-code">
                      {t('form.code')}
                    </FieldLabel>
                    <div className="flex justify-center pt-1" dir="ltr">
                      <InputOTP
                        id="verify-code"
                        maxLength={6}
                        pattern={REGEXP_ONLY_DIGITS}
                        inputMode="numeric"
                        autoComplete="one-time-code"
                        autoFocus={!isEditingEmail}
                        value={field.value}
                        onChange={field.onChange}
                        onComplete={() => {
                          if (!verifyResetCode.isPending) {
                            verifyForm.handleSubmit(handleVerifyCode)()
                          }
                        }}
                        disabled={verifyResetCode.isPending}
                        aria-invalid={fieldState.invalid}
                      >
                        <InputOTPGroup>
                          <InputOTPSlot index={0} />
                          <InputOTPSlot index={1} />
                          <InputOTPSlot index={2} />
                        </InputOTPGroup>
                        <InputOTPSeparator />
                        <InputOTPGroup>
                          <InputOTPSlot index={3} />
                          <InputOTPSlot index={4} />
                          <InputOTPSlot index={5} />
                        </InputOTPGroup>
                      </InputOTP>
                    </div>
                    {fieldState.invalid && (
                      <FieldError
                        className="text-center"
                        errors={[fieldState.error]}
                      />
                    )}
                  </Field>
                )}
              />
            </FieldGroup>

            <Button
              type="submit"
              className="h-12 w-full text-base"
              disabled={verifyResetCode.isPending}
            >
              {verifyResetCode.isPending ? (
                <>
                  {t(`${ns}.verifying`)}
                  <Spinner />
                </>
              ) : (
                t(`${ns}.verifySubmit`)
              )}
            </Button>

            {errorMessage && (
              <p className="text-sm text-destructive" role="alert">
                {errorMessage}
              </p>
            )}

            <div className="text-center">
              <button
                type="button"
                disabled={forgotPassword.isPending || cooldownRemaining > 0}
                onClick={handleResendCode}
                className="text-sm font-medium text-teal transition-colors hover:text-ink disabled:opacity-50"
              >
                {cooldownRemaining > 0
                  ? t('form.resendCooldown', { seconds: cooldownRemaining })
                  : mode === 'set'
                    ? t('setPassword.expiredResend')
                    : t('resetPassword.resendCode')}
              </button>
            </div>
          </form>
        )}

        {step === 'password' && (
          <form
            className="mt-7 space-y-4"
            onSubmit={passwordForm.handleSubmit(handleSetNewPassword)}
          >
            <FieldGroup>
              <Controller
                name="newPassword"
                control={passwordForm.control}
                render={({ field, fieldState }) => (
                  <Field data-invalid={fieldState.invalid}>
                    <FieldLabel htmlFor="new-password">
                      {t('form.newPassword')}
                    </FieldLabel>
                    <div className="relative">
                      <Input
                        {...field}
                        id="new-password"
                        type={showNewPassword ? 'text' : 'password'}
                        autoComplete="new-password"
                        placeholder={t('form.passwordPlaceholder')}
                        className="h-11 pe-11 text-base"
                        aria-invalid={fieldState.invalid}
                      />
                      <button
                        type="button"
                        onClick={() => setShowNewPassword((v) => !v)}
                        className="absolute top-1/2 end-3 -translate-y-1/2 rounded-md p-1 text-muted-foreground transition-colors hover:text-ink focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none"
                        aria-label={
                          showNewPassword
                            ? t('form.hidePassword')
                            : t('form.showPassword')
                        }
                      >
                        {showNewPassword ? (
                          <EyeOff className="size-4" />
                        ) : (
                          <Eye className="size-4" />
                        )}
                      </button>
                    </div>
                    <PasswordPolicyChecklist
                      password={field.value}
                      policy={publicConfig?.security}
                    />
                    {fieldState.invalid && (
                      <FieldError errors={[fieldState.error]} />
                    )}
                  </Field>
                )}
              />

              <Controller
                name="confirmPassword"
                control={passwordForm.control}
                render={({ field, fieldState }) => (
                  <Field data-invalid={fieldState.invalid}>
                    <FieldLabel htmlFor="confirm-password">
                      {t('form.confirmPassword')}
                    </FieldLabel>
                    <div className="relative">
                      <Input
                        {...field}
                        id="confirm-password"
                        type={showConfirmPassword ? 'text' : 'password'}
                        autoComplete="new-password"
                        placeholder={t('form.passwordPlaceholder')}
                        className="h-11 pe-11 text-base"
                        aria-invalid={fieldState.invalid}
                      />
                      <button
                        type="button"
                        onClick={() => setShowConfirmPassword((v) => !v)}
                        className="absolute top-1/2 end-3 -translate-y-1/2 rounded-md p-1 text-muted-foreground transition-colors hover:text-ink focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none"
                        aria-label={
                          showConfirmPassword
                            ? t('form.hidePassword')
                            : t('form.showPassword')
                        }
                      >
                        {showConfirmPassword ? (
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

            <Button
              type="submit"
              className="h-12 w-full text-base"
              disabled={resetPassword.isPending}
            >
              {resetPassword.isPending ? (
                <>
                  {mode === 'set'
                    ? t('setPassword.savingPassword')
                    : t('resetPassword.resettingPassword')}
                  <Spinner />
                </>
              ) : (
                t(`${ns}.passwordSubmit`)
              )}
            </Button>

            {errorMessage && (
              <p className="text-sm text-destructive" role="alert">
                {errorMessage}
              </p>
            )}
          </form>
        )}

        <div className="mt-7 flex justify-center">
          <Link
            to="/login"
            className="inline-flex items-center gap-1.5 text-sm font-medium text-muted-foreground transition-colors hover:text-ink"
          >
            <ArrowLeft className="size-4 rtl:rotate-180" />
            {t('form.backToLogin')}
          </Link>
        </div>
      </div>
    </main>
  )
}
