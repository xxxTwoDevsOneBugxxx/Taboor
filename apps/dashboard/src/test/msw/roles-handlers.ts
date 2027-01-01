import { HttpResponse, http } from 'msw'
import { setupServer } from 'msw/node'
import type {
  PermissionGroup,
  PermissionItem,
  RoleAssignedUser,
  RoleDetail,
  RoleListItem,
} from '#/feature/roles/roles-types'

export const MOCK_PERMISSIONS: PermissionItem[] = [
  {
    key: 'Platform.Roles.View',
    group: 'Roles',
    groupName: 'Role Management',
    displayName: 'View Roles',
    description: 'View platform roles',
  },
  {
    key: 'Platform.Roles.Create',
    group: 'Roles',
    groupName: 'Role Management',
    displayName: 'Create Roles',
    description: 'Create custom roles',
  },
  {
    key: 'Platform.Roles.Edit',
    group: 'Roles',
    groupName: 'Role Management',
    displayName: 'Edit Roles',
    description: 'Edit custom roles',
  },
  {
    key: 'Platform.Roles.Delete',
    group: 'Roles',
    groupName: 'Role Management',
    displayName: 'Delete Roles',
    description: 'Delete inactive unassigned roles',
  },
  {
    key: 'Platform.Roles.Activate',
    group: 'Roles',
    groupName: 'Role Management',
    displayName: 'Activate Roles',
    description: 'Activate inactive roles',
  },
  {
    key: 'Platform.Roles.Deactivate',
    group: 'Roles',
    groupName: 'Role Management',
    displayName: 'Deactivate Roles',
    description: 'Deactivate active roles',
  },
  {
    key: 'Platform.Roles.ManagePermissions',
    group: 'Roles',
    groupName: 'Role Management',
    displayName: 'Manage Permissions',
    description: 'Assign or remove role permissions',
  },
  {
    key: 'Platform.Roles.ViewAssignedUsers',
    group: 'Roles',
    groupName: 'Role Management',
    displayName: 'View Assigned Users',
    description: 'Inspect users assigned to a role',
  },
  {
    key: 'Platform.Plans.View',
    group: 'Plans',
    groupName: 'Plan Management',
    displayName: 'View Plans',
    description: 'View subscription plans',
  },
]

export const MOCK_PERMISSION_GROUPS: PermissionGroup[] = [
  {
    group: 'Roles',
    groupName: 'Role Management',
    permissions: MOCK_PERMISSIONS.filter((p) => p.group === 'Roles'),
  },
  {
    group: 'Plans',
    groupName: 'Plan Management',
    permissions: MOCK_PERMISSIONS.filter((p) => p.group === 'Plans'),
  },
]

const INITIAL_ROLES: RoleDetail[] = [
  {
    id: 'role-admin',
    name: 'PlatformAdmin',
    description: 'Full platform administration access.',
    isActive: true,
    isSystemRole: true,
    assignedUsersCount: 1,
    permissions: MOCK_PERMISSIONS.map((p) => p.key),
    createdAt: '2026-12-01T00:00:00Z',
    updatedAt: null,
  },
  {
    id: 'role-reviewer',
    name: 'Support Reviewer',
    description: 'Reviews platform plans.',
    isActive: true,
    isSystemRole: false,
    assignedUsersCount: 2,
    permissions: ['Platform.Roles.View', 'Platform.Plans.View'],
    createdAt: '2026-12-02T00:00:00Z',
    updatedAt: null,
  },
  {
    id: 'role-inactive',
    name: 'Legacy Auditor',
    description: 'Inactive custom role.',
    isActive: false,
    isSystemRole: false,
    assignedUsersCount: 0,
    permissions: ['Platform.Roles.View'],
    createdAt: '2026-12-03T00:00:00Z',
    updatedAt: null,
  },
]

const INITIAL_USERS: Record<string, RoleAssignedUser[]> = {
  'role-admin': [
    {
      id: 'u-1',
      fullName: 'Taboor Admin',
      email: 'admin@taboor.com',
      isBlocked: false,
      createdAt: '2026-12-01T00:00:00Z',
    },
  ],
  'role-reviewer': [
    {
      id: 'u-2',
      fullName: 'Sara Reviewer',
      email: 'sara@taboor.com',
      isBlocked: false,
      createdAt: '2026-12-02T00:00:00Z',
    },
    {
      id: 'u-3',
      fullName: 'Omar Blocked',
      email: 'omar@taboor.com',
      isBlocked: true,
      createdAt: '2026-12-03T00:00:00Z',
    },
  ],
  'role-inactive': [],
}

let rolesStore: RoleDetail[] = structuredClone(INITIAL_ROLES)
let myPermissionsStore: string[] = MOCK_PERMISSIONS.map((p) => p.key)

export function resetMockRolesStore() {
  rolesStore = structuredClone(INITIAL_ROLES)
  myPermissionsStore = MOCK_PERMISSIONS.map((p) => p.key)
}

export function setMockMyPermissions(permissions: string[]) {
  myPermissionsStore = [...permissions]
}

export function setMockRoles(roles: RoleDetail[]) {
  rolesStore = structuredClone(roles)
}

function toListItem(r: RoleDetail): RoleListItem {
  return {
    id: r.id,
    name: r.name,
    description: r.description,
    isActive: r.isActive,
    isSystemRole: r.isSystemRole,
    assignedUsersCount: r.assignedUsersCount,
    permissionsCount: r.permissions.length,
    createdAt: r.createdAt,
    updatedAt: r.updatedAt,
  }
}

export const rolesHandlers = [
  http.options('*', () => {
    return new HttpResponse(null, { status: 204 })
  }),

  http.get(/\/Auth\/csrf-token(\?|$)/, () => {
    return HttpResponse.json({
      success: true,
      statusCode: 200,
      message: 'OK',
      data: { csrfToken: 'test-csrf-token' },
    })
  }),

  http.get(/\/platform\/permissions\/me(\?|$)/, () => {
    return HttpResponse.json({
      success: true,
      statusCode: 200,
      message: 'OK',
      data: myPermissionsStore,
    })
  }),

  http.get(/\/platform\/roles\/summary(\?|$)/, () => {
    return HttpResponse.json({
      success: true,
      statusCode: 200,
      message: 'OK',
      data: {
        totalRoles: rolesStore.length,
        activeRoles: rolesStore.filter((r) => r.isActive).length,
        inactiveRoles: rolesStore.filter((r) => !r.isActive).length,
        systemRoles: rolesStore.filter((r) => r.isSystemRole).length,
      },
    })
  }),

  http.get(/\/platform\/permissions\/grouped(\?|$)/, () => {
    return HttpResponse.json({
      success: true,
      statusCode: 200,
      message: 'OK',
      data: MOCK_PERMISSION_GROUPS,
    })
  }),

  http.get(/\/platform\/permissions(\?|$)/, ({ request }) => {
    const url = new URL(request.url)
    const grouped = url.searchParams.get('grouped') === 'true'
    return HttpResponse.json({
      success: true,
      statusCode: 200,
      message: 'OK',
      data: grouped ? MOCK_PERMISSION_GROUPS : MOCK_PERMISSIONS,
    })
  }),

  http.get(/\/platform\/roles(\?|$)/, ({ request }) => {
    const url = new URL(request.url)
    const search = url.searchParams.get('search')?.toLowerCase() ?? ''
    const isActiveParam = url.searchParams.get('isActive')
    const isSystemParam = url.searchParams.get('isSystemRole')
    const sortBy = url.searchParams.get('sortBy')
    const sortDescending = url.searchParams.get('sortDescending') === 'true'
    const pageNumber = Number(url.searchParams.get('pageNumber') ?? '1')
    const pageSize = Number(url.searchParams.get('pageSize') ?? '10')

    let filtered = [...rolesStore]
    if (search) {
      filtered = filtered.filter(
        (r) =>
          r.name.toLowerCase().includes(search) ||
          (r.description?.toLowerCase().includes(search) ?? false),
      )
    }
    if (isActiveParam !== null) {
      filtered = filtered.filter((r) => r.isActive === (isActiveParam === 'true'))
    }
    if (isSystemParam !== null) {
      filtered = filtered.filter(
        (r) => r.isSystemRole === (isSystemParam === 'true'),
      )
    }
    if (sortBy === 'name') {
      filtered.sort((a, b) =>
        sortDescending ? b.name.localeCompare(a.name) : a.name.localeCompare(b.name),
      )
    }

    const totalCount = filtered.length
    const start = (pageNumber - 1) * pageSize
    const items = filtered.slice(start, start + pageSize).map(toListItem)

    return HttpResponse.json({
      success: true,
      statusCode: 200,
      message: 'OK',
      data: items,
      pagination: {
        pageNumber,
        pageSize,
        totalCount,
        totalPages: Math.max(1, Math.ceil(totalCount / pageSize)),
        hasPreviousPage: pageNumber > 1,
        hasNextPage: start + pageSize < totalCount,
      },
    })
  }),

  http.get(/\/platform\/roles\/([^/]+)\/users(\?|$)/, ({ params, request }) => {
    const id = String(params[0])
    const url = new URL(request.url)
    const search = url.searchParams.get('search')?.toLowerCase() ?? ''
    const roleUsers = INITIAL_USERS[id] ?? []
    const filtered = search
      ? roleUsers.filter(
          (u) =>
            u.fullName.toLowerCase().includes(search) ||
            u.email.toLowerCase().includes(search),
        )
      : roleUsers

    return HttpResponse.json({
      success: true,
      statusCode: 200,
      message: 'OK',
      data: filtered,
      pagination: {
        pageNumber: 1,
        pageSize: 10,
        totalCount: filtered.length,
        totalPages: 1,
        hasPreviousPage: false,
        hasNextPage: false,
      },
    })
  }),

  http.get(/\/platform\/roles\/([^/?]+)(\?|$)/, ({ params }) => {
    const id = String(params[0])
    const role = rolesStore.find((r) => r.id === id)
    if (!role) {
      return HttpResponse.json(
        { success: false, statusCode: 404, message: 'Role not found' },
        { status: 404 },
      )
    }
    return HttpResponse.json({
      success: true,
      statusCode: 200,
      message: 'OK',
      data: role,
    })
  }),

  http.post(/\/platform\/roles(\?|$)/, async ({ request }) => {
    const body = (await request.json()) as {
      name: string
      description?: string | null
      permissions?: string[]
    }
    const created: RoleDetail = {
      id: `role-${rolesStore.length + 1}`,
      name: body.name.trim(),
      description: body.description?.trim() || null,
      isActive: true,
      isSystemRole: false,
      assignedUsersCount: 0,
      permissions: body.permissions ?? [],
      createdAt: new Date().toISOString(),
      updatedAt: null,
    }
    rolesStore.push(created)
    return HttpResponse.json(
      { success: true, statusCode: 201, message: 'Role created.', data: created },
      { status: 201 },
    )
  }),

  http.put(/\/platform\/roles\/([^/]+)\/permissions(\?|$)/, async ({ params, request }) => {
    const id = String(params[0])
    const role = rolesStore.find((r) => r.id === id)
    if (!role) {
      return HttpResponse.json({ message: 'Not found' }, { status: 404 })
    }
    const body = (await request.json()) as { permissions: string[] }
    role.permissions = [...body.permissions]
    return HttpResponse.json({
      success: true,
      statusCode: 200,
      message: 'Permissions updated.',
      data: role.permissions,
    })
  }),

  http.put(/\/platform\/roles\/([^/?]+)(\?|$)/, async ({ params, request }) => {
    const id = String(params[0])
    const role = rolesStore.find((r) => r.id === id)
    if (!role) {
      return HttpResponse.json({ message: 'Not found' }, { status: 404 })
    }
    const body = (await request.json()) as {
      name: string
      description?: string | null
    }
    role.name = body.name.trim()
    role.description = body.description?.trim() || null
    role.updatedAt = new Date().toISOString()
    return HttpResponse.json({
      success: true,
      statusCode: 200,
      message: 'Role updated.',
      data: role,
    })
  }),

  http.patch(/\/platform\/roles\/([^/]+)\/activate(\?|$)/, ({ params }) => {
    const id = String(params[0])
    const role = rolesStore.find((r) => r.id === id)
    if (role) role.isActive = true
    return HttpResponse.json({
      success: true,
      statusCode: 200,
      message: 'Activated.',
      data: null,
    })
  }),

  http.patch(/\/platform\/roles\/([^/]+)\/deactivate(\?|$)/, ({ params }) => {
    const id = String(params[0])
    const role = rolesStore.find((r) => r.id === id)
    if (role) role.isActive = false
    return HttpResponse.json({
      success: true,
      statusCode: 200,
      message: 'Deactivated.',
      data: null,
    })
  }),

  http.delete(/\/platform\/roles\/([^/?]+)(\?|$)/, ({ params }) => {
    const id = String(params[0])
    rolesStore = rolesStore.filter((r) => r.id !== id)
    return HttpResponse.json({
      success: true,
      statusCode: 200,
      message: 'Deleted.',
      data: null,
    })
  }),
]

export const rolesServer = setupServer(...rolesHandlers)
