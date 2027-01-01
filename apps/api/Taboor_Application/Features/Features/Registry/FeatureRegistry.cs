using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Features.Registry;

public interface IFeatureRegistry
{
    IReadOnlyList<FeatureDefinition> All { get; }
    IReadOnlySet<string> AllKeys { get; }
    bool IsValid(string? key);
    FeatureDefinition? FindByKey(string? key);
    IReadOnlyList<string> GetDirectDependencies(string key);
    IReadOnlyList<string> GetTransitiveDependencies(string key);
    IReadOnlyList<string> GetDirectDependents(string key);
    IReadOnlyList<string> GetTransitiveDependents(string key);
    IReadOnlyList<string> ValidatePlanEntitlements(IEnumerable<string> featureKeys);
}

/// <summary>
/// Authoritative developer-controlled registry of Taboor's configurable features.
/// Validates duplicate keys, unknown dependencies, dependency cycles, and scope combinations on startup.
/// </summary>
public sealed class FeatureRegistry : IFeatureRegistry
{
    public static FeatureRegistry Default { get; } = Create(BuildDefaultDefinitions());

    private readonly IReadOnlyDictionary<string, FeatureDefinition> _byKey;

    public IReadOnlyList<FeatureDefinition> All { get; }
    public IReadOnlySet<string> AllKeys { get; }

    private FeatureRegistry(IReadOnlyList<FeatureDefinition> definitions)
    {
        var map = new Dictionary<string, FeatureDefinition>(StringComparer.OrdinalIgnoreCase);

        foreach (var def in definitions)
        {
            if (string.IsNullOrWhiteSpace(def.Key) || !def.Key.StartsWith(FeatureKeys.Prefix, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Invalid feature key '{def.Key}'. Feature keys must start with '{FeatureKeys.Prefix}'.");
            }

            if (string.IsNullOrWhiteSpace(def.Category))
            {
                throw new InvalidOperationException($"Feature '{def.Key}' must declare a category.");
            }

            if (def.SupportsBranchOverride && !def.SupportsTenantOverride)
            {
                throw new InvalidOperationException($"Feature '{def.Key}' cannot support branch overrides without tenant override support.");
            }

            if (!map.TryAdd(def.Key, def))
            {
                throw new InvalidOperationException($"Duplicate feature key '{def.Key}' in FeatureRegistry.");
            }
        }

        // Validate dependency existence
        foreach (var def in definitions)
        {
            foreach (var dep in def.Dependencies)
            {
                if (string.Equals(dep, def.Key, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"Feature '{def.Key}' cannot depend on itself.");
                }

                if (!map.ContainsKey(dep))
                {
                    throw new InvalidOperationException($"Feature '{def.Key}' declares unknown dependency '{dep}'.");
                }
            }
        }

        // Detect dependency cycles using 3-color DFS
        var state = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); // 0=unvisited, 1=visiting, 2=visited
        foreach (var def in definitions)
        {
            DetectCycle(def.Key, map, state);
        }

        All = definitions.ToList();
        _byKey = map;
        AllKeys = new HashSet<string>(map.Keys, StringComparer.OrdinalIgnoreCase);
    }

    public static FeatureRegistry Create(IEnumerable<FeatureDefinition> definitions)
        => new(definitions.ToList());

    public bool IsValid(string? key)
        => !string.IsNullOrWhiteSpace(key) && _byKey.ContainsKey(key.Trim());

    public FeatureDefinition? FindByKey(string? key)
        => string.IsNullOrWhiteSpace(key) ? null : _byKey.GetValueOrDefault(key.Trim());

    public IReadOnlyList<string> GetDirectDependencies(string key)
        => FindByKey(key)?.Dependencies ?? [];

    public IReadOnlyList<string> GetTransitiveDependencies(string key)
    {
        var result = new List<string>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        CollectDependencies(key, visited, result);
        return result;
    }

    public IReadOnlyList<string> GetDirectDependents(string key)
        => All.Where(f => f.Dependencies.Contains(key, StringComparer.OrdinalIgnoreCase))
            .Select(f => f.Key)
            .ToList();

    public IReadOnlyList<string> GetTransitiveDependents(string key)
    {
        var result = new List<string>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { key };
        var queue = new Queue<string>();
        queue.Enqueue(key);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var dep in GetDirectDependents(current))
            {
                if (visited.Add(dep))
                {
                    result.Add(dep);
                    queue.Enqueue(dep);
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Validates a set of feature keys intended for plan entitlements.
    /// Returns a list of human-readable/localized validation error messages (empty if valid).
    /// </summary>
    public IReadOnlyList<string> ValidatePlanEntitlements(IEnumerable<string> featureKeys)
    {
        var errors = new List<string>();
        var normalized = featureKeys
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(k => k.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var set = new HashSet<string>(normalized, StringComparer.OrdinalIgnoreCase);

        foreach (var key in normalized)
        {
            var def = FindByKey(key);
            if (def is null)
            {
                errors.Add($"Unknown feature key '{key}'.");
                continue;
            }

            if (!def.SupportsPlanEntitlement)
            {
                errors.Add($"Feature '{def.Key}' does not support plan entitlements.");
            }

            if (!def.IsEligibleForNewCommercialGrant)
            {
                errors.Add($"Feature '{def.Key}' has lifecycle '{def.LifecycleStatus}' and cannot be added to a plan.");
            }

            foreach (var dep in def.Dependencies)
            {
                if (!set.Contains(dep))
                {
                    errors.Add($"Feature '{def.Key}' requires prerequisite feature '{dep}'.");
                }
            }
        }

        return errors;
    }

    private void CollectDependencies(string key, HashSet<string> visited, List<string> result)
    {
        var def = FindByKey(key);
        if (def is null) return;

        foreach (var dep in def.Dependencies)
        {
            if (visited.Add(dep))
            {
                result.Add(dep);
                CollectDependencies(dep, visited, result);
            }
        }
    }

    private static void DetectCycle(
        string key,
        IReadOnlyDictionary<string, FeatureDefinition> map,
        Dictionary<string, int> state)
    {
        var current = state.GetValueOrDefault(key, 0);
        if (current == 2) return;
        if (current == 1)
        {
            throw new InvalidOperationException($"Circular feature dependency detected involving '{key}'.");
        }

        state[key] = 1;
        foreach (var dep in map[key].Dependencies)
        {
            DetectCycle(dep, map, state);
        }
        state[key] = 2;
    }

    private static IReadOnlyList<FeatureDefinition> BuildDefaultDefinitions()
    {
        static FeatureDefinition Def(
            string key,
            string category,
            FeatureLifecycleStatus status,
            bool supportsPlan,
            bool supportsTenant,
            bool supportsBranch,
            bool supportsRestricted,
            bool defaultGlobalEnabled,
            params string[] deps)
        {
            var shortKey = key[FeatureKeys.Prefix.Length..];
            return new FeatureDefinition(
                Key: key,
                Category: category,
                LifecycleStatus: status,
                SupportsPlanEntitlement: supportsPlan,
                SupportsTenantOverride: supportsTenant,
                SupportsBranchOverride: supportsBranch,
                SupportsRestrictedMode: supportsRestricted,
                Dependencies: deps,
                NameResourceKey: $"Features.{shortKey}.Name",
                DescriptionResourceKey: $"Features.{shortKey}.Description",
                CategoryResourceKey: $"Categories.{category}",
                DefaultGlobalEnabled: defaultGlobalEnabled);
        }

        return
        [
            // Implemented & Available in apps/api (already released)
            Def(FeatureKeys.BranchManagement, FeatureCategories.Operations, FeatureLifecycleStatus.Available,
                supportsPlan: true, supportsTenant: true, supportsBranch: false, supportsRestricted: true, defaultGlobalEnabled: true),
            Def(FeatureKeys.ServiceManagement, FeatureCategories.Operations, FeatureLifecycleStatus.Available,
                supportsPlan: true, supportsTenant: true, supportsBranch: true, supportsRestricted: true, defaultGlobalEnabled: true),
            Def(FeatureKeys.CustomBranding, FeatureCategories.Branding, FeatureLifecycleStatus.Available,
                supportsPlan: true, supportsTenant: true, supportsBranch: false, supportsRestricted: true, defaultGlobalEnabled: true),

            // Planned (not yet implemented in apps/api; also disabled by default until explicitly released)
            Def(FeatureKeys.StaffManagement, FeatureCategories.Operations, FeatureLifecycleStatus.Planned,
                supportsPlan: true, supportsTenant: true, supportsBranch: false, supportsRestricted: true, defaultGlobalEnabled: false),
            Def(FeatureKeys.QueueManagement, FeatureCategories.Operations, FeatureLifecycleStatus.Planned,
                supportsPlan: true, supportsTenant: true, supportsBranch: true, supportsRestricted: true, defaultGlobalEnabled: false,
                FeatureKeys.BranchManagement, FeatureKeys.ServiceManagement),
            Def(FeatureKeys.AppointmentManagement, FeatureCategories.Scheduling, FeatureLifecycleStatus.Planned,
                supportsPlan: true, supportsTenant: true, supportsBranch: true, supportsRestricted: true, defaultGlobalEnabled: false,
                FeatureKeys.BranchManagement, FeatureKeys.ServiceManagement),
            Def(FeatureKeys.OnlineBooking, FeatureCategories.Scheduling, FeatureLifecycleStatus.Planned,
                supportsPlan: true, supportsTenant: true, supportsBranch: true, supportsRestricted: true, defaultGlobalEnabled: false,
                FeatureKeys.AppointmentManagement),
            Def(FeatureKeys.PushNotifications, FeatureCategories.Communications, FeatureLifecycleStatus.Planned,
                supportsPlan: true, supportsTenant: true, supportsBranch: true, supportsRestricted: false, defaultGlobalEnabled: false),
            Def(FeatureKeys.SmsNotifications, FeatureCategories.Communications, FeatureLifecycleStatus.Planned,
                supportsPlan: true, supportsTenant: true, supportsBranch: true, supportsRestricted: false, defaultGlobalEnabled: false,
                FeatureKeys.AppointmentManagement),
            Def(FeatureKeys.AdvancedReports, FeatureCategories.Analytics, FeatureLifecycleStatus.Planned,
                supportsPlan: true, supportsTenant: true, supportsBranch: false, supportsRestricted: true, defaultGlobalEnabled: false),
            Def(FeatureKeys.AiAssistant, FeatureCategories.Integrations, FeatureLifecycleStatus.Planned,
                supportsPlan: true, supportsTenant: true, supportsBranch: false, supportsRestricted: false, defaultGlobalEnabled: false),
            Def(FeatureKeys.DesktopApplication, FeatureCategories.Integrations, FeatureLifecycleStatus.Planned,
                supportsPlan: true, supportsTenant: true, supportsBranch: false, supportsRestricted: true, defaultGlobalEnabled: false,
                FeatureKeys.QueueManagement)
        ];
    }
}
