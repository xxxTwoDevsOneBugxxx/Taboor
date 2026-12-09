using System.Buffers.Binary;
using Taboor_Application.Common.Exceptions;

namespace Taboor_API.Services;

/// <summary>
/// Securely validates and stores uploaded company logo images without trusting client MIME types or filenames.
/// </summary>
public static class TenantLogoStorage
{
    public const long MaxFileSizeBytes = 2 * 1024 * 1024; // 2 MB
    public const int MinDimension = 32;
    public const int MaxDimension = 2048;

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".webp"
    };

    public static async Task<string> SaveLogoAsync(
        IFormFile file,
        IWebHostEnvironment env,
        CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            throw AppException.Validation("file", "Logo file is required.");
        }

        if (file.Length > MaxFileSizeBytes)
        {
            throw AppException.Validation("file", "Logo file size must not exceed 2 MB.");
        }

        var ext = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(ext) || !AllowedExtensions.Contains(ext))
        {
            throw AppException.Validation("file", "Only PNG, JPG, and WebP images are supported.");
        }

        await using var stream = file.OpenReadStream();
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();

        if (!TryReadImageInfo(bytes, out var detectedExt, out var width, out var height))
        {
            throw AppException.Validation("file", "Invalid or corrupted image file.");
        }

        if (width < MinDimension || height < MinDimension || width > MaxDimension || height > MaxDimension)
        {
            throw AppException.Validation(
                "file",
                $"Logo dimensions must be between {MinDimension}x{MinDimension} and {MaxDimension}x{MaxDimension} pixels.");
        }

        var webRoot = string.IsNullOrWhiteSpace(env.WebRootPath)
            ? Path.Combine(env.ContentRootPath, "wwwroot")
            : env.WebRootPath;

        var logosDir = Path.Combine(webRoot, "uploads", "logos");
        Directory.CreateDirectory(logosDir);

        var fileName = $"{Guid.NewGuid():N}{detectedExt}";
        var fullPath = Path.Combine(logosDir, fileName);
        await File.WriteAllBytesAsync(fullPath, bytes, ct);

        return $"/uploads/logos/{fileName}";
    }

    public static bool TryReadImageInfo(
        ReadOnlySpan<byte> data,
        out string extension,
        out int width,
        out int height)
    {
        extension = string.Empty;
        width = 0;
        height = 0;

        if (data.Length < 24)
        {
            return false;
        }

        // PNG: 89 50 4E 47 0D 0A 1A 0A + IHDR (16..23)
        if (data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47 &&
            data[4] == 0x0D && data[5] == 0x0A && data[6] == 0x1A && data[7] == 0x0A)
        {
            extension = ".png";
            width = BinaryPrimitives.ReadInt32BigEndian(data.Slice(16, 4));
            height = BinaryPrimitives.ReadInt32BigEndian(data.Slice(20, 4));
            return width > 0 && height > 0;
        }

        // WebP: "RIFF" .... "WEBP"
        if (data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F' &&
            data[8] == 'W' && data[9] == 'E' && data[10] == 'B' && data[11] == 'P' &&
            data.Length >= 30)
        {
            extension = ".webp";
            if (data[12] == 'V' && data[13] == 'P' && data[14] == '8' && data[15] == ' ')
            {
                // VP8 lossy
                width = (BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(26, 2)) & 0x3FFF);
                height = (BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(28, 2)) & 0x3FFF);
                return width > 0 && height > 0;
            }

            if (data[12] == 'V' && data[13] == 'P' && data[14] == '8' && data[15] == 'L')
            {
                // VP8L lossless
                var bits = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(21, 4));
                width = (int)(bits & 0x3FFF) + 1;
                height = (int)((bits >> 14) & 0x3FFF) + 1;
                return width > 0 && height > 0;
            }

            if (data[12] == 'V' && data[13] == 'P' && data[14] == '8' && data[15] == 'X')
            {
                // VP8X extended
                width = 1 + (data[24] | (data[25] << 8) | (data[26] << 16));
                height = 1 + (data[27] | (data[28] << 8) | (data[29] << 16));
                return width > 0 && height > 0;
            }

            return false;
        }

        // JPEG: FF D8 FF ... SOF0/SOF2 marker
        if (data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
        {
            extension = ".jpg";
            var offset = 2;
            while (offset + 4 < data.Length)
            {
                if (data[offset] != 0xFF)
                {
                    offset++;
                    continue;
                }

                var marker = data[offset + 1];
                if (marker == 0xD8 || marker == 0xD9 || marker == 0x00)
                {
                    offset += 2;
                    continue;
                }

                if (offset + 4 > data.Length) break;
                var segmentLength = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset + 2, 2));
                if (segmentLength < 2) break;

                // SOF0..SOF3, SOF5..SOF7, SOF9..SOF11, SOF13..SOF15
                if ((marker >= 0xC0 && marker <= 0xC3) ||
                    (marker >= 0xC5 && marker <= 0xC7) ||
                    (marker >= 0xC9 && marker <= 0xCB) ||
                    (marker >= 0xCD && marker <= 0xCF))
                {
                    if (offset + 9 > data.Length) break;
                    height = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset + 5, 2));
                    width = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset + 7, 2));
                    return width > 0 && height > 0;
                }

                offset += 2 + segmentLength;
            }
        }

        return false;
    }
}
