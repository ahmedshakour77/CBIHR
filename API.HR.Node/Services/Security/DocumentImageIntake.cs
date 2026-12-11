using System.Text.RegularExpressions;
using API.HR.Node.Options;
using API.HR.Node.Services.Images;
using API.HR.Node.Services.Storage;
using Microsoft.Extensions.Options;

namespace API.HR.Node.Services.Security;

/// <summary>An identity-document image was refused; <see cref="Exception.Message"/> is safe to show.</summary>
public sealed class DocumentImageRejectedException(string message) : Exception(message);

public sealed record StoredDocumentImage(string StorageKey, string ContentType, string Extension, string Sha256Hash);

/// <summary>
/// P0-08: the single entry point for identity-document images received as base64
/// (passport, residence card, national card). Order: bounded decode, malware scan of
/// the original bytes (fail-closed), signature / size / frame / pixel validation,
/// metadata-free re-encode, then private storage under a server-generated key.
/// </summary>
public interface IDocumentImageIntake
{
    /// <param name="base64">Raw base64 or a data: URI.</param>
    /// <param name="storageKeyPrefix">Server-built key WITHOUT extension, e.g. "passports/123/bio_{guid}".
    /// Must never contain client-supplied text.</param>
    /// <exception cref="DocumentImageRejectedException">The image was refused.</exception>
    /// <param name="allowChipJpeg2000">Only for the DG2 face read from an e-document chip
    /// (ICAO 9303 allows JPEG 2000 there): a JPEG 2000 file is stored as received after the
    /// size, signature and malware checks, because it cannot be decoded for re-encoding.</param>
    Task<StoredDocumentImage> SaveAsync(string base64, string storageKeyPrefix, CancellationToken ct = default, bool allowChipJpeg2000 = false);
}

public sealed partial class DocumentImageIntake(
    IImageProcessor imageProcessor,
    IFileMalwareScanner malwareScanner,
    IFileStorageService storage,
    IOptions<ProfilePhotoOptions> options,
    ILogger<DocumentImageIntake> logger) : IDocumentImageIntake
{
    [GeneratedRegex(@"^data:image\/[a-zA-Z0-9.+-]+;base64,", RegexOptions.CultureInvariant)]
    private static partial Regex DataUriPrefix();

    [GeneratedRegex(@"^[A-Za-z0-9_\-/]+$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeKey();

    internal static bool IsJpeg2000(ReadOnlySpan<byte> data) =>
        // JP2 container: 00 00 00 0C 6A 50 20 20 0D 0A 87 0A
        (data.Length >= 12 && data[0] == 0x00 && data[1] == 0x00 && data[2] == 0x00 && data[3] == 0x0C &&
         data[4] == 0x6A && data[5] == 0x50 && data[6] == 0x20 && data[7] == 0x20 &&
         data[8] == 0x0D && data[9] == 0x0A && data[10] == 0x87 && data[11] == 0x0A)
        // Raw J2K codestream: FF 4F FF 51
        || (data.Length >= 4 && data[0] == 0xFF && data[1] == 0x4F && data[2] == 0xFF && data[3] == 0x51);

    public async Task<StoredDocumentImage> SaveAsync(string base64, string storageKeyPrefix, CancellationToken ct = default, bool allowChipJpeg2000 = false)
    {
        if (string.IsNullOrWhiteSpace(storageKeyPrefix) || !SafeKey().IsMatch(storageKeyPrefix) || storageKeyPrefix.Contains(".."))
        {
            throw new ArgumentException("Storage key prefix is not a safe server-generated key.", nameof(storageKeyPrefix));
        }

        var payload = (base64 ?? string.Empty).Trim();
        var prefix = DataUriPrefix().Match(payload);
        if (prefix.Success)
        {
            payload = payload[prefix.Length..];
        }

        // Bound the work before decoding: base64 is 4/3 of the binary size.
        var maxBytes = options.Value.DocumentMaxFileSizeBytes;
        if (payload.Length == 0 || payload.Length > (maxBytes / 3 + 1) * 4 + 4)
        {
            throw new DocumentImageRejectedException(
                $"حجم الصورة غير صالح أو يتجاوز الحد المسموح ({maxBytes / (1024 * 1024)} ميغابايت).");
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(payload);
        }
        catch (FormatException)
        {
            throw new DocumentImageRejectedException("ترميز الصورة (Base64) غير صالح.");
        }

        // Malware scan on what the client sent, before any parsing of its content.
        using (var scanStream = new MemoryStream(bytes, writable: false))
        {
            var scan = await malwareScanner.ScanAsync(scanStream, "document-image.bin", ct);
            if (scan.IsRejected())
            {
                logger.LogWarning("Document image refused by malware policy: {Status} ({Engine}).", scan.Status, scan.EngineName);
                throw new DocumentImageRejectedException("تعذر قبول الصورة: لم تجتز الفحص الأمني.");
            }
        }

        if (allowChipJpeg2000 && IsJpeg2000(bytes))
        {
            var rawHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
            using var raw = new MemoryStream(bytes, writable: false);
            var rawKey = await storage.SaveAsync(raw, storageKeyPrefix + ".jp2", ct);
            return new StoredDocumentImage(rawKey, "image/jp2", ".jp2", rawHash);
        }

        var sanitized = await imageProcessor.SanitizeDocumentImageAsync(bytes, ct);
        if (!sanitized.IsValid || sanitized.Bytes is null)
        {
            throw new DocumentImageRejectedException(sanitized.ErrorMessage ?? "الصورة غير صالحة.");
        }

        var extension = sanitized.ContentType switch
        {
            "image/png" => ".png",
            "image/webp" => ".webp",
            _ => ".jpg"
        };

        using var output = new MemoryStream(sanitized.Bytes, writable: false);
        var key = await storage.SaveAsync(output, storageKeyPrefix + extension, ct);
        return new StoredDocumentImage(key, sanitized.ContentType, extension, sanitized.Sha256Hash);
    }
}
