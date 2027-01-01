import { apiClient } from '#/lib/client'
import type { ApiResponse } from '#/types/api'
import type {
  AnnouncementAudienceEstimate,
  AnnouncementDetail,
  AnnouncementsPage,
  AnnouncementStatus,
  AuthenticationSettingsStatus,
  LegalDocumentCategory,
  LegalDocumentDetail,
  LegalDocumentSummary,
  LegalDocumentVersion,
  LegalRevisionType,
  BrandingAssetKind,
  EmailConnectionTestResult,
  EmailDeliveryLogItem,
  EmailDeliveryLogsPage,
  EmailDeliveryLogsQueryParams,
  EmailServiceStatus,
  EmailTemplateCatalogItem,
  EmailTemplateDetail,
  EmailTemplatePreview,
  EmailTemplateVersionDetail,
  EmailTemplateVersionSummary,
  MobileAppPlatformOverview,
  MobileAppReleasePolicy,
  MobilePlatform,
  MobileUpdatePolicyType,
  NotificationSettingsStatus,
  PlatformSettingSectionDetail,
  PlatformSettingsOverview,
  PublicPlatformConfig,
  ResetPlatformSettingSectionPayload,
  StagedBrandingAssetResult,
  SystemHealthSnapshot,
  UpdatePlatformSettingSectionPayload,
} from '../types/platform-settings.types'

export const platformSettingsApi = {
  getOverview: async (): Promise<PlatformSettingsOverview> => {
    const response = await apiClient.get<ApiResponse<PlatformSettingsOverview>>(
      '/platform/settings',
    )
    return response.data.data
  },

  getSection: async (
    sectionKey: string,
  ): Promise<PlatformSettingSectionDetail> => {
    const response = await apiClient.get<
      ApiResponse<PlatformSettingSectionDetail>
    >(`/platform/settings/sections/${encodeURIComponent(sectionKey)}`)
    return response.data.data
  },

  updateSection: async (
    sectionKey: string,
    payload: UpdatePlatformSettingSectionPayload,
  ): Promise<PlatformSettingSectionDetail> => {
    const response = await apiClient.put<
      ApiResponse<PlatformSettingSectionDetail>
    >(`/platform/settings/sections/${encodeURIComponent(sectionKey)}`, payload)
    return response.data.data
  },

  resetSection: async (
    sectionKey: string,
    payload: ResetPlatformSettingSectionPayload,
  ): Promise<PlatformSettingSectionDetail> => {
    const response = await apiClient.post<
      ApiResponse<PlatformSettingSectionDetail>
    >(
      `/platform/settings/sections/${encodeURIComponent(sectionKey)}/reset`,
      payload,
    )
    return response.data.data
  },

  getPublicConfig: async (): Promise<PublicPlatformConfig> => {
    const response = await apiClient.get<ApiResponse<PublicPlatformConfig>>(
      '/public/platform-config',
    )
    return response.data.data
  },

  getAuthenticationStatus: async (): Promise<AuthenticationSettingsStatus> => {
    const response = await apiClient.get<
      ApiResponse<AuthenticationSettingsStatus>
    >('/platform/settings/authentication/status')
    return response.data.data
  },

  stageBrandingAsset: async (
    assetKind: BrandingAssetKind,
    file: File,
    onProgress?: (percent: number) => void,
  ): Promise<StagedBrandingAssetResult> => {
    const formData = new FormData()
    formData.append('file', file)

    const response = await apiClient.post<
      ApiResponse<StagedBrandingAssetResult>
    >(`/platform/settings/general/assets/${assetKind}`, formData, {
      headers: { 'Content-Type': 'multipart/form-data' },
      onUploadProgress: (event) => {
        if (onProgress && event.total) {
          onProgress(Math.round((event.loaded * 100) / event.total))
        }
      },
    })
    return response.data.data
  },

  getEmailStatus: async (): Promise<EmailServiceStatus> => {
    const response = await apiClient.get<ApiResponse<EmailServiceStatus>>(
      '/platform/settings/email/status',
    )
    return response.data.data
  },

  testEmailConnection: async (): Promise<EmailConnectionTestResult> => {
    const response = await apiClient.post<
      ApiResponse<EmailConnectionTestResult>
    >('/platform/settings/email/test-connection')
    return response.data.data
  },

  getEmailTemplatesCatalog: async (): Promise<EmailTemplateCatalogItem[]> => {
    const response = await apiClient.get<
      ApiResponse<EmailTemplateCatalogItem[]>
    >('/platform/settings/email/templates')
    return response.data.data
  },

  getEmailTemplateDetail: async (
    templateKey: string,
  ): Promise<EmailTemplateDetail> => {
    const response = await apiClient.get<ApiResponse<EmailTemplateDetail>>(
      `/platform/settings/email/templates/${encodeURIComponent(templateKey)}`,
    )
    return response.data.data
  },

  saveEmailTemplateDraft: async (
    templateKey: string,
    payload: {
      subjectEn?: string | null
      htmlEn?: string | null
      visualBlocksEnJson?: string | null
      subjectAr?: string | null
      htmlAr?: string | null
      visualBlocksArJson?: string | null
      expectedConcurrencyStamp?: string | null
    },
  ): Promise<EmailTemplateDetail> => {
    const response = await apiClient.put<ApiResponse<EmailTemplateDetail>>(
      `/platform/settings/email/templates/${encodeURIComponent(templateKey)}/draft`,
      payload,
    )
    return response.data.data
  },

  publishEmailTemplate: async (
    templateKey: string,
    payload: {
      expectedDraftConcurrencyStamp: string
      publicationNote?: string | null
    },
  ): Promise<EmailTemplateDetail> => {
    const response = await apiClient.post<ApiResponse<EmailTemplateDetail>>(
      `/platform/settings/email/templates/${encodeURIComponent(templateKey)}/publish`,
      payload,
    )
    return response.data.data
  },

  getEmailTemplateHistory: async (
    templateKey: string,
  ): Promise<EmailTemplateVersionSummary[]> => {
    const response = await apiClient.get<
      ApiResponse<EmailTemplateVersionSummary[]>
    >(
      `/platform/settings/email/templates/${encodeURIComponent(templateKey)}/versions`,
    )
    return response.data.data
  },

  getEmailTemplateVersionDetail: async (
    templateKey: string,
    versionId: string,
  ): Promise<EmailTemplateVersionDetail> => {
    const response = await apiClient.get<
      ApiResponse<EmailTemplateVersionDetail>
    >(
      `/platform/settings/email/templates/${encodeURIComponent(templateKey)}/versions/${encodeURIComponent(versionId)}`,
    )
    return response.data.data
  },

  restoreEmailTemplateVersion: async (
    templateKey: string,
    versionId: string,
    expectedDraftConcurrencyStamp?: string | null,
  ): Promise<EmailTemplateDetail> => {
    const response = await apiClient.post<ApiResponse<EmailTemplateDetail>>(
      `/platform/settings/email/templates/${encodeURIComponent(templateKey)}/versions/${encodeURIComponent(versionId)}/restore-draft`,
      { expectedDraftConcurrencyStamp },
    )
    return response.data.data
  },

  restoreEmailTemplateDefaultToDraft: async (
    templateKey: string,
    expectedDraftConcurrencyStamp?: string | null,
  ): Promise<EmailTemplateDetail> => {
    const response = await apiClient.post<ApiResponse<EmailTemplateDetail>>(
      `/platform/settings/email/templates/${encodeURIComponent(templateKey)}/restore-default-draft`,
      { expectedDraftConcurrencyStamp },
    )
    return response.data.data
  },

  activateEmailTemplateBundledDefault: async (
    templateKey: string,
    payload: {
      expectedTemplateConcurrencyStamp?: string | null
      reason?: string | null
    },
  ): Promise<EmailTemplateDetail> => {
    const response = await apiClient.post<ApiResponse<EmailTemplateDetail>>(
      `/platform/settings/email/templates/${encodeURIComponent(templateKey)}/activate-default`,
      payload,
    )
    return response.data.data
  },

  previewEmailTemplate: async (
    templateKey: string,
    payload: {
      language: string
      sourceMode: string
      draftSubject?: string | null
      draftHtml?: string | null
    },
  ): Promise<EmailTemplatePreview> => {
    const response = await apiClient.post<ApiResponse<EmailTemplatePreview>>(
      `/platform/settings/email/templates/${encodeURIComponent(templateKey)}/preview`,
      payload,
    )
    return response.data.data
  },

  sendTestEmail: async (
    templateKey: string,
    payload: {
      recipientEmail: string
      language: string
      sourceMode: string
      draftSubject?: string | null
      draftHtml?: string | null
    },
  ): Promise<EmailDeliveryLogItem> => {
    const response = await apiClient.post<ApiResponse<EmailDeliveryLogItem>>(
      `/platform/settings/email/templates/${encodeURIComponent(templateKey)}/send-test`,
      payload,
    )
    return response.data.data
  },

  getEmailDeliveryLogs: async (
    params: EmailDeliveryLogsQueryParams,
  ): Promise<EmailDeliveryLogsPage> => {
    const response = await apiClient.get<ApiResponse<EmailDeliveryLogsPage>>(
      '/platform/settings/email/delivery-logs',
      { params },
    )
    return response.data.data
  },

  getNotificationsStatus: async (): Promise<NotificationSettingsStatus> => {
    const response = await apiClient.get<ApiResponse<NotificationSettingsStatus>>(
      '/platform/settings/notifications/status',
    )
    return response.data.data
  },

  getAnnouncements: async (params?: {
    status?: AnnouncementStatus
    pageNumber?: number
    pageSize?: number
  }): Promise<AnnouncementsPage> => {
    const response = await apiClient.get<ApiResponse<AnnouncementsPage>>(
      '/platform/settings/announcements',
      { params },
    )
    return response.data.data
  },

  getAnnouncementById: async (id: string): Promise<AnnouncementDetail> => {
    const response = await apiClient.get<ApiResponse<AnnouncementDetail>>(
      `/platform/settings/announcements/${encodeURIComponent(id)}`,
    )
    return response.data.data
  },

  estimateAnnouncementAudience: async (payload: {
    targetAudience: string
    targetCompanyIds?: string[]
    targetPlanIds?: number[]
  }): Promise<AnnouncementAudienceEstimate> => {
    const response = await apiClient.post<ApiResponse<AnnouncementAudienceEstimate>>(
      '/platform/settings/announcements/estimate',
      payload,
    )
    return response.data.data
  },

  createAnnouncementDraft: async (payload: {
    titleEn: string
    titleAr: string
    contentEn: string
    contentAr: string
    targetAudience: string
    targetCompanyIds?: string[]
    targetPlanIds?: number[]
    sendInApp: boolean
    sendEmail: boolean
    expiresAtUtc?: string | null
    expectedConcurrencyStamp?: string | null
  }): Promise<AnnouncementDetail> => {
    const response = await apiClient.post<ApiResponse<AnnouncementDetail>>(
      '/platform/settings/announcements',
      payload,
    )
    return response.data.data
  },

  updateAnnouncementDraft: async (
    id: string,
    payload: {
      titleEn: string
      titleAr: string
      contentEn: string
      contentAr: string
      targetAudience: string
      targetCompanyIds?: string[]
      targetPlanIds?: number[]
      sendInApp: boolean
      sendEmail: boolean
      expiresAtUtc?: string | null
      expectedConcurrencyStamp: string
    },
  ): Promise<AnnouncementDetail> => {
    const response = await apiClient.put<ApiResponse<AnnouncementDetail>>(
      `/platform/settings/announcements/${encodeURIComponent(id)}`,
      payload,
    )
    return response.data.data
  },

  publishAnnouncement: async (
    id: string,
    expectedConcurrencyStamp: string,
  ): Promise<AnnouncementDetail> => {
    const response = await apiClient.post<ApiResponse<AnnouncementDetail>>(
      `/platform/settings/announcements/${encodeURIComponent(id)}/publish`,
      { expectedConcurrencyStamp },
    )
    return response.data.data
  },

  scheduleAnnouncement: async (
    id: string,
    payload: { scheduledAtUtc: string; expectedConcurrencyStamp: string },
  ): Promise<AnnouncementDetail> => {
    const response = await apiClient.post<ApiResponse<AnnouncementDetail>>(
      `/platform/settings/announcements/${encodeURIComponent(id)}/schedule`,
      payload,
    )
    return response.data.data
  },

  cancelAnnouncement: async (
    id: string,
    expectedConcurrencyStamp: string,
  ): Promise<AnnouncementDetail> => {
    const response = await apiClient.post<ApiResponse<AnnouncementDetail>>(
      `/platform/settings/announcements/${encodeURIComponent(id)}/cancel`,
      { expectedConcurrencyStamp },
    )
    return response.data.data
  },

  getLegalDocuments: async (): Promise<LegalDocumentSummary[]> => {
    const response = await apiClient.get<ApiResponse<LegalDocumentSummary[]>>(
      '/platform/settings/legal',
    )
    return response.data.data
  },

  getLegalDocumentDetail: async (
    category: LegalDocumentCategory,
  ): Promise<LegalDocumentDetail> => {
    const response = await apiClient.get<ApiResponse<LegalDocumentDetail>>(
      `/platform/settings/legal/${encodeURIComponent(category)}`,
    )
    return response.data.data
  },

  saveLegalDraft: async (
    category: LegalDocumentCategory,
    payload: {
      titleEn: string
      titleAr: string
      htmlEn: string
      htmlAr: string
      revisionType: LegalRevisionType
      effectiveAtUtc?: string | null
      summary?: string | null
      expectedConcurrencyStamp: string
    },
  ): Promise<LegalDocumentDetail> => {
    const response = await apiClient.put<ApiResponse<LegalDocumentDetail>>(
      `/platform/settings/legal/${encodeURIComponent(category)}/draft`,
      payload,
    )
    return response.data.data
  },

  publishLegalDocument: async (
    category: LegalDocumentCategory,
    expectedConcurrencyStamp: string,
  ): Promise<LegalDocumentDetail> => {
    const response = await apiClient.post<ApiResponse<LegalDocumentDetail>>(
      `/platform/settings/legal/${encodeURIComponent(category)}/publish`,
      { expectedConcurrencyStamp },
    )
    return response.data.data
  },

  getLegalDocumentHistory: async (
    category: LegalDocumentCategory,
  ): Promise<LegalDocumentVersion[]> => {
    const response = await apiClient.get<ApiResponse<LegalDocumentVersion[]>>(
      `/platform/settings/legal/${encodeURIComponent(category)}/versions`,
    )
    return response.data.data
  },

  restoreLegalVersionToDraft: async (
    category: LegalDocumentCategory,
    versionId: string,
    expectedConcurrencyStamp: string,
  ): Promise<LegalDocumentDetail> => {
    const response = await apiClient.post<ApiResponse<LegalDocumentDetail>>(
      `/platform/settings/legal/${encodeURIComponent(category)}/versions/${encodeURIComponent(versionId)}/restore-draft`,
      { expectedConcurrencyStamp },
    )
    return response.data.data
  },

  getSystemHealth: async (): Promise<SystemHealthSnapshot> => {
    const response = await apiClient.get<ApiResponse<SystemHealthSnapshot>>(
      '/platform/settings/system-health',
    )
    return response.data.data
  },

  runSystemHealthDiagnostics: async (): Promise<SystemHealthSnapshot> => {
    const response = await apiClient.post<ApiResponse<SystemHealthSnapshot>>(
      '/platform/settings/system-health/run-diagnostics',
    )
    return response.data.data
  },

  getMobileAppOverview: async (
    platform: MobilePlatform,
  ): Promise<MobileAppPlatformOverview> => {
    const response = await apiClient.get<ApiResponse<MobileAppPlatformOverview>>(
      `/platform/settings/mobile-app/${encodeURIComponent(platform)}`,
    )
    return response.data.data
  },

  createMobileReleasePolicy: async (payload: {
    platform: MobilePlatform
    latestVersion: string
    minimumSupportedVersion: string
    buildNumber?: number | null
    updatePolicy: MobileUpdatePolicyType
    storeUrl: string
    releaseNotesEn?: string
    releaseNotesAr?: string
    updateMessageEn?: string
    updateMessageAr?: string
    storeAvailabilityConfirmed: boolean
  }): Promise<MobileAppReleasePolicy> => {
    const response = await apiClient.post<ApiResponse<MobileAppReleasePolicy>>(
      '/platform/settings/mobile-app',
      payload,
    )
    return response.data.data
  },

  activateMobileReleasePolicy: async (
    id: string,
    payload: { storeAvailabilityConfirmed: boolean; expectedConcurrencyStamp: string },
  ): Promise<MobileAppReleasePolicy> => {
    const response = await apiClient.post<ApiResponse<MobileAppReleasePolicy>>(
      `/platform/settings/mobile-app/${encodeURIComponent(id)}/activate`,
      payload,
    )
    return response.data.data
  },

  scheduleMobileReleasePolicy: async (
    id: string,
    payload: {
      scheduledAtUtc: string
      storeAvailabilityConfirmed: boolean
      expectedConcurrencyStamp: string
    },
  ): Promise<MobileAppReleasePolicy> => {
    const response = await apiClient.post<ApiResponse<MobileAppReleasePolicy>>(
      `/platform/settings/mobile-app/${encodeURIComponent(id)}/schedule`,
      payload,
    )
    return response.data.data
  },

  cancelMobileReleasePolicy: async (
    id: string,
    expectedConcurrencyStamp: string,
  ): Promise<MobileAppReleasePolicy> => {
    const response = await apiClient.post<ApiResponse<MobileAppReleasePolicy>>(
      `/platform/settings/mobile-app/${encodeURIComponent(id)}/cancel`,
      { storeAvailabilityConfirmed: false, expectedConcurrencyStamp },
    )
    return response.data.data
  },
}
