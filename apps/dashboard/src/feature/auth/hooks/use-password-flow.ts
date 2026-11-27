import { useMutation } from '@tanstack/react-query'
import { authApi } from '../api/auth-api'
import type {
  ForgotPasswordRequest,
  ResetPasswordRequest,
  VerifyResetCodeRequest,
} from '../auth-types'

export function useForgotPassword() {
  return useMutation({
    mutationFn: (payload: ForgotPasswordRequest) =>
      authApi.forgotPassword(payload),
  })
}

export function useVerifyResetCode() {
  return useMutation({
    mutationFn: (payload: VerifyResetCodeRequest) =>
      authApi.verifyResetCode(payload),
  })
}

export function useResetPassword() {
  return useMutation({
    mutationFn: (payload: ResetPasswordRequest) =>
      authApi.resetPassword(payload),
  })
}
