import type { HistoryChangeItem } from '#/feature/history/history-types'

export interface RoleListItem {
  id: string
  name: string
  description: string | null
  isActive: boolean
  isSystemRole: boolean
  assignedUsersCount: number
  permissionsCount: number
  createdAt: string
  updatedAt: string | null
}

export interface RoleDetail {
  id: string
  name: string
  description: string | null
  isActive: boolean
  isSystemRole: boolean
  assignedUsersCount: number
  permissions: string[]
  createdAt: string
  updatedAt: string | null
}

export interface RoleAssignedUser {
  id: string
  fullName: string
  email: string
  isBlocked: boolean
  createdAt: string
}

export interface PermissionItem {
  key: string
  group: string
  groupName: string
  displayName: string
  description: string | null
}

export interface PermissionGroup {
  group: string
  groupName: string
  permissions: PermissionItem[]
}

export interface PagedRolesParams {
  pageNumber?: number
  pageSize?: number
  search?: string
  isActive?: boolean | null
  isSystemRole?: boolean | null
  sortBy?: string
  sortDescending?: boolean
}

export interface CreateRolePayload {
  name: string
  description?: string | null
  permissions?: string[]
}

export interface UpdateRolePayload {
  name: string
  description?: string | null
}

export interface PagedResponse<T> {
  items: T[]
  pageNumber: number
  pageSize: number
  totalCount: number
  totalPages: number
}

export interface RolesSummary {
  totalRoles: number
  activeRoles: number
  inactiveRoles: number
  systemRoles: number
}

export interface RoleActivityItem {
  id: string
  action: string
  actorUserId: string | null
  actorDisplayName: string
  actorEmail: string | null
  eventKey: string
  actionKey: string
  eventTitle: string
  actionLabel: string
  outcome: string
  outcomeLabel: string
  createdAt: string
  changes: HistoryChangeItem[]
}
