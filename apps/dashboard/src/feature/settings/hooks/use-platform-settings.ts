import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { platformSettingsApi } from '../api/platform-settings-api'
import type {
  EmailDeliveryLogsQueryParams,
  ResetPlatformSettingSectionPayload,
  UpdatePlatformSettingSectionPayload,
} from '../types/platform-settings.types'

export const platformSettingsKeys = {
  all: ['platform-settings'] as const,
  overview: (lang: string) =>
    [...platformSettingsKeys.all, 'overview', lang] as const,
  section: (sectionKey: string, lang: string) =>
    [...platformSettingsKeys.all, 'section', sectionKey, lang] as const,
  authenticationStatus: () =>
    [...platformSettingsKeys.all, 'authentication-status'] as const,
  notificationsStatus: () =>
    [...platformSettingsKeys.all, 'notifications-status'] as const,
  announcements: (status?: string) =>
    [...platformSettingsKeys.all, 'announcements', status ?? 'all'] as const,
  announcementDetail: (id: string) =>
    [...platformSettingsKeys.all, 'announcement', id] as const,
  legalDocuments: () =>
    [...platformSettingsKeys.all, 'legal-documents'] as const,
  legalDocumentDetail: (category: string) =>
    [...platformSettingsKeys.all, 'legal-document', category] as const,
  legalDocumentHistory: (category: string) =>
    [...platformSettingsKeys.all, 'legal-history', category] as const,
  systemHealth: () =>
    [...platformSettingsKeys.all, 'system-health'] as const,
  mobileApp: (platform: string) =>
    [...platformSettingsKeys.all, 'mobile-app', platform] as const,
  emailStatus: () => [...platformSettingsKeys.all, 'email-status'] as const,
  emailTemplates: (lang: string) =>
    [...platformSettingsKeys.all, 'email-templates', lang] as const,
  emailTemplateDetail: (templateKey: string, lang: string) =>
    [...platformSettingsKeys.all, 'email-template', templateKey, lang] as const,
  emailTemplateHistory: (templateKey: string) =>
    [...platformSettingsKeys.all, 'email-template-history', templateKey] as const,
  emailDeliveryLogs: (params: EmailDeliveryLogsQueryParams) =>
    [...platformSettingsKeys.all, 'email-delivery-logs', params] as const,
  publicConfig: () => ['public-platform-config'] as const,
}

export function usePublicPlatformConfig() {
  return useQuery({
    queryKey: platformSettingsKeys.publicConfig(),
    queryFn: () => platformSettingsApi.getPublicConfig(),
    staleTime: 5 * 60 * 1000,
    retry: 1,
  })
}

export function usePlatformSettingsOverview(enabled = true) {
  const { i18n } = useTranslation()
  const lang = i18n.language

  return useQuery({
    queryKey: platformSettingsKeys.overview(lang),
    queryFn: () => platformSettingsApi.getOverview(),
    enabled,
  })
}

export function usePlatformSettingSection(
  sectionKey: string,
  enabled = true,
) {
  const { i18n } = useTranslation()
  const lang = i18n.language

  return useQuery({
    queryKey: platformSettingsKeys.section(sectionKey, lang),
    queryFn: () => platformSettingsApi.getSection(sectionKey),
    enabled: enabled && Boolean(sectionKey),
  })
}

export function useAuthenticationSettingsStatus(enabled = true) {
  return useQuery({
    queryKey: platformSettingsKeys.authenticationStatus(),
    queryFn: () => platformSettingsApi.getAuthenticationStatus(),
    enabled,
  })
}

export function useNotificationSettingsStatus(enabled = true) {
  return useQuery({
    queryKey: platformSettingsKeys.notificationsStatus(),
    queryFn: () => platformSettingsApi.getNotificationsStatus(),
    enabled,
  })
}

export function usePlatformAnnouncements(enabled = true) {
  return useQuery({
    queryKey: platformSettingsKeys.announcements(),
    queryFn: () => platformSettingsApi.getAnnouncements({ pageNumber: 1, pageSize: 20 }),
    enabled,
  })
}

export function usePlatformAnnouncementDetail(id: string | null) {
  return useQuery({
    queryKey: platformSettingsKeys.announcementDetail(id ?? ''),
    queryFn: () => platformSettingsApi.getAnnouncementById(id!),
    enabled: Boolean(id),
  })
}

export function useLegalDocuments(enabled = true) {
  return useQuery({
    queryKey: platformSettingsKeys.legalDocuments(),
    queryFn: () => platformSettingsApi.getLegalDocuments(),
    enabled,
  })
}

export function useLegalDocumentDetail(category: string | null) {
  return useQuery({
    queryKey: platformSettingsKeys.legalDocumentDetail(category ?? ''),
    queryFn: () => platformSettingsApi.getLegalDocumentDetail(category as never),
    enabled: Boolean(category),
  })
}

export function useLegalDocumentHistory(category: string | null, enabled = true) {
  return useQuery({
    queryKey: platformSettingsKeys.legalDocumentHistory(category ?? ''),
    queryFn: () => platformSettingsApi.getLegalDocumentHistory(category as never),
    enabled: Boolean(category) && enabled,
  })
}

export function useSystemHealth(enabled = true) {
  return useQuery({
    queryKey: platformSettingsKeys.systemHealth(),
    queryFn: () => platformSettingsApi.getSystemHealth(),
    enabled,
  })
}

export function useMobileAppOverview(platform: 'Android' | 'Ios', enabled = true) {
  return useQuery({
    queryKey: platformSettingsKeys.mobileApp(platform),
    queryFn: () => platformSettingsApi.getMobileAppOverview(platform),
    enabled,
  })
}

export function useUpdatePlatformSettingSection(sectionKey: string) {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: (payload: UpdatePlatformSettingSectionPayload) =>
      platformSettingsApi.updateSection(sectionKey, payload),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: platformSettingsKeys.all,
      })
      void queryClient.invalidateQueries({
        queryKey: platformSettingsKeys.publicConfig(),
      })
      if (sectionKey === 'localization') {
        void queryClient.invalidateQueries({
          queryKey: ['reports'],
        })
      }
    },
  })
}

export function useEmailServiceStatus(enabled = true) {
  return useQuery({
    queryKey: platformSettingsKeys.emailStatus(),
    queryFn: () => platformSettingsApi.getEmailStatus(),
    enabled,
  })
}

export function useTestEmailConnection() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: () => platformSettingsApi.testEmailConnection(),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: platformSettingsKeys.emailStatus(),
      })
    },
  })
}

export function useEmailTemplatesCatalog(enabled = true) {
  const { i18n } = useTranslation()
  return useQuery({
    queryKey: platformSettingsKeys.emailTemplates(i18n.language),
    queryFn: () => platformSettingsApi.getEmailTemplatesCatalog(),
    enabled,
  })
}

export function useEmailTemplateDetail(templateKey: string | null) {
  const { i18n } = useTranslation()
  return useQuery({
    queryKey: platformSettingsKeys.emailTemplateDetail(
      templateKey ?? '',
      i18n.language,
    ),
    queryFn: () => platformSettingsApi.getEmailTemplateDetail(templateKey!),
    enabled: Boolean(templateKey),
  })
}

export function useSaveEmailTemplateDraft(templateKey: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (payload: {
      subjectEn?: string | null
      htmlEn?: string | null
      visualBlocksEnJson?: string | null
      subjectAr?: string | null
      htmlAr?: string | null
      visualBlocksArJson?: string | null
      expectedConcurrencyStamp?: string | null
    }) => platformSettingsApi.saveEmailTemplateDraft(templateKey, payload),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: platformSettingsKeys.all,
      })
    },
  })
}

export function usePublishEmailTemplate(templateKey: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (payload: {
      expectedDraftConcurrencyStamp: string
      publicationNote?: string | null
    }) => platformSettingsApi.publishEmailTemplate(templateKey, payload),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: platformSettingsKeys.all,
      })
    },
  })
}

export function useEmailTemplateHistory(
  templateKey: string | null,
  enabled = true,
) {
  return useQuery({
    queryKey: platformSettingsKeys.emailTemplateHistory(templateKey ?? ''),
    queryFn: () => platformSettingsApi.getEmailTemplateHistory(templateKey!),
    enabled: enabled && Boolean(templateKey),
  })
}

export function useRestoreEmailTemplateVersion(templateKey: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (payload: {
      versionId: string
      expectedDraftConcurrencyStamp?: string | null
    }) =>
      platformSettingsApi.restoreEmailTemplateVersion(
        templateKey,
        payload.versionId,
        payload.expectedDraftConcurrencyStamp,
      ),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: platformSettingsKeys.all,
      })
    },
  })
}

export function useRestoreEmailTemplateDefaultToDraft(templateKey: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (expectedDraftConcurrencyStamp?: string | null) =>
      platformSettingsApi.restoreEmailTemplateDefaultToDraft(
        templateKey,
        expectedDraftConcurrencyStamp,
      ),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: platformSettingsKeys.all,
      })
    },
  })
}

export function useActivateEmailTemplateBundledDefault(templateKey: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (payload: {
      expectedTemplateConcurrencyStamp?: string | null
      reason?: string | null
    }) =>
      platformSettingsApi.activateEmailTemplateBundledDefault(
        templateKey,
        payload,
      ),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: platformSettingsKeys.all,
      })
    },
  })
}

export function useSendTestEmail(templateKey: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (payload: {
      recipientEmail: string
      language: string
      sourceMode: string
      draftSubject?: string | null
      draftHtml?: string | null
    }) => platformSettingsApi.sendTestEmail(templateKey, payload),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: platformSettingsKeys.emailStatus(),
      })
    },
  })
}

export function useEmailDeliveryLogs(
  params: EmailDeliveryLogsQueryParams,
  enabled = true,
) {
  return useQuery({
    queryKey: platformSettingsKeys.emailDeliveryLogs(params),
    queryFn: () => platformSettingsApi.getEmailDeliveryLogs(params),
    enabled,
  })
}

export function useResetPlatformSettingSection(sectionKey: string) {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: (payload: ResetPlatformSettingSectionPayload) =>
      platformSettingsApi.resetSection(sectionKey, payload),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: platformSettingsKeys.all,
      })
      void queryClient.invalidateQueries({
        queryKey: platformSettingsKeys.publicConfig(),
      })
      if (sectionKey === 'localization') {
        void queryClient.invalidateQueries({
          queryKey: ['reports'],
        })
      }
    },
  })
}
