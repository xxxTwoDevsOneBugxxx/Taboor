namespace Taboor_Application.Common.Security;

/// <summary>
/// Stable machine-readable error codes for role and permission management operations.
/// </summary>
public static class RoleErrorCodes
{
    public const string RoleNotFound = "ROLE_NOT_FOUND";
    public const string RoleNameAlreadyExists = "ROLE_NAME_ALREADY_EXISTS";
    public const string SystemRoleProtected = "SYSTEM_ROLE_PROTECTED";
    public const string RoleAlreadyActive = "ROLE_ALREADY_ACTIVE";
    public const string RoleAlreadyInactive = "ROLE_ALREADY_INACTIVE";
    public const string RoleDeleteMustBeInactive = "ROLE_DELETE_MUST_BE_INACTIVE";
    public const string RoleDeleteHasAssignedUsers = "ROLE_DELETE_HAS_ASSIGNED_USERS";
    public const string InvalidPermission = "INVALID_PERMISSION";
    public const string TenantPermissionForbidden = "TENANT_PERMISSION_FORBIDDEN";
    public const string DuplicatePermission = "DUPLICATE_PERMISSION";
    public const string PrivilegeEscalationDenied = "PRIVILEGE_ESCALATION_DENIED";
    public const string LastAdminLockout = "LAST_ADMIN_LOCKOUT";
    public const string RoleOperationFailed = "ROLE_OPERATION_FAILED";
    public const string RoleNameReserved = "ROLE_NAME_RESERVED";
}
