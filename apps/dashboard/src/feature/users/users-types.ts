import type { HistoryChangeItem } from '#/feature/history/history-types'

export type UserAccountStatus =
  | 'Active'
  | 'Invited'
  | 'InvitationExpired'
  | 'InvitationCancelled'
  | 'Blocked'
  | 'Deleted'

export type TenantRole = 'Owner' | 'Admin' | 'Staff'

export type InvitationStatus = 'Pending' | 'Accepted' | 'Cancelled' | 'Revoked'

export interface UserRoleSummary {
  id: string
  name: string
  isActive: boolean
  isSystemRole: boolean
}

export interface UserMembershipSummary {
  membershipId: string
  tenantId: string
  tenantName: string
  tenantSlug: string
  role: TenantRole
  jobTitle: string | null
  isActive: boolean
  joinedAt: string
}

export interface UserInvitationSummary {
  id: string
  invitedEmail: string
  status: InvitationStatus
  isExpired: boolean
  expiresAt: string
  createdAt: string
  sentAt: string | null
  acceptedAt: string | null
  cancelledAt: string | null
  invitedByUserId: string | null
  invitedByName: string | null
  deliveryFailed: boolean
  deliveryError: string | null
}

export interface UserSession {
  sessionId: string
  clientType: string | null
  deviceName: string | null
  operatingSystem: string | null
  browser: string | null
  ipAddress: string | null
  createdAt: string
  lastActiveAt: string
  expiresAt: string
}

export interface UserAuditLog {
  id: string
  actorUserId: string | null
  actorEmailSnapshot: string | null
  actorNameSnapshot: string | null
  action: string
  entityType: string
  entityId: string
  previousValuesJson: string | null
  newValuesJson: string | null
  metadataJson: string | null
  ipAddress: string | null
  outcome: string
  createdAt: string
  eventKey?: string | null
  actionKey?: string | null
  eventTitle?: string | null
  actionLabel?: string | null
  changes?: HistoryChangeItem[] | null
}

export interface UserListItem {
  id: string
  fullName: string
  email: string
  phoneNumber: string | null
  status: UserAccountStatus
  emailConfirmed: boolean
  isActivated: boolean
  isBlocked: boolean
  blockedUntil: string | null
  isDeleted: boolean
  deletedAt: string | null
  deletedByUserId: string | null
  deletedByName: string | null
  roles: UserRoleSummary[]
  membershipsCount: number
  lastLoginAt: string | null
  createdAt: string
}

export interface UserDetail {
  id: string
  fullName: string
  email: string
  pendingEmail: string | null
  phoneNumber: string | null
  maskedNationalId: string | null
  preferredLanguage: string | null
  status: UserAccountStatus
  emailConfirmed: boolean
  hasPassword: boolean
  isActivated: boolean
  isBlocked: boolean
  blockedAt: string | null
  blockedUntil: string | null
  blockedByUserId: string | null
  blockReason: string | null
  isLockedOut: boolean
  lockoutEnd: string | null
  accessFailedCount: number
  isDeleted: boolean
  deletedAt: string | null
  deletedByUserId: string | null
  lastLoginAt: string | null
  createdAt: string
  updatedAt: string | null
  roles: UserRoleSummary[]
  effectivePermissions: string[]
  memberships: UserMembershipSummary[]
  latestInvitation: UserInvitationSummary | null
}

export interface CreateUserResult {
  user: UserDetail
  emailDelivered: boolean
  deliveryError: string | null
}

export interface InvitationValidation {
  isValid: boolean
  reason: string | null
  email: string | null
  fullName: string | null
  expiresAt: string | null
}

export interface TenantLookup {
  id: string
  name: string
  slug: string
  status: string
}

export interface PagedUsersParams {
  pageNumber?: number
  pageSize?: number
  search?: string
  status?: UserAccountStatus | 'all'
  roleIds?: string[]
  emailConfirmed?: boolean | null
  deletedOnly?: boolean
  sortBy?: 'fullName' | 'email' | 'createdAt' | 'lastLoginAt' | 'deletedAt'
  sortDescending?: boolean
}

export interface PagedUsersResponse<T> {
  items: T[]
  pageNumber: number
  pageSize: number
  totalCount: number
  totalPages: number
}

export interface CreateUserPayload {
  fullName: string
  email: string
  phoneNumber?: string | null
  nationalId?: string | null
  preferredLanguage?: string | null
  roleIds?: string[]
}

export interface UpdateUserPayload {
  fullName: string
  phoneNumber?: string | null
  nationalId?: string | null
  preferredLanguage?: string | null
  roleIds?: string[]
}

export interface BlockingDependency {
  code: string
  messageEn: string
  messageAr: string
  resourceName: string | null
}

export interface RemovableMembershipDisclosure {
  membershipId: string
  tenantId: string
  tenantName: string
  role: TenantRole
  isActive: boolean
}

export interface PermanentDeleteEligibility {
  canPermanentlyDelete: boolean
  blockingReasons: BlockingDependency[]
  removableMemberships: RemovableMembershipDisclosure[]
  rolesCount: number
  sessionsCount: number
  invitationsCount: number
  pendingEmailChangesCount: number
}

export interface UsersSummary {
  totalUsers: number
  activeUsers: number
  pendingInvitations: number
  blockedUsers: number
}
