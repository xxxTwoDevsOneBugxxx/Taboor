using Microsoft.Extensions.Hosting;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces.Billing;

namespace Taboor_Infrastructure.Services.Billing;

public sealed class BillingProofStorage(IHostEnvironment hostEnvironment) : IBillingProofStorage
{
    private const long MaxProofBytes = 10 * 1024 * 1024; // 10 MB

    private static readonly Dictionary<string, string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".webp"] = "image/webp"
    };

    private string BaseDir => Path.Combine(hostEnvironment.ContentRootPath, "App_Data", "BillingProofs");

    public async Task<StoredBillingProof> SaveAsync(
        Guid tenantId,
        Guid paymentId,
        string fileName,
        string contentType,
        Stream content,
        CancellationToken ct = default)
    {
        var ext = Path.GetExtension(fileName ?? string.Empty);
        if (string.IsNullOrWhiteSpace(ext) || !AllowedExtensions.TryGetValue(ext, out var canonicalContentType))
        {
            throw AppException.Validation(new Dictionary<string, string[]>
            {
                ["proof"] = ["Only PDF, PNG, JPG, JPEG, and WEBP proof files are allowed."]
            });
        }

        if (content.CanSeek && content.Length > MaxProofBytes)
        {
            throw AppException.Validation(new Dictionary<string, string[]>
            {
                ["proof"] = ["Proof file size must not exceed 10 MB."]
            });
        }

        // Validate magic-byte file signature before writing anything to disk.
        var header = new byte[12];
        var headerRead = await ReadAtLeastHeaderAsync(content, header, ct);
        if (!HasValidMagicBytes(ext, header.AsSpan(0, headerRead)))
        {
            throw AppException.Validation(new Dictionary<string, string[]>
            {
                ["proof"] = ["Uploaded file content does not match the allowed PDF/image signature."]
            });
        }

        var relativePath = Path.Combine(tenantId.ToString("N"), $"{paymentId:N}{ext.ToLowerInvariant()}");
        var fullPath = ResolveSafePath(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        await using var fs = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.None);
        long total = headerRead;
        await fs.WriteAsync(header.AsMemory(0, headerRead), ct);

        var buffer = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
        {
            total += read;
            if (total > MaxProofBytes)
            {
                fs.Close();
                if (File.Exists(fullPath)) File.Delete(fullPath);
                throw AppException.Validation(new Dictionary<string, string[]>
                {
                    ["proof"] = ["Proof file size must not exceed 10 MB."]
                });
            }
            await fs.WriteAsync(buffer.AsMemory(0, read), ct);
        }

        return new StoredBillingProof(relativePath.Replace('\\', '/'), canonicalContentType, total);
    }

    public Task<(Stream Stream, string ContentType, string DownloadFileName)?> OpenReadAsync(
        string relativePath,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            return Task.FromResult<(Stream, string, string)?>(null);

        var fullPath = ResolveSafePath(relativePath);
        if (!File.Exists(fullPath))
            return Task.FromResult<(Stream, string, string)?>(null);

        var ext = Path.GetExtension(fullPath);
        var contentType = AllowedExtensions.TryGetValue(ext, out var ctValue)
            ? ctValue
            : "application/octet-stream";

        Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Task.FromResult<(Stream, string, string)?>((stream, contentType, Path.GetFileName(fullPath)));
    }

    private string ResolveSafePath(string relativePath)
    {
        var baseFull = Path.GetFullPath(BaseDir);
        var targetFull = Path.GetFullPath(Path.Combine(baseFull, relativePath));
        if (!targetFull.StartsWith(baseFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw AppException.Validation(new Dictionary<string, string[]>
            {
                ["proof"] = ["Invalid proof storage path."]
            });
        }
        return targetFull;
    }

    private static async Task<int> ReadAtLeastHeaderAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), ct);
            if (n == 0) break;
            total += n;
        }
        return total;
    }

    private static bool HasValidMagicBytes(string extension, ReadOnlySpan<byte> header)
    {
        if (header.Length < 4) return false;

        if (extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            // %PDF-
            return header.Length >= 5
                && header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44 && header[3] == 0x46 && header[4] == 0x2D;
        }

        if (extension.Equals(".png", StringComparison.OrdinalIgnoreCase))
        {
            // \x89PNG\r\n\x1A\n
            return header.Length >= 8
                && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
                && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A;
        }

        if (extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) || extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase))
        {
            return header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF;
        }

        if (extension.Equals(".webp", StringComparison.OrdinalIgnoreCase))
        {
            // RIFF....WEBP
            return header.Length >= 12
                && header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F'
                && header[8] == (byte)'W' && header[9] == (byte)'E' && header[10] == (byte)'B' && header[11] == (byte)'P';
        }

        return false;
    }
}
