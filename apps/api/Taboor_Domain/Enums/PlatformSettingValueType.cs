namespace Taboor_Domain.Enums;

/// <summary>
/// Supported strongly typed value representations for centralized platform settings.
/// </summary>
public enum PlatformSettingValueType
{
    String = 1,
    Integer = 2,
    Decimal = 3,
    Boolean = 4,
    Enum = 5,
    Url = 6,
    Email = 7,
    StringList = 8
}
