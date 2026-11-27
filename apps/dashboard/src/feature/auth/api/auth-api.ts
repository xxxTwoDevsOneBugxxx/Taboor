import { apiClient } from '#/lib/client'
import type { ApiResponse } from '#/types/api'
import type {
  ForgotPasswordRequest,
  LoginRequest,
  LoginResponse,
  ResetPasswordRequest,
  VerifyResetCodeRequest,
} from '../auth-types'

export const authApi = {
  login: async (credentials: LoginRequest): Promise<LoginResponse> => {
    const response = await apiClient.post<ApiResponse<LoginResponse>>(
      '/Auth/login',
      credentials,
      { skipAuthRefresh: true },
    )

    return response.data.data
  },

  logout: async (): Promise<void> => {
    await apiClient.post('/Auth/logout')
  },

  forgotPassword: async (payload: ForgotPasswordRequest): Promise<void> => {
    await apiClient.post('/Auth/forgot-password', payload, {
      skipAuthRefresh: true,
    })
  },

  verifyResetCode: async (payload: VerifyResetCodeRequest): Promise<void> => {
    await apiClient.post('/Auth/verify-reset-code', payload, {
      skipAuthRefresh: true,
    })
  },

  resetPassword: async (payload: ResetPasswordRequest): Promise<void> => {
    await apiClient.post('/Auth/reset-password', payload, {
      skipAuthRefresh: true,
    })
  },
}
