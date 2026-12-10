import {
  keepPreviousData,
  useMutation,
  useQuery,
  useQueryClient,
} from '@tanstack/react-query'
import type { AxiosError } from 'axios'
import i18next from 'i18next'
import { useTranslation } from 'react-i18next'
import { toast } from '@/components/ui/toast'
import { tenantsApi } from '../api/tenants-api'
import type {
  AddOrInviteTenantMemberPayload,
  AssignTenantSubscriptionPayload,
  CancelTenantSubscriptionPayload,
  ChangeTenantPlanPayload,
  CreateTenantPayload,
  RenewTenantSubscriptionPayload,
  TransferTenantOwnershipPayload,
  UpdateTenantMemberPayload,
  UpdateTenantPayload,
} from '../api/tenants-api'
import type { TenantsQueryParams } from '../types/tenant-types'

export function extractTenantErrorMessage(
  error: unknown,
  fallback?: string,
): string {
  const err = error as
    | AxiosError<{
        message?: string
        errors?: string[] | Record<string, string[]>
      }>
    | undefined
  const errs = err?.response?.data.errors
  if (Array.isArray(errs) && errs.length > 0) return errs[0]
  if (errs && !Array.isArray(errs)) {
    const first = Object.values(errs).flat()[0]
    if (first) return first
  }
  return (
    err?.response?.data.message ??
    fallback ??
    i18next.t('tenants:states.requestFailed')
  )
}

export const tenantKeys = {
  all: ['tenants'] as const,
  lists: () => [...tenantKeys.all, 'list'] as const,
  list: (params: TenantsQueryParams) => [...tenantKeys.lists(), params] as const,
  summary: () => [...tenantKeys.all, 'summary'] as const,
  details: () => [...tenantKeys.all, 'detail'] as const,
  detail: (id: string) => [...tenantKeys.details(), id] as const,
  usage: (id: string) => [...tenantKeys.all, 'usage', id] as const,
  members: (id: string) => [...tenantKeys.all, 'members', id] as const,
  activity: (id: string, pageNumber: number) =>
    [...tenantKeys.all, 'activity', id, pageNumber] as const,
  deleteEligibility: (id: string) =>
    [...tenantKeys.all, 'delete-eligibility', id] as const,
}

export function useTenants(params: TenantsQueryParams, enabled = true) {
  return useQuery({
    queryKey: tenantKeys.list(params),
    queryFn: () => tenantsApi.getTenants(params),
    placeholderData: keepPreviousData,
    staleTime: 30_000,
    enabled,
  })
}

export function useTenantSummary(enabled = true) {
  return useQuery({
    queryKey: tenantKeys.summary(),
    queryFn: () => tenantsApi.getTenantSummary(),
    staleTime: 30_000,
    enabled,
  })
}

export function useTenant(id: string | null, enabled = true) {
  return useQuery({
    queryKey: tenantKeys.detail(id ?? ''),
    queryFn: () => tenantsApi.getTenantById(id!),
    enabled: enabled && Boolean(id),
    staleTime: 30_000,
  })
}

export function useTenantMembers(id: string | null, enabled = true) {
  return useQuery({
    queryKey: tenantKeys.members(id ?? ''),
    queryFn: () => tenantsApi.getTenantMembers(id!),
    enabled: enabled && Boolean(id),
  })
}

export function useTenantActivity(
  id: string | null,
  pageNumber = 1,
  enabled = true,
) {
  return useQuery({
    queryKey: tenantKeys.activity(id ?? '', pageNumber),
    queryFn: () => tenantsApi.getTenantActivity(id!, pageNumber, 15),
    enabled: enabled && Boolean(id),
    placeholderData: keepPreviousData,
  })
}

export function useTenantPermanentDeleteEligibility(
  id: string | null,
  enabled = true,
) {
  return useQuery({
    queryKey: tenantKeys.deleteEligibility(id ?? ''),
    queryFn: () => tenantsApi.getPermanentDeleteEligibility(id!),
    enabled: enabled && Boolean(id),
  })
}

export function useUploadTenantLogo() {
  const { t } = useTranslation('tenants')
  return useMutation({
    mutationFn: (file: File) => tenantsApi.uploadLogo(file),
    onSuccess: () => {
      toast.add({ title: t('toasts.logoUploaded'), type: 'success' })
    },
    onError: (error) => {
      toast.add({ title: extractTenantErrorMessage(error), type: 'error' })
    },
  })
}

export function useCreateTenant() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('tenants')

  return useMutation({
    mutationFn: (payload: CreateTenantPayload) => tenantsApi.createTenant(payload),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: tenantKeys.all })
      void queryClient.invalidateQueries({ queryKey: ['users'] })
      toast.add({ title: t('toasts.created'), type: 'success' })
    },
    onError: (error) => {
      toast.add({ title: extractTenantErrorMessage(error), type: 'error' })
    },
  })
}

export function useUpdateTenant(id: string) {
  const queryClient = useQueryClient()
  const { t } = useTranslation('tenants')

  return useMutation({
    mutationFn: (payload: UpdateTenantPayload) => tenantsApi.updateTenant(id, payload),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: tenantKeys.all })
      toast.add({ title: t('toasts.updated'), type: 'success' })
    },
    onError: (error) => {
      toast.add({ title: extractTenantErrorMessage(error), type: 'error' })
    },
  })
}

export function useActivateTenant() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('tenants')

  return useMutation({
    mutationFn: (id: string) => tenantsApi.activateTenant(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: tenantKeys.all })
      toast.add({ title: t('toasts.activated'), type: 'success' })
    },
    onError: (error) => {
      toast.add({ title: extractTenantErrorMessage(error), type: 'error' })
    },
  })
}

export function useSuspendTenant() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('tenants')

  return useMutation({
    mutationFn: ({ id, reason }: { id: string; reason: string }) =>
      tenantsApi.suspendTenant(id, reason),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: tenantKeys.all })
      toast.add({ title: t('toasts.suspended'), type: 'success' })
    },
    onError: (error) => {
      toast.add({ title: extractTenantErrorMessage(error), type: 'error' })
    },
  })
}

export function useSoftDeleteTenant() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('tenants')

  return useMutation({
    mutationFn: ({ id, reason }: { id: string; reason?: string }) =>
      tenantsApi.softDeleteTenant(id, reason),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: tenantKeys.all })
      toast.add({ title: t('toasts.softDeleted'), type: 'success' })
    },
    onError: (error) => {
      toast.add({ title: extractTenantErrorMessage(error), type: 'error' })
    },
  })
}

export function useRestoreTenant() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('tenants')

  return useMutation({
    mutationFn: (id: string) => tenantsApi.restoreTenant(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: tenantKeys.all })
      toast.add({ title: t('toasts.restored'), type: 'success' })
    },
    onError: (error) => {
      toast.add({ title: extractTenantErrorMessage(error), type: 'error' })
    },
  })
}

export function usePermanentDeleteTenant() {
  const queryClient = useQueryClient()
  const { t } = useTranslation('tenants')

  return useMutation({
    mutationFn: ({
      id,
      confirmationText,
    }: {
      id: string
      confirmationText: string
    }) => tenantsApi.permanentDeleteTenant(id, confirmationText),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: tenantKeys.all })
      toast.add({ title: t('toasts.permanentlyDeleted'), type: 'success' })
    },
    onError: (error) => {
      toast.add({ title: extractTenantErrorMessage(error), type: 'error' })
    },
  })
}

export function useAddOrInviteTenantMember(tenantId: string) {
  const queryClient = useQueryClient()
  const { t } = useTranslation('tenants')

  return useMutation({
    mutationFn: (payload: AddOrInviteTenantMemberPayload) =>
      tenantsApi.addOrInviteMember(tenantId, payload),
    onSuccess: (member) => {
      void queryClient.invalidateQueries({ queryKey: tenantKeys.all })
      void queryClient.invalidateQueries({ queryKey: ['users'] })
      toast.add({
        title: member.hasPendingInvitation
          ? t('toasts.memberInvited')
          : t('toasts.memberAdded'),
        type: 'success',
      })
    },
    onError: (error) => {
      toast.add({ title: extractTenantErrorMessage(error), type: 'error' })
    },
  })
}

export function useUpdateTenantMember(tenantId: string) {
  const queryClient = useQueryClient()
  const { t } = useTranslation('tenants')

  return useMutation({
    mutationFn: ({
      memberId,
      payload,
    }: {
      memberId: string
      payload: UpdateTenantMemberPayload
    }) => tenantsApi.updateMember(tenantId, memberId, payload),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: tenantKeys.all })
      toast.add({ title: t('toasts.memberUpdated'), type: 'success' })
    },
    onError: (error) => {
      toast.add({ title: extractTenantErrorMessage(error), type: 'error' })
    },
  })
}

export function useSetTenantMemberStatus(tenantId: string) {
  const queryClient = useQueryClient()
  const { t } = useTranslation('tenants')

  return useMutation({
    mutationFn: ({ memberId, isActive }: { memberId: string; isActive: boolean }) =>
      isActive
        ? tenantsApi.activateMember(tenantId, memberId)
        : tenantsApi.deactivateMember(tenantId, memberId),
    onSuccess: (_, variables) => {
      void queryClient.invalidateQueries({ queryKey: tenantKeys.all })
      toast.add({
        title: variables.isActive
          ? t('toasts.memberActivated')
          : t('toasts.memberDeactivated'),
        type: 'success',
      })
    },
    onError: (error) => {
      toast.add({ title: extractTenantErrorMessage(error), type: 'error' })
    },
  })
}

export function useRemoveTenantMember(tenantId: string) {
  const queryClient = useQueryClient()
  const { t } = useTranslation('tenants')

  return useMutation({
    mutationFn: (memberId: string) => tenantsApi.removeMember(tenantId, memberId),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: tenantKeys.all })
      void queryClient.invalidateQueries({ queryKey: ['users'] })
      toast.add({ title: t('toasts.memberRemoved'), type: 'success' })
    },
    onError: (error) => {
      toast.add({ title: extractTenantErrorMessage(error), type: 'error' })
    },
  })
}

export function useTransferTenantOwnership(tenantId: string) {
  const queryClient = useQueryClient()
  const { t } = useTranslation('tenants')

  return useMutation({
    mutationFn: (payload: TransferTenantOwnershipPayload) =>
      tenantsApi.transferOwnership(tenantId, payload),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: tenantKeys.all })
      toast.add({ title: t('toasts.ownershipTransferred'), type: 'success' })
    },
    onError: (error) => {
      toast.add({ title: extractTenantErrorMessage(error), type: 'error' })
    },
  })
}

export function useAssignTenantSubscription(tenantId: string) {
  const queryClient = useQueryClient()
  const { t } = useTranslation('tenants')

  return useMutation({
    mutationFn: (payload: AssignTenantSubscriptionPayload) =>
      tenantsApi.assignSubscription(tenantId, payload),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: tenantKeys.all })
      void queryClient.invalidateQueries({ queryKey: ['subscriptions'] })
      void queryClient.invalidateQueries({ queryKey: ['plans'] })
      void queryClient.invalidateQueries({ queryKey: ['history'] })
      toast.add({ title: t('toasts.subscriptionAssigned'), type: 'success' })
    },
    onError: (error) => {
      toast.add({ title: extractTenantErrorMessage(error), type: 'error' })
    },
  })
}

export function useChangeTenantPlan(tenantId: string) {
  const queryClient = useQueryClient()
  const { t } = useTranslation('tenants')

  return useMutation({
    mutationFn: (payload: ChangeTenantPlanPayload) =>
      tenantsApi.changePlan(tenantId, payload),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: tenantKeys.all })
      void queryClient.invalidateQueries({ queryKey: ['subscriptions'] })
      void queryClient.invalidateQueries({ queryKey: ['plans'] })
      void queryClient.invalidateQueries({ queryKey: ['history'] })
      toast.add({ title: t('toasts.planChanged'), type: 'success' })
    },
    onError: (error) => {
      toast.add({ title: extractTenantErrorMessage(error), type: 'error' })
    },
  })
}

export function useRenewTenantSubscription(tenantId: string) {
  const queryClient = useQueryClient()
  const { t } = useTranslation('tenants')

  return useMutation({
    mutationFn: (payload: RenewTenantSubscriptionPayload) =>
      tenantsApi.renewSubscription(tenantId, payload),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: tenantKeys.all })
      void queryClient.invalidateQueries({ queryKey: ['subscriptions'] })
      void queryClient.invalidateQueries({ queryKey: ['plans'] })
      void queryClient.invalidateQueries({ queryKey: ['history'] })
      toast.add({ title: t('toasts.renewed'), type: 'success' })
    },
    onError: (error) => {
      toast.add({ title: extractTenantErrorMessage(error), type: 'error' })
    },
  })
}

export function useCancelTenantSubscription(tenantId: string) {
  const queryClient = useQueryClient()
  const { t } = useTranslation('tenants')

  return useMutation({
    mutationFn: (payload: CancelTenantSubscriptionPayload) =>
      tenantsApi.cancelSubscription(tenantId, payload),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: tenantKeys.all })
      void queryClient.invalidateQueries({ queryKey: ['subscriptions'] })
      void queryClient.invalidateQueries({ queryKey: ['plans'] })
      void queryClient.invalidateQueries({ queryKey: ['history'] })
      toast.add({ title: t('toasts.cancelled'), type: 'success' })
    },
    onError: (error) => {
      toast.add({ title: extractTenantErrorMessage(error), type: 'error' })
    },
  })
}
