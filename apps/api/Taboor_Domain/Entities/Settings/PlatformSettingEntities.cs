using Taboor_Domain.Enums;

namespace Taboor_Domain.Entities.Settings;

/// <summary>
/// Represents the persisted version, optimistic concurrency token, and audit metadata
/// for an independent Platform Settings section.
/// </summary>
public class PlatformSettingSection
{
    public string SectionKey { get; private set; } = null!;
    public long Version { get; private set; } = 1;
    public string ConcurrencyStamp { get; private set; } = null!;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public string? UpdatedByUserId { get; private set; }
    public string? UpdatedByDisplayName { get; private set; }

    public ICollection<PlatformSettingEntry> Entries { get; private set; } = new List<PlatformSettingEntry>();

    private PlatformSettingSection() { }

    public static PlatformSettingSection Create(
        string sectionKey,
        string? updatedByUserId,
        string? updatedByDisplayName,
        DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(sectionKey))
        {
            throw new ArgumentException("Section key cannot be empty.", nameof(sectionKey));
        }

        return new PlatformSettingSection
        {
            SectionKey = sectionKey.Trim(),
            Version = 1,
            ConcurrencyStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
            UpdatedByUserId = string.IsNullOrWhiteSpace(updatedByUserId) ? null : updatedByUserId.Trim(),
            UpdatedByDisplayName = string.IsNullOrWhiteSpace(updatedByDisplayName) ? null : updatedByDisplayName.Trim()
        };
    }

    public void MarkUpdated(
        string? updatedByUserId,
        string? updatedByDisplayName,
        DateTime utcNow)
    {
        Version++;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
        UpdatedAtUtc = utcNow;
        UpdatedByUserId = string.IsNullOrWhiteSpace(updatedByUserId) ? null : updatedByUserId.Trim();
        UpdatedByDisplayName = string.IsNullOrWhiteSpace(updatedByDisplayName) ? null : updatedByDisplayName.Trim();
    }
}

/// <summary>
/// Represents a persisted override for an individual code-registered platform setting.
/// When a setting is restored to its code-defined default, its override row is removed.
/// </summary>
public class PlatformSettingEntry
{
    public string SettingKey { get; private set; } = null!;
    public string SectionKey { get; private set; } = null!;
    public PlatformSettingValueType ValueType { get; private set; }
    public string SerializedValue { get; private set; } = null!;
    public long Version { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public string? UpdatedByUserId { get; private set; }
    public string? UpdatedByDisplayName { get; private set; }

    public PlatformSettingSection Section { get; private set; } = null!;

    private PlatformSettingEntry() { }

    public static PlatformSettingEntry Create(
        string settingKey,
        string sectionKey,
        PlatformSettingValueType valueType,
        string serializedValue,
        long sectionVersion,
        string? updatedByUserId,
        string? updatedByDisplayName,
        DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(settingKey))
        {
            throw new ArgumentException("Setting key cannot be empty.", nameof(settingKey));
        }

        if (string.IsNullOrWhiteSpace(sectionKey))
        {
            throw new ArgumentException("Section key cannot be empty.", nameof(sectionKey));
        }

        return new PlatformSettingEntry
        {
            SettingKey = settingKey.Trim(),
            SectionKey = sectionKey.Trim(),
            ValueType = valueType,
            SerializedValue = serializedValue ?? string.Empty,
            Version = sectionVersion,
            UpdatedAtUtc = utcNow,
            UpdatedByUserId = string.IsNullOrWhiteSpace(updatedByUserId) ? null : updatedByUserId.Trim(),
            UpdatedByDisplayName = string.IsNullOrWhiteSpace(updatedByDisplayName) ? null : updatedByDisplayName.Trim()
        };
    }

    public void UpdateValue(
        string serializedValue,
        PlatformSettingValueType valueType,
        long sectionVersion,
        string? updatedByUserId,
        string? updatedByDisplayName,
        DateTime utcNow)
    {
        ValueType = valueType;
        SerializedValue = serializedValue ?? string.Empty;
        Version = sectionVersion;
        UpdatedAtUtc = utcNow;
        UpdatedByUserId = string.IsNullOrWhiteSpace(updatedByUserId) ? null : updatedByUserId.Trim();
        UpdatedByDisplayName = string.IsNullOrWhiteSpace(updatedByDisplayName) ? null : updatedByDisplayName.Trim();
    }
}
