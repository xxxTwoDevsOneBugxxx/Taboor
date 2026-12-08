import * as React from 'react'
import { createFileRoute, useNavigate } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import { AlertCircleIcon, CheckCircle2Icon } from 'lucide-react'
import BrandPanel from '#/feature/auth/Components/BrandPanel'
import { Button } from '#/components/ui/button'
import { Spinner } from '#/components/ui/spinner'
import { usersApi } from '#/feature/users/api/users-api'

interface VerifyEmailChangeSearch {
  token?: string
}

export const Route = createFileRoute('/verify-email-change')({
  validateSearch: (
    search: Record<string, unknown>,
  ): VerifyEmailChangeSearch => ({
    token:
      typeof search.token === 'string' && search.token.trim()
        ? search.token.trim()
        : undefined,
  }),
  component: VerifyEmailChangePage,
})

function VerifyEmailChangePage() {
  const { token } = Route.useSearch()
  const { t, i18n } = useTranslation('users')
  const navigate = useNavigate()
  const isRtl = i18n.dir() === 'rtl'

  const [status, setStatus] = React.useState<
    'idle' | 'loading' | 'success' | 'error'
  >(token ? 'loading' : 'error')
  const [errorMessage, setErrorMessage] = React.useState<string | null>(
    token ? null : t('publicEmailChange.missingTokenDescription'),
  )
  const invokedRef = React.useRef(false)

  React.useEffect(() => {
    if (!token || invokedRef.current) return
    invokedRef.current = true
    setStatus('loading')

    usersApi
      .verifyEmailChange(token)
      .then(() => {
        setStatus('success')
      })
      .catch((err: Error) => {
        setErrorMessage(
          err.message || t('publicEmailChange.invalidDescription'),
        )
        setStatus('error')
      })
  }, [token, t])

  return (
    <div dir={isRtl ? 'rtl' : 'ltr'} className="flex h-dvh overflow-hidden">
      <BrandPanel />

      <div className="flex flex-1 items-center justify-center overflow-y-auto bg-background p-6 sm:p-10">
        <div className="w-full max-w-md">
          {status === 'loading' ? (
            <div className="flex flex-col items-center justify-center gap-3 rounded-xl border bg-card p-10 text-center shadow-sm">
              <Spinner className="size-7 text-primary" />
              <p className="text-sm text-muted-foreground">
                {t('publicEmailChange.verifying')}
              </p>
            </div>
          ) : status === 'success' ? (
            <div className="space-y-4 rounded-xl border bg-card p-6 text-center shadow-sm">
              <div className="mx-auto flex size-12 items-center justify-center rounded-full bg-emerald-500/15 text-emerald-600 dark:text-emerald-400">
                <CheckCircle2Icon className="size-6" />
              </div>
              <div className="space-y-1.5">
                <h1 className="text-xl font-semibold">
                  {t('publicEmailChange.successTitle')}
                </h1>
                <p className="text-sm text-muted-foreground">
                  {t('publicEmailChange.successDescription')}
                </p>
              </div>
              <Button
                className="w-full"
                onClick={() => navigate({ to: '/login' })}
              >
                {t('publicEmailChange.goToLogin')}
              </Button>
            </div>
          ) : (
            <div className="space-y-4 rounded-xl border bg-card p-6 text-center shadow-sm">
              <div className="mx-auto flex size-12 items-center justify-center rounded-full bg-destructive/10 text-destructive">
                <AlertCircleIcon className="size-6" />
              </div>
              <div className="space-y-1.5">
                <h1 className="text-xl font-semibold">
                  {t('publicEmailChange.invalidTitle')}
                </h1>
                <p className="text-sm text-muted-foreground">
                  {errorMessage || t('publicEmailChange.invalidDescription')}
                </p>
              </div>
              <Button
                className="w-full"
                onClick={() => navigate({ to: '/login' })}
              >
                {t('publicEmailChange.backToLogin')}
              </Button>
            </div>
          )}
        </div>
      </div>
    </div>
  )
}
