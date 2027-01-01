using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Roles.Commands.CreateRole;
using Taboor_Application.Features.Roles.Commands.UpdateRole;
using Taboor_Application.Features.Roles.Commands.UpdateRolePermissions;
using Taboor_Application.Resources;
using Taboor_Application.Services;
using Taboor_Domain.Entities;
using Xunit;

namespace Taboor.Tests;

public class RolesDomainAndValidatorsTests
{
    private static PermissionLocalizer CreateLocalizer() => new(new StubPermissionStringLocalizer());

    [Fact]
    public void ApplicationRole_CreateCustom_TrimsValuesAndNormalizesBlankDescription()
    {
        var role = ApplicationRole.CreateCustom("  Support Agent  ", "   ");

        Assert.Equal("Support Agent", role.Name);
        Assert.Null(role.Description);
        Assert.True(role.IsActive);
        Assert.False(role.IsSystemRole);
        Assert.True(role.CreatedAt <= DateTime.UtcNow);
        Assert.Null(role.UpdatedAt);
    }

    [Fact]
    public void ApplicationRole_CreateSystem_SetsSystemFlagAndActive()
    {
        var role = ApplicationRole.CreateSystem("  PlatformAdmin  ", "  Full access  ");

        Assert.Equal("PlatformAdmin", role.Name);
        Assert.Equal("Full access", role.Description);
        Assert.True(role.IsActive);
        Assert.True(role.IsSystemRole);
    }

    [Fact]
    public void ApplicationRole_LifecycleMethods_UpdateStateAndTimestamp()
    {
        var role = ApplicationRole.CreateCustom("Reviewer", "Initial");

        role.UpdateDetails("  Lead Reviewer ", "  Updated desc  ");
        Assert.Equal("Lead Reviewer", role.Name);
        Assert.Equal("Updated desc", role.Description);
        Assert.NotNull(role.UpdatedAt);

        role.Deactivate();
        Assert.False(role.IsActive);

        role.Activate();
        Assert.True(role.IsActive);
    }

    [Fact]
    public void ApplicationRole_MarkAsSystemRole_PreservesExistingDescriptionAndFillsBlank()
    {
        var withDesc = ApplicationRole.CreateCustom("Custom", "Existing description");
        withDesc.Deactivate();
        withDesc.MarkAsSystemRole("Fallback description");

        Assert.True(withDesc.IsSystemRole);
        Assert.True(withDesc.IsActive);
        Assert.Equal("Existing description", withDesc.Description);

        var withoutDesc = ApplicationRole.CreateCustom("Custom2", null);
        withoutDesc.MarkAsSystemRole("  System description  ");
        Assert.Equal("System description", withoutDesc.Description);
    }

    [Fact]
    public void PermissionRegistry_ValidatesPlatformKeysAndRejectsUnknownOrTenantKeys()
    {
        Assert.True(PermissionRegistry.Default.IsValid(Permissions.Roles.View));
        Assert.True(PermissionRegistry.Default.IsPlatformPermission(Permissions.Plans.Create));
        Assert.False(PermissionRegistry.Default.IsValid("Platform.Unknown.Action"));
        Assert.False(PermissionRegistry.Default.IsValid("Tenant.Branches.View"));
        Assert.False(PermissionRegistry.Default.IsValid(""));
        Assert.False(PermissionRegistry.Default.IsPlatformPermission("   "));

        Assert.NotNull(PermissionRegistry.Default.FindByKey(Permissions.Roles.Delete));
        Assert.Null(PermissionRegistry.Default.FindByKey("Platform.NotReal"));
        Assert.NotEmpty(PermissionRegistry.Default.GetGrouped());
    }

    [Theory]
    [InlineData("", "Valid description", false)]
    [InlineData("   ", "Valid description", false)]
    [InlineData("Valid Name", null, true)]
    [InlineData("Valid Name", "Valid description", true)]
    public void CreateRoleValidator_ValidatesNameAndDescriptionRules(
        string name,
        string? description,
        bool expectedValid)
    {
        var validator = new CreateRoleValidator(CreateLocalizer());
        var result = validator.Validate(new CreateRoleCommand(name, description, null));
        Assert.Equal(expectedValid, result.IsValid);
    }

    [Fact]
    public void CreateRoleValidator_RejectsTooLongNameAndDescription_AndAcceptsBoundaryLengths()
    {
        var validator = new CreateRoleValidator(CreateLocalizer());

        var maxValid = validator.Validate(new CreateRoleCommand(new string('A', 100), new string('B', 500), null));
        Assert.True(maxValid.IsValid);

        var nameTooLong = validator.Validate(new CreateRoleCommand(new string('A', 101), null, null));
        Assert.False(nameTooLong.IsValid);

        var descTooLong = validator.Validate(new CreateRoleCommand("Valid", new string('B', 501), null));
        Assert.False(descTooLong.IsValid);
    }

    [Fact]
    public void UpdateRoleValidator_ValidatesRoleIdNameAndDescription()
    {
        var validator = new UpdateRoleValidator(CreateLocalizer());

        Assert.False(validator.Validate(new UpdateRoleCommand("", "Valid", null)).IsValid);
        Assert.False(validator.Validate(new UpdateRoleCommand("role-1", "", null)).IsValid);
        Assert.False(validator.Validate(new UpdateRoleCommand("role-1", new string('A', 101), null)).IsValid);
        Assert.False(validator.Validate(new UpdateRoleCommand("role-1", "Valid", new string('B', 501))).IsValid);
        Assert.True(validator.Validate(new UpdateRoleCommand("role-1", "Valid", "Desc")).IsValid);
    }

    [Fact]
    public void UpdateRolePermissionsValidator_ValidatesRoleIdAndNonNullPermissions()
    {
        var validator = new UpdateRolePermissionsValidator(CreateLocalizer());

        Assert.False(validator.Validate(new UpdateRolePermissionsCommand("", Array.Empty<string>())).IsValid);
        Assert.False(validator.Validate(new UpdateRolePermissionsCommand("role-1", null!)).IsValid);
        Assert.True(validator.Validate(new UpdateRolePermissionsCommand("role-1", Array.Empty<string>())).IsValid);
    }

    private sealed class StubPermissionStringLocalizer : IStringLocalizer<PermissionResources>
    {
        public LocalizedString this[string name] => new(name, name, resourceNotFound: false);
        public LocalizedString this[string name, params object[] arguments] => new(name, name, resourceNotFound: false);
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => Array.Empty<LocalizedString>();
    }
}
