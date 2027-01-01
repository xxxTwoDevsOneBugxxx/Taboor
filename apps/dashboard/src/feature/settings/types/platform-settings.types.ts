export type PlatformSettingsSectionId =
  | 'general'
  | 'localization'
  | 'authentication'
  | 'security'
  | 'email'
  | 'notifications'
  | 'announcements'
  | 'maintenance'
  | 'legal'
  | 'systemHealth'
  | 'mobileApp'

export type PlatformSettingsGroupKey =
  | 'core'
  | 'accessSecurity'
  | 'communications'
  | 'operations'

export interface PlatformSettingsInfrastructureStatus {
  persistenceModel: string
  cacheStrategy: string
  cacheTtlSeconds: number
  multiInstanceImmediateConsistency: boolean
  registeredSectionsCount: number
  activeProductionSettingsCount: number
  precedenceOrder: string[]
}

export interface PlatformSettingSectionSummary {
  sectionKey: PlatformSettingsSectionId
  groupKey: PlatformSettingsGroupKey
  order: number
  title: string
  description: string
  iconName: string
  isImplemented: boolean
  plannedStep: number
  canView: boolean
  canManage: boolean
  version: number
  concurrencyStamp: string
  overriddenCount: number
  updatedAtUtc: string | null
  updatedByDisplayName: string | null
}

export interface PlatformSettingsOverview {
  infrastructure: PlatformSettingsInfrastructureStatus
  sections: PlatformSettingSectionSummary[]
}

export interface PlatformSettingConstraints {
  required: boolean
  minLength: number | null
  maxLength: number | null
  minValue: number | null
  maxValue: number | null
  allowedValues: string[] | null
  requireHttpsUrl: boolean
}

export interface PlatformSettingItem {
  key: string
  sectionKey: PlatformSettingsSectionId
  valueType:
    | 'String'
    | 'Integer'
    | 'Decimal'
    | 'Boolean'
    | 'Enum'
    | 'Url'
    | 'Email'
    | 'StringList'
  defaultValue: string | null
  effectiveValue: string | null
  isOverridden: boolean
  isEditable: boolean
  isPublic: boolean
  isSensitive: boolean
  title: string
  description: string
  runtimeBehaviorKey: string | null
  constraints: PlatformSettingConstraints
  updatedAtUtc: string | null
  updatedByDisplayName: string | null
}

export interface PlatformSettingSectionDetail {
  sectionKey: PlatformSettingsSectionId
  groupKey: PlatformSettingsGroupKey
  title: string
  description: string
  iconName: string
  isImplemented: boolean
  plannedStep: number
  canManage: boolean
  canRestoreDefaults: boolean
  version: number
  concurrencyStamp: string
  updatedAtUtc: string | null
  updatedByDisplayName: string | null
  settings: PlatformSettingItem[]
}

export interface UpdatePlatformSettingSectionPayload {
  values: Record<string, string | null>
  expectedConcurrencyStamp: string
  reason?: string | null
}

export interface ResetPlatformSettingSectionPayload {
  settingKeys?: string[] | null
  expectedConcurrencyStamp: string
  reason?: string | null
}

export interface PublicPlatformSocialLinks {
  facebookUrl: string | null
  instagramUrl: string | null
  linkedinUrl: string | null
  xUrl: string | null
  youtubeUrl: string | null
  tiktokUrl: string | null
}

export interface PublicPlatformBranding {
  platformNameEn: string
  platformNameAr: string
  platformDescriptionEn: string | null
  platformDescriptionAr: string | null
  lightLogoUrl: string | null
  darkLogoUrl: string | null
  faviconUrl: string | null
  supportEmail: string | null
  businessEmail: string | null
  contactPhone: string | null
  whatsappNumber: string | null
  officialWebsite: string | null
  socialLinks: PublicPlatformSocialLinks
  companyAddressEn: string | null
  companyAddressAr: string | null
  copyrightTextEn: string
  copyrightTextAr: string
}

export interface PublicPlatformLocalization {
  defaultLanguage: 'ar' | 'en' | string
  enabledLanguages: string[]
  defaultCountry: string
  defaultTimeZone: string
  defaultCurrency: string
  dateFormat: 'DD/MM/YYYY' | 'MM/DD/YYYY' | 'YYYY-MM-DD' | 'DD MMM YYYY' | string
  timeFormat: '12h' | '24h' | string
  firstDayOfWeek: string
  numeralSystem: 'Western' | 'ArabicIndic' | string
}

export interface PublicPlatformAuthentication {
  customerRegistrationEnabled: boolean
  businessRegistrationEnabled: boolean
  businessRegistrationAvailable: boolean
  emailPasswordEnabled: boolean
  googleEnabled: boolean
  facebookEnabled: boolean
  appleEnabled: boolean
  emailVerificationRequired: boolean
  otpResendCooldownSeconds: number
}

export interface PublicPlatformSecurity {
  passwordMinLength: number
  passwordMaxLength: number
  passwordRequireUppercase: boolean
  passwordRequireLowercase: boolean
  passwordRequireDigit: boolean
  passwordRequireNonAlphanumeric: boolean
}

export interface AuthenticationProviderStatusItem {
  providerKey: 'emailPassword' | 'google' | 'facebook' | 'apple' | string
  isSupported: boolean
  isWebConfigured: boolean
  isMobileConfigured: boolean
  isEnabled: boolean
  effectiveStatus: 'Available' | 'Disabled' | 'NotConfigured' | 'NotSupported' | string
}

export interface AuthenticationAccessibilitySummary {
  totalActiveUsers: number
  usersWithPassword: number
  usersWithGoogle: number
  usersWithFacebook: number
  passwordOnlyUsers: number
  googleOnlyUsers: number
  facebookOnlyUsers: number
  activeAdminsCount: number
  activeAdminsWithPassword: number
  activeAdminsWithGoogle: number
  activeAdminsWithFacebook: number
}

export interface AuthenticationSettingsStatus {
  providers: AuthenticationProviderStatusItem[]
  phoneVerificationSupported: boolean
  accessibility: AuthenticationAccessibilitySummary
}

export interface PublicPlatformMaintenance {
  isActive: boolean
  mode: string
  isScheduledUpcoming: boolean
  scheduledStartUtc: string | null
  scheduledEndUtc: string | null
  messageEn: string
  messageAr: string
}

export interface PublicPlatformConfig {
  configVersion: number
  generatedAtUtc: string
  settings: Record<string, string | null>
  branding?: PublicPlatformBranding | null
  localization?: PublicPlatformLocalization | null
  authentication?: PublicPlatformAuthentication | null
  security?: PublicPlatformSecurity | null
  maintenance?: PublicPlatformMaintenance | null
}

export type BrandingAssetKind = 'lightLogo' | 'darkLogo' | 'favicon'

export interface StagedBrandingAssetResult {
  stagingAssetId: string
  previewUrl: string
  fileName: string
  contentType: string
  sizeBytes: number
  width: number
  height: number
}

export type EmailTemplateCategory =
  | 'AccountAndAuth'
  | 'InvitationsAndBusiness'
  | 'Support'
  | 'Security'
  | number

export type EmailVariableType =
  | 'Text'
  | 'Integer'
  | 'Decimal'
  | 'Date'
  | 'DateTime'
  | 'Email'
  | 'TrustedUrl'
  | 'BrandingAssetUrl'
  | 'SensitiveText'
  | 'SensitiveUrl'
  | number

export type EmailValidationSeverity = 'Error' | 'Warning' | 1 | 2

export type EmailDeliveryStatus = 'Submitted' | 'Failed' | 1 | 2

export interface EmailServiceStatus {
  isConfigured: boolean
  providerName: string
  host: string
  port: number
  securityMode: string
  credentialsConfigured: boolean
  maskedUsername: string | null
  effectiveSenderNameEn: string
  effectiveSenderNameAr: string
  effectiveSenderEmail: string
  replyToEmail: string | null
  senderDiffersFromSmtpMailbox: boolean
  effectiveStatus:
    | 'Configured'
    | 'NotConfigured'
    | 'ConnectionVerified'
    | 'AuthenticationFailed'
    | 'TemporarilyUnavailable'
    | string
  lastSuccessfulSubmissionUtc: string | null
  lastFailedSubmissionUtc: string | null
  registeredTemplatesCount: number
  customPublishedTemplatesCount: number
  draftTemplatesCount: number
}

export interface EmailTemplateCatalogItem {
  templateKey: string
  category: EmailTemplateCategory
  title: string
  description: string
  triggerOperation: string
  contractVersion: number
  isSecurityCritical: boolean
  supportsCustomization: boolean
  effectiveStatus: 'Default' | 'Draft' | 'Published' | string
  activeVersionNumber: number | null
  hasDraft: boolean
  hasContractWarning: boolean
  lastUpdatedAtUtc: string | null
  lastUpdatedByDisplayName: string | null
  lastPublishedAtUtc: string | null
  lastPublishedByDisplayName: string | null
}

export interface EmailValidationIssue {
  severity: EmailValidationSeverity
  code: string
  message: string
  language: string
  field: string
  lineNumber: number | null
  columnNumber: number | null
  suggestedFix: string | null
}

export interface EmailTemplateValidationResult {
  isValid: boolean
  errors: EmailValidationIssue[]
  warnings: EmailValidationIssue[]
}

export interface EmailTemplateDraft {
  subjectEn: string | null
  htmlEn: string | null
  visualBlocksEnJson: string | null
  subjectAr: string | null
  htmlAr: string | null
  visualBlocksArJson: string | null
  contractVersion: number
  updatedAtUtc: string
  updatedByDisplayName: string | null
  concurrencyStamp: string
}

export interface EmailTemplatePublished {
  versionId: string
  versionNumber: number
  contractVersion: number
  subjectEn: string
  htmlEn: string
  visualBlocksEnJson: string | null
  subjectAr: string
  htmlAr: string
  visualBlocksArJson: string | null
  publicationNote: string | null
  publishedAtUtc: string
  publishedByDisplayName: string | null
}

export interface EmailVariableContract {
  name: string
  type: EmailVariableType
  required: boolean
  isSensitive: boolean
  description: string
  sampleValue: string
}

export interface EmailTemplateDetail {
  templateKey: string
  category: EmailTemplateCategory
  title: string
  description: string
  triggerOperation: string
  contractVersion: number
  isSecurityCritical: boolean
  supportsCustomization: boolean
  effectiveStatus: 'Default' | 'Draft' | 'Published' | string
  defaultSubjectEn: string
  defaultHtmlEn: string
  defaultSubjectAr: string
  defaultHtmlAr: string
  draft: EmailTemplateDraft | null
  published: EmailTemplatePublished | null
  variables: EmailVariableContract[]
  draftValidation: EmailTemplateValidationResult | null
}

export interface EmailTemplateVersionSummary {
  id: string
  versionNumber: number
  contractVersion: number
  isActive: boolean
  subjectEn: string
  subjectAr: string
  publicationNote: string | null
  publishedAtUtc: string
  publishedByDisplayName: string | null
}

export interface EmailTemplateVersionDetail {
  id: string
  templateKey: string
  versionNumber: number
  contractVersion: number
  isActive: boolean
  subjectEn: string
  htmlEn: string
  visualBlocksEnJson: string | null
  subjectAr: string
  htmlAr: string
  visualBlocksArJson: string | null
  publicationNote: string | null
  publishedAtUtc: string
  publishedByDisplayName: string | null
}

export interface EmailTemplatePreview {
  templateKey: string
  language: 'en' | 'ar' | string
  sourceMode: 'draft' | 'published' | 'default' | string
  subject: string
  sanitizedHtml: string
  plainText: string
  validation: EmailTemplateValidationResult
}

export interface EmailConnectionTestResult {
  success: boolean
  status: string
  message: string
  host: string
  port: number
  securityMode: string
  testedAtUtc: string
  durationMs: number
}

export interface EmailDeliveryLogItem {
  id: string
  templateKey: string
  templateTitle: string
  effectiveVersionNumber: number | null
  isDefaultTemplate: boolean
  usedFallback: boolean
  fallbackReason: string | null
  language: string
  deliveryPurpose: string
  isTest: boolean
  recipientDisplay: string
  recipientMasked: boolean
  status: EmailDeliveryStatus
  attemptCount: number
  failureCategory: string | null
  safeFailureSummary: string | null
  correlationId: string | null
  createdAtUtc: string
  submittedAtUtc: string | null
}

export interface EmailDeliveryLogsPage {
  items: EmailDeliveryLogItem[]
  totalCount: number
  pageNumber: number
  pageSize: number
}

export interface EmailDeliveryLogsQueryParams {
  templateKey?: string
  language?: string
  status?: string
  isTest?: boolean
  usedFallback?: boolean
  search?: string
  pageNumber?: number
  pageSize?: number
}

export interface NotificationChannelStatus {
  supported: boolean
  enabled: boolean
  effectiveAvailable: boolean
  reasonCode: string
  reasonLabel: string
}

export interface NotificationEventStatus {
  eventType: string
  category: string
  title: string
  description: string
  producer: string
  audience: string
  isMandatory: boolean
  configuredInAppEnabled: boolean
  configuredEmailEnabled: boolean
  inApp: NotificationChannelStatus
  email: NotificationChannelStatus
  push: NotificationChannelStatus
}

export interface NotificationSettingsStatus {
  globalInAppEnabled: boolean
  globalEmailEnabled: boolean
  smtpConfigured: boolean
  pushAvailable: boolean
  pushStatusReason: string
  mandatoryOperationalFlows: string[]
  events: NotificationEventStatus[]
}

export type AnnouncementAudienceType =
  | 'AllUsers'
  | 'Customers'
  | 'Companies'
  | 'SpecificCompanies'
  | 'PlanSubscribers'
  | 'PlatformEmployees'

export type AnnouncementStatus =
  | 'Draft'
  | 'Scheduled'
  | 'Publishing'
  | 'Published'
  | 'Expired'
  | 'Canceled'

export interface AnnouncementSummary {
  id: string
  titleEn: string
  titleAr: string
  targetAudience: AnnouncementAudienceType
  sendInApp: boolean
  sendEmail: boolean
  status: AnnouncementStatus
  scheduledAtUtc: string | null
  publishedAtUtc: string | null
  expiresAtUtc: string | null
  estimatedRecipientCount: number
  targetRecipientCount: number
  inAppDeliveredCount: number
  emailQueuedCount: number
  emailSuppressedCount: number
  updatedAtUtc: string
  concurrencyStamp: string
}

export interface AnnouncementDetail extends AnnouncementSummary {
  contentEn: string
  contentAr: string
  targetCompanyIds: string[]
  targetPlanIds: number[]
  canceledAtUtc: string | null
  createdByDisplayName: string | null
  publishedByDisplayName: string | null
  createdAtUtc: string
  schedulingGuaranteeNotice: string
}

export interface AnnouncementAudienceEstimate {
  estimatedCount: number
  isEstimate: boolean
  note: string
}

export interface AnnouncementsPage {
  items: AnnouncementSummary[]
  totalCount: number
  pageNumber: number
  pageSize: number
}

export type LegalDocumentCategory =
  | 'TermsOfService'
  | 'PrivacyPolicy'
  | 'CookiePolicy'
  | 'RefundPolicy'
  | 'BusinessAgreement'

export type LegalRevisionType = 'Minor' | 'Major'

export interface LegalDocumentSummary {
  category: LegalDocumentCategory
  slug: string
  activeVersionNumber: number | null
  hasDraft: boolean
  activeEffectiveAtUtc: string | null
  activePublishedAtUtc: string | null
  updatedAtUtc: string
  publicUrlPath: string
  concurrencyStamp: string
}

export interface LegalDocumentVersion {
  id: string
  category: LegalDocumentCategory
  versionNumber: number
  titleEn: string
  titleAr: string
  htmlEn: string
  htmlAr: string
  revisionType: LegalRevisionType
  requiresRenewedAcceptance: boolean
  effectiveAtUtc: string
  publishedAtUtc: string
  publishedByDisplayName: string | null
  summary: string | null
  acceptanceCount: number
}

export interface LegalDocumentDetail {
  category: LegalDocumentCategory
  slug: string
  activeVersionNumber: number | null
  activeVersion: LegalDocumentVersion | null
  draftTitleEn: string | null
  draftTitleAr: string | null
  draftHtmlEn: string | null
  draftHtmlAr: string | null
  draftRevisionType: LegalRevisionType
  draftEffectiveAtUtc: string | null
  draftSummary: string | null
  publicUrlPath: string
  updatedAtUtc: string
  updatedByDisplayName: string | null
  concurrencyStamp: string
  legalReviewNotice: string
}

export type HealthCheckStatus = 'Healthy' | 'Degraded' | 'Unhealthy' | 'Unknown'

export interface HealthComponentStatus {
  key: string
  name: string
  status: HealthCheckStatus
  summary: string
  latencyMs: number | null
  checkedAtUtc: string
  details: Record<string, string | null>
}

export interface SystemHealthSnapshot {
  overallStatus: HealthCheckStatus
  generatedAtUtc: string
  applicationVersion: string
  runtimeVersion: string
  environmentName: string
  processUptimeSeconds: number
  workingSetMb: number | null
  managedMemoryMb: number | null
  totalRequestsObserved: number
  serverErrorCount: number
  averageRequestLatencyMs: number | null
  components: HealthComponentStatus[]
  hostingLimitationsNotice: string
}

export type MobilePlatform = 'Android' | 'Ios'
export type MobileUpdatePolicyType = 'Silent' | 'Optional' | 'Mandatory'
export type MobileReleasePolicyStatus =
  | 'Draft'
  | 'Scheduled'
  | 'Active'
  | 'Superseded'
  | 'Canceled'

export interface MobileAppReleasePolicy {
  id: string
  platform: MobilePlatform
  latestVersion: string
  minimumSupportedVersion: string
  buildNumber: number | null
  updatePolicy: MobileUpdatePolicyType
  storeUrl: string
  releaseNotesEn: string
  releaseNotesAr: string
  updateMessageEn: string
  updateMessageAr: string
  status: MobileReleasePolicyStatus
  scheduledAtUtc: string | null
  activatedAtUtc: string | null
  canceledAtUtc: string | null
  storeAvailabilityConfirmed: boolean
  storeConfirmedByDisplayName: string | null
  storeConfirmedAtUtc: string | null
  createdByDisplayName: string | null
  createdAtUtc: string
  updatedAtUtc: string
  concurrencyStamp: string
}

export interface MobileAppPlatformOverview {
  platform: MobilePlatform
  effectiveActivePolicy: MobileAppReleasePolicy | null
  history: MobileAppReleasePolicy[]
  schedulingGuaranteeNotice: string
  storeWorkflowNotice: string
}
