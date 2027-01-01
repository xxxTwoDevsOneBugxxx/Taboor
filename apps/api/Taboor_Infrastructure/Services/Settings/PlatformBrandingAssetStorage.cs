using System.Buffers.Binary;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Resources;

namespace Taboor_Infrastructure.Services.Settings;

/// <summary>
/// Secure App_Data-backed storage for Platform Branding assets with staging,
/// magic-byte image decoding, path-traversal protection, and safe post-commit cleanup.
/// </summary>
public sealed partial class PlatformBrandingAssetStorage : IPlatformBrandingAssetStorage
{
    public const int MaxLogoBytes = 2 * 1024 * 1024;
    public const int MaxFaviconBytes = 512 * 1024;
    public const int MinLogoDimension = 32;
    public const int MaxLogoDimension = 2048;
    public const int MinFaviconDimension = 16;
    public const int MaxFaviconDimension = 512;

    private const string StagingPrefix = "staging:";
    private readonly string _activeRoot;
    private readonly string _stagingRoot;
    private readonly IStringLocalizer<SettingsResources> _localizer;

    public PlatformBrandingAssetStorage(
        IHostEnvironment hostEnvironment,
        IConfiguration configuration,
        IStringLocalizer<SettingsResources> localizer)
    {
        _localizer = localizer;
        var configuredRoot = configuration["PlatformBranding:StoragePath"];
        var baseRoot = !string.IsNullOrWhiteSpace(configuredRoot)
            ? configuredRoot.Trim()
            : Path.Combine(hostEnvironment.ContentRootPath, "App_Data", "PlatformBranding");

        _activeRoot = Path.GetFullPath(Path.Combine(baseRoot, "active"));
        _stagingRoot = Path.GetFullPath(Path.Combine(baseRoot, "_staging"));
    }

    public bool IsStagingReference(string? value)
        => !string.IsNullOrWhiteSpace(value) &&
           value.Trim().StartsWith(StagingPrefix, StringComparison.OrdinalIgnoreCase);

    public bool IsValidAssetIdentifier(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        if (trimmed.StartsWith(StagingPrefix, StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[StagingPrefix.Length..];
        }

        return SafeAssetIdRegex().IsMatch(trimmed);
    }

    public async Task<StagedBrandingAssetResult> StageAssetAsync(
        BrandingAssetKind kind,
        Stream content,
        string fileName,
        long length,
        CancellationToken ct = default)
    {
        if (length <= 0)
        {
            throw AppException.Validation("file", _localizer["Assets.EmptyFile"]);
        }

        var maxBytes = kind == BrandingAssetKind.Favicon ? MaxFaviconBytes : MaxLogoBytes;
        if (length > maxBytes)
        {
            throw AppException.Validation("file", _localizer["Assets.FileTooLarge", maxBytes / 1024]);
        }

        var rawExt = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        if (rawExt == ".svg")
        {
            throw AppException.Validation("file", _localizer["Assets.SvgNotAllowed"]);
        }

        if (!IsAllowedExtension(kind, rawExt))
        {
            throw AppException.Validation("file", _localizer["Assets.UnsupportedFileType"]);
        }

        using var ms = new MemoryStream();
        await content.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();

        if (bytes.Length == 0 || bytes.Length > maxBytes)
        {
            throw AppException.Validation("file", _localizer["Assets.FileTooLarge", maxBytes / 1024]);
        }

        if (!TryDecodeImage(bytes, kind == BrandingAssetKind.Favicon, out var detectedExt, out var contentType, out var width, out var height))
        {
            throw AppException.Validation("file", _localizer["Assets.InvalidImageContent"]);
        }

        var minDim = kind == BrandingAssetKind.Favicon ? MinFaviconDimension : MinLogoDimension;
        var maxDim = kind == BrandingAssetKind.Favicon ? MaxFaviconDimension : MaxLogoDimension;
        if (width < minDim || height < minDim || width > maxDim || height > maxDim)
        {
            throw AppException.Validation("file", _localizer["Assets.InvalidDimensions", minDim, maxDim]);
        }

        Directory.CreateDirectory(_stagingRoot);
        PruneExpiredStagingFiles();

        var kindPrefix = kind switch
        {
            BrandingAssetKind.LightLogo => "light-logo",
            BrandingAssetKind.DarkLogo => "dark-logo",
            BrandingAssetKind.Favicon => "favicon",
            _ => "asset"
        };

        var stagingFileName = $"{kindPrefix}-{Guid.NewGuid():N}{detectedExt}";
        var fullPath = ResolveSafePath(_stagingRoot, stagingFileName);
        await File.WriteAllBytesAsync(fullPath, bytes, ct);

        return new StagedBrandingAssetResult(
            StagingAssetId: $"{StagingPrefix}{stagingFileName}",
            PreviewUrl: $"/api/platform/settings/general/assets/staging/{Uri.EscapeDataString(stagingFileName)}",
            FileName: stagingFileName,
            ContentType: contentType,
            SizeBytes: bytes.Length,
            Width: width,
            Height: height);
    }

    public Task<(Stream Stream, string ContentType)?> OpenStagedAssetAsync(string stagingAssetId, CancellationToken ct = default)
        => OpenFileInternalAsync(_stagingRoot, StripStagingPrefix(stagingAssetId));

    public async Task<string> PromoteStagedAssetAsync(string stagingAssetId, BrandingAssetKind kind, CancellationToken ct = default)
    {
        var cleanStaged = StripStagingPrefix(stagingAssetId);
        if (!SafeAssetIdRegex().IsMatch(cleanStaged))
        {
            throw AppException.Validation("asset", _localizer["Assets.InvalidAssetReference"]);
        }

        var sourcePath = ResolveSafePath(_stagingRoot, cleanStaged);
        if (!File.Exists(sourcePath))
        {
            throw AppException.Validation("asset", _localizer["Assets.StagedAssetExpired"]);
        }

        var ext = Path.GetExtension(cleanStaged).ToLowerInvariant();
        if (!IsAllowedExtension(kind, ext))
        {
            throw AppException.Validation("asset", _localizer["Assets.UnsupportedFileType"]);
        }

        Directory.CreateDirectory(_activeRoot);
        var activeFileName = $"{kind.ToString().ToLowerInvariant()}-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}{ext}";
        var targetPath = ResolveSafePath(_activeRoot, activeFileName);

        await using (var src = File.OpenRead(sourcePath))
        await using (var dst = File.Create(targetPath))
        {
            await src.CopyToAsync(dst, ct);
        }

        try
        {
            File.Delete(sourcePath);
        }
        catch
        {
            // Staging cleanup is best-effort after active asset is safely promoted.
        }

        return activeFileName;
    }

    public Task<(Stream Stream, string ContentType)?> OpenActiveAssetAsync(string assetId, CancellationToken ct = default)
        => OpenFileInternalAsync(_activeRoot, assetId);

    public Task DeleteActiveAssetIfExistsAsync(string? assetId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(assetId) || !SafeAssetIdRegex().IsMatch(assetId.Trim()))
        {
            return Task.CompletedTask;
        }

        var path = ResolveSafePath(_activeRoot, assetId.Trim());
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private Task<(Stream Stream, string ContentType)?> OpenFileInternalAsync(string root, string id)
    {
        if (string.IsNullOrWhiteSpace(id) || !SafeAssetIdRegex().IsMatch(id.Trim()))
        {
            return Task.FromResult<(Stream, string)?>(null);
        }

        var fullPath = ResolveSafePath(root, id.Trim());
        if (!File.Exists(fullPath))
        {
            return Task.FromResult<(Stream, string)?>(null);
        }

        var contentType = Path.GetExtension(fullPath).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".ico" => "image/x-icon",
            _ => "application/octet-stream"
        };

        Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Task.FromResult<(Stream, string)?>(new(stream, contentType));
    }

    private void PruneExpiredStagingFiles()
    {
        try
        {
            var cutoff = DateTime.UtcNow.AddHours(-24);
            foreach (var file in Directory.EnumerateFiles(_stagingRoot))
            {
                if (File.GetCreationTimeUtc(file) < cutoff)
                {
                    File.Delete(file);
                }
            }
        }
        catch
        {
            // Non-critical housekeeping
        }
    }

    private static string StripStagingPrefix(string raw)
    {
        var trimmed = (raw ?? string.Empty).Trim();
        return trimmed.StartsWith(StagingPrefix, StringComparison.OrdinalIgnoreCase)
            ? trimmed[StagingPrefix.Length..]
            : trimmed;
    }

    private static string ResolveSafePath(string root, string fileName)
    {
        var rootWithSep = root.EndsWith(Path.DirectorySeparatorChar)
            ? root
            : root + Path.DirectorySeparatorChar;
        var combined = Path.GetFullPath(Path.Combine(root, fileName));
        if (!combined.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("Invalid asset path.");
        }

        return combined;
    }

    private static bool IsAllowedExtension(BrandingAssetKind kind, string ext)
        => kind == BrandingAssetKind.Favicon
            ? ext is ".png" or ".webp" or ".ico"
            : ext is ".png" or ".webp";

    public static bool TryDecodeImage(
        ReadOnlySpan<byte> data,
        bool allowIco,
        out string extension,
        out string contentType,
        out int width,
        out int height)
    {
        extension = string.Empty;
        contentType = string.Empty;
        width = 0;
        height = 0;

        // PNG: 89 50 4E 47 0D 0A 1A 0A + IHDR
        if (data.Length >= 24 &&
            data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47 &&
            data[4] == 0x0D && data[5] == 0x0A && data[6] == 0x1A && data[7] == 0x0A &&
            data[12] == (byte)'I' && data[13] == (byte)'H' && data[14] == (byte)'D' && data[15] == (byte)'R')
        {
            width = BinaryPrimitives.ReadInt32BigEndian(data.Slice(16, 4));
            height = BinaryPrimitives.ReadInt32BigEndian(data.Slice(20, 4));
            extension = ".png";
            contentType = "image/png";
            return width > 0 && height > 0;
        }

        // WebP: RIFF....WEBP
        if (data.Length >= 30 &&
            data[0] == (byte)'R' && data[1] == (byte)'I' && data[2] == (byte)'F' && data[3] == (byte)'F' &&
            data[8] == (byte)'W' && data[9] == (byte)'E' && data[10] == (byte)'B' && data[11] == (byte)'P')
        {
            if (data[12] == (byte)'V' && data[13] == (byte)'P' && data[14] == (byte)'8' && data[15] == (byte)' ' && data.Length >= 30)
            {
                width = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(26, 2)) & 0x3FFF;
                height = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(28, 2)) & 0x3FFF;
                extension = ".webp";
                contentType = "image/webp";
                return width > 0 && height > 0;
            }

            if (data[12] == (byte)'V' && data[13] == (byte)'P' && data[14] == (byte)'8' && data[15] == (byte)'L' && data.Length >= 25)
            {
                var bits = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(21, 4));
                width = (int)((bits & 0x3FFF) + 1);
                height = (int)(((bits >> 14) & 0x3FFF) + 1);
                extension = ".webp";
                contentType = "image/webp";
                return width > 0 && height > 0;
            }

            if (data[12] == (byte)'V' && data[13] == (byte)'P' && data[14] == (byte)'8' && data[15] == (byte)'X' && data.Length >= 30)
            {
                width = 1 + (data[24] | (data[25] << 8) | (data[26] << 16));
                height = 1 + (data[27] | (data[28] << 8) | (data[29] << 16));
                extension = ".webp";
                contentType = "image/webp";
                return width > 0 && height > 0;
            }
        }

        // ICO: 00 00 01 00 (1=icon) + image count >= 1
        if (allowIco && data.Length >= 22 &&
            data[0] == 0x00 && data[1] == 0x00 && data[2] == 0x01 && data[3] == 0x00)
        {
            var count = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(4, 2));
            if (count >= 1)
            {
                width = data[6] == 0 ? 256 : data[6];
                height = data[7] == 0 ? 256 : data[7];
                extension = ".ico";
                contentType = "image/x-icon";
                return width > 0 && height > 0;
            }
        }

        return false;
    }

    [GeneratedRegex(@"^[a-zA-Z0-9._-]+$")]
    private static partial Regex SafeAssetIdRegex();
}
