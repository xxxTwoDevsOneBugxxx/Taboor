using Microsoft.Extensions.Hosting;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Features.Support.Common;
using Taboor_Domain.Entities.Support;

namespace Taboor_Infrastructure.Services.Support;

public sealed class SupportAttachmentStorage(IHostEnvironment hostEnvironment) : ISupportAttachmentStorage
{
    private string RootPath => Path.Combine(hostEnvironment.ContentRootPath, "App_Data", "SupportAttachments");

    private static readonly Dictionary<string, (AttachmentType Type, string[] AllowedMimes)> AllowedExtensions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [".png"] = (AttachmentType.Image, ["image/png"]),
            [".jpg"] = (AttachmentType.Image, ["image/jpeg"]),
            [".jpeg"] = (AttachmentType.Image, ["image/jpeg"]),
            [".gif"] = (AttachmentType.Image, ["image/gif"]),
            [".webp"] = (AttachmentType.Image, ["image/webp"]),
            [".pdf"] = (AttachmentType.Document, ["application/pdf"]),
            [".docx"] = (AttachmentType.Document, ["application/vnd.openxmlformats-officedocument.wordprocessingml.document", "application/octet-stream"]),
            [".xlsx"] = (AttachmentType.Document, ["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "application/octet-stream"]),
            [".mp4"] = (AttachmentType.Video, ["video/mp4"]),
            [".webm"] = (AttachmentType.Video, ["video/webm"]),
            [".mp3"] = (AttachmentType.Audio, ["audio/mpeg", "audio/mp3"]),
            [".wav"] = (AttachmentType.Audio, ["audio/wav", "audio/wave", "audio/x-wav"]),
            [".ogg"] = (AttachmentType.Audio, ["audio/ogg"]),
            [".m4a"] = (AttachmentType.Audio, ["audio/mp4", "audio/x-m4a"])
        };

    public async Task<StoredAttachmentResult> SaveAsync(
        Stream content,
        string fileName,
        string contentType,
        SupportSettings settings,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw AppException.Validation("Attachment filename is required.");
        }

        var safeName = Path.GetFileName(fileName).Trim();
        var ext = Path.GetExtension(safeName).ToLowerInvariant();
        if (string.IsNullOrEmpty(ext) || !AllowedExtensions.TryGetValue(ext, out var spec))
        {
            throw AppException.Validation($"File type '{ext}' is not supported.");
        }

        var normalizedMime = (contentType ?? string.Empty).Split(';')[0].Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(normalizedMime) || !spec.AllowedMimes.Contains(normalizedMime))
        {
            throw AppException.Validation($"Content type '{normalizedMime}' does not match extension '{ext}'.");
        }

        long maxBytes = spec.Type switch
        {
            AttachmentType.Image => settings.MaxImageMb * 1024L * 1024L,
            AttachmentType.Document => settings.MaxDocumentMb * 1024L * 1024L,
            AttachmentType.Video => settings.MaxVideoMb * 1024L * 1024L,
            AttachmentType.Audio => settings.MaxAudioMb * 1024L * 1024L,
            _ => 10 * 1024L * 1024L
        };

        using var ms = new MemoryStream();
        var buffer = new byte[64 * 1024];
        long totalRead = 0;
        int read;
        while ((read = await content.ReadAsync(buffer, ct)) > 0)
        {
            totalRead += read;
            if (totalRead > maxBytes)
            {
                throw AppException.Validation($"Attachment '{safeName}' exceeds the maximum allowed size ({maxBytes / (1024 * 1024)} MB).");
            }
            await ms.WriteAsync(buffer.AsMemory(0, read), ct);
        }

        if (totalRead == 0)
        {
            throw AppException.Validation("Empty attachment files are not allowed.");
        }

        var bytes = ms.ToArray();
        if (!MatchesMagicSignature(ext, bytes))
        {
            throw AppException.Validation($"Attachment '{safeName}' failed content signature verification.");
        }

        var monthFolder = DateTime.UtcNow.ToString("yyyy-MM");
        var storageFile = $"{Guid.NewGuid():N}{ext}";
        var storageKey = $"{monthFolder}/{storageFile}";
        var fullPath = ResolveSafePath(storageKey);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        await File.WriteAllBytesAsync(fullPath, bytes, ct);

        return new StoredAttachmentResult(storageKey, safeName, normalizedMime, spec.Type, totalRead);
    }

    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(storageKey)) return Task.FromResult<Stream?>(null);
        var fullPath = ResolveSafePath(storageKey);
        if (!File.Exists(fullPath)) return Task.FromResult<Stream?>(null);
        Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, useAsync: true);
        return Task.FromResult<Stream?>(stream);
    }

    public Task DeleteAsync(string storageKey, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(storageKey)) return Task.CompletedTask;
        var fullPath = ResolveSafePath(storageKey);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }
        return Task.CompletedTask;
    }

    private string ResolveSafePath(string storageKey)
    {
        var normalized = storageKey.Replace('\\', '/').TrimStart('/');
        if (normalized.Contains("..", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Invalid attachment storage key.");
        }
        var rootFull = Path.GetFullPath(RootPath);
        var combined = Path.GetFullPath(Path.Combine(rootFull, normalized));
        if (!combined.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Attachment path escapes storage root.");
        }
        return combined;
    }

    private static bool MatchesMagicSignature(string ext, byte[] bytes)
    {
        if (bytes.Length < 4) return false;
        return ext switch
        {
            ".png" => bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47,
            ".jpg" or ".jpeg" => bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF,
            ".gif" => bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x38,
            ".webp" => bytes.Length >= 12 && bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
                       bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50,
            ".pdf" => bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46, // %PDF
            ".docx" or ".xlsx" => bytes[0] == 0x50 && bytes[1] == 0x4B && (bytes[2] == 0x03 || bytes[2] == 0x05), // PK OOXML
            ".mp4" or ".m4a" => bytes.Length >= 8 && bytes[4] == 0x66 && bytes[5] == 0x74 && bytes[6] == 0x79 && bytes[7] == 0x70, // ftyp
            ".webm" => bytes[0] == 0x1A && bytes[1] == 0x45 && bytes[2] == 0xDF && bytes[3] == 0xA3,
            ".wav" => bytes.Length >= 12 && bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
                      bytes[8] == 0x57 && bytes[9] == 0x41 && bytes[10] == 0x56 && bytes[11] == 0x45,
            ".ogg" => bytes[0] == 0x4F && bytes[1] == 0x67 && bytes[2] == 0x67 && bytes[3] == 0x53,
            ".mp3" => (bytes[0] == 0x49 && bytes[1] == 0x44 && bytes[2] == 0x33) || (bytes[0] == 0xFF && (bytes[1] & 0xE0) == 0xE0),
            _ => false
        };
    }
}
