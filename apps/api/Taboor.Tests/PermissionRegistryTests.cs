using Taboor_Application.Common.Security;
using Xunit;

namespace Taboor.Tests;

public class PermissionRegistryTests
{
    [Fact]
    public void DefaultRegistry_ContainsUniquePlatformPrefixedPermissions()
    {
        var all = PermissionRegistry.Default.All;
        Assert.NotEmpty(all);
        Assert.All(all, def =>
        {
            Assert.StartsWith(Permissions.PlatformPrefix, def.Key, StringComparison.Ordinal);
            Assert.False(string.IsNullOrWhiteSpace(def.Group));
            Assert.False(string.IsNullOrWhiteSpace(def.TranslationKey));
            Assert.False(string.IsNullOrWhiteSpace(def.GroupTranslationKey));
        });

        Assert.Equal(all.Count, PermissionRegistry.Default.AllKeys.Count);
    }

    [Fact]
    public void Create_RejectsDuplicatePermissionKeys()
    {
        var duplicate = new[]
        {
            new PermissionDefinition("Platform.Test.View", "Test", "Test.View", "Groups.Test"),
            new PermissionDefinition("Platform.Test.View", "Test", "Test.View2", "Groups.Test")
        };

        Assert.Throws<InvalidOperationException>(() => PermissionRegistry.Create(duplicate));
    }

    [Fact]
    public void Create_RejectsNonPlatformPrefixedPermission()
    {
        var invalid = new[]
        {
            new PermissionDefinition("Tenant.Branches.View", "Branches", "Branches.View", "Groups.Branches")
        };

        Assert.Throws<InvalidOperationException>(() => PermissionRegistry.Create(invalid));
    }
}
