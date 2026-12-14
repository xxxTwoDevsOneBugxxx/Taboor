namespace Taboor_Application.Features.Settings.Services;

public enum BrandingAssetKind
{
    LightLogo = 1,
    DarkLogo = 2,
    Favicon = 3
}

public sealed record StagedBrandingAssetResult(
    string StagingAssetId,
    string PreviewUrl,
    string FileName,
    string ContentType,
    long SizeBytes,
    int Width,
    int Height);

/// <summary>
/// Secure private-root file storage for Platform Branding assets (light logo, dark logo, favicon).
/// Uses staged uploads so failed saves, discarded edits, or concurrency conflicts never orphan active assets.
/// </summary>
public interface IPlatformBrandingAssetStorage
{
    bool IsStagingReference(string? value);
    bool IsValidAssetIdentifier(string? value);

    Task<StagedBrandingAssetResult> StageAssetAsync(
        BrandingAssetKind kind,
        Stream content,
        string fileName,
        long length,
        CancellationToken ct = default);

    Task<(Stream Stream, string ContentType)?> OpenStagedAssetAsync(
        string stagingAssetId,
        CancellationToken ct = default);

    Task<string> PromoteStagedAssetAsync(
        string stagingAssetId,
        BrandingAssetKind kind,
        CancellationToken ct = default);

    Task<(Stream Stream, string ContentType)?> OpenActiveAssetAsync(
        string assetId,
        CancellationToken ct = default);

    Task DeleteActiveAssetIfExistsAsync(
        string? assetId,
        CancellationToken ct = default);
}
