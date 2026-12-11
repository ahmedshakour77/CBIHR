namespace API.HR.Node.Services.Images;

public sealed record ImageValidationResult(
    bool IsValid,
    string? ErrorMessage,
    int Width = 0,
    int Height = 0,
    string DetectedContentType = "");

public sealed record ProcessedImageResult(
    byte[] OptimizedOriginalBytes,
    byte[] ThumbnailBytes,
    int Width,
    int Height,
    string ContentType,
    string Sha256Hash);

/// <summary>Result of <see cref="IImageProcessor.SanitizeDocumentImageAsync"/>.</summary>
public sealed record SanitizedImageResult(
    bool IsValid,
    string? ErrorMessage,
    byte[]? Bytes = null,
    string ContentType = "",
    int Width = 0,
    int Height = 0,
    string Sha256Hash = "");

public interface IImageProcessor
{
    Task<ImageValidationResult> ValidateImageAsync(
        Stream stream,
        string fileName,
        string contentType,
        long fileSize,
        CancellationToken cancellationToken = default);

    Task<ProcessedImageResult> ProcessAndGenerateThumbnailAsync(
        Stream stream,
        string contentType,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// P0-08: validates an identity-document image (signature, size, single frame,
    /// pixel/dimension ceilings) and returns a re-encoded copy without any metadata
    /// (EXIF/GPS/XMP/ICC text), in the detected format.
    /// </summary>
    Task<SanitizedImageResult> SanitizeDocumentImageAsync(
        byte[] data,
        CancellationToken cancellationToken = default);
}
