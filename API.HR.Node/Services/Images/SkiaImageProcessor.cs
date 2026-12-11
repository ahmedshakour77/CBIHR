using System.Security.Cryptography;
using API.HR.Node.Options;
using Microsoft.Extensions.Options;
using SkiaSharp;

namespace API.HR.Node.Services.Images;

/// <summary>
/// Image validation and normalization on SkiaSharp (MIT licence).
/// P0-01: replaces SixLabors.ImageSharp 4.x (Six Labors Split License, commercial
/// licence required above USD 1M revenue; its build-time licence check was bypassed).
/// Behaviour kept: extension allow-list, magic-byte check, size / dimension / pixel
/// ceilings (decode-bomb guard read from the header, before any full decode),
/// metadata stripping by re-encoding, SHA-256 of the normalized image, centre-cropped
/// thumbnail. Added: multi-frame (animated) images are refused.
/// </summary>
public sealed class SkiaImageProcessor(
    IOptions<ProfilePhotoOptions> options,
    ILogger<SkiaImageProcessor> logger)
    : IImageProcessor
{
    private const int JpegWebpQuality = 85;
    private readonly ProfilePhotoOptions _options = options.Value;

    public async Task<ImageValidationResult> ValidateImageAsync(
        Stream stream,
        string fileName,
        string contentType,
        long fileSize,
        CancellationToken cancellationToken = default)
    {
        // 1. Size
        if (fileSize > _options.MaxFileSizeBytes)
        {
            return new ImageValidationResult(
                false,
                $"File size exceeds maximum allowed limit of {_options.MaxFileSizeBytes / (1024 * 1024)} MB.");
        }

        if (fileSize <= 0)
        {
            return new ImageValidationResult(false, "File is empty.");
        }

        // 2. Extension
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (string.IsNullOrEmpty(extension) || !_options.AllowedExtensions.Contains(extension))
        {
            return new ImageValidationResult(
                false,
                $"File extension '{extension}' is not supported. Allowed extensions: {string.Join(", ", _options.AllowedExtensions)}.");
        }

        // 3. Magic bytes
        stream.Position = 0;
        var header = new byte[12];
        var bytesRead = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
        stream.Position = 0;

        if (bytesRead < 12)
        {
            return new ImageValidationResult(false, "File is too small or corrupt.");
        }

        var detectedType = DetectContentTypeFromMagicBytes(header);
        if (string.IsNullOrEmpty(detectedType) || !_options.AllowedContentTypes.Contains(detectedType))
        {
            return new ImageValidationResult(
                false,
                "File header/signature (magic bytes) does not match a valid image format.");
        }

        // 4. Header-only identification: dimensions / frames / decompression-bomb guard
        try
        {
            var data = await ReadAllAsync(stream, cancellationToken);
            stream.Position = 0;

            var info = Identify(data);
            if (info is null)
            {
                return new ImageValidationResult(false, "The provided file is corrupted or not a valid image.");
            }

            var (width, height, frames) = info.Value;
            long pixelCount = (long)width * height;
            if (pixelCount > _options.MaxPixelCount)
            {
                logger.LogWarning("Potential image bomb blocked. Dimensions: {Width}x{Height}, Pixels: {PixelCount}",
                    width, height, pixelCount);
                return new ImageValidationResult(false, "Image dimensions exceed maximum allowable pixel threshold.");
            }

            if (frames > 1)
            {
                return new ImageValidationResult(false, "Animated or multi-frame images are not accepted.");
            }

            if (width < _options.MinDimension || height < _options.MinDimension)
            {
                return new ImageValidationResult(
                    false,
                    $"Image dimensions ({width}x{height}) are smaller than minimum allowed threshold of {_options.MinDimension}x{_options.MinDimension}.");
            }

            if (width > _options.MaxDimension || height > _options.MaxDimension)
            {
                return new ImageValidationResult(
                    false,
                    $"Image dimensions ({width}x{height}) exceed maximum allowed dimension of {_options.MaxDimension}x{_options.MaxDimension}.");
            }

            // Full decode must also succeed (catches truncated / corrupt bodies).
            using (var probe = SKBitmap.Decode(data))
            {
                if (probe is null)
                {
                    return new ImageValidationResult(false, "The provided file is corrupted or not a valid image.");
                }
            }

            return new ImageValidationResult(true, null, width, height, detectedType);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Image decoding failed for an uploaded file.");
            return new ImageValidationResult(false, "The provided file is corrupted or not a valid image.");
        }
    }

    public async Task<ProcessedImageResult> ProcessAndGenerateThumbnailAsync(
        Stream stream,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        stream.Position = 0;
        var data = await ReadAllAsync(stream, cancellationToken);

        using var bitmap = SKBitmap.Decode(data)
            ?? throw new InvalidOperationException("The image could not be decoded.");

        var format = ToSkiaFormat(contentType);

        // Re-encoding from raw pixels drops every metadata block (EXIF incl. GPS, IPTC, XMP).
        var optimizedOriginalBytes = Encode(bitmap, format);
        var sha256Hash = Convert.ToHexString(SHA256.HashData(optimizedOriginalBytes)).ToLowerInvariant();

        using var thumbnail = CropResize(bitmap, _options.ThumbnailWidth, _options.ThumbnailHeight);
        var thumbnailBytes = Encode(thumbnail, format);

        return new ProcessedImageResult(
            optimizedOriginalBytes,
            thumbnailBytes,
            bitmap.Width,
            bitmap.Height,
            contentType,
            sha256Hash);
    }

    public Task<SanitizedImageResult> SanitizeDocumentImageAsync(
        byte[] data,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (data.Length == 0)
        {
            return Task.FromResult(new SanitizedImageResult(false, "الملف فارغ."));
        }

        if (data.Length > _options.DocumentMaxFileSizeBytes)
        {
            return Task.FromResult(new SanitizedImageResult(false,
                $"حجم الصورة يتجاوز الحد المسموح ({_options.DocumentMaxFileSizeBytes / (1024 * 1024)} ميغابايت)."));
        }

        var contentType = data.Length >= 12 ? DetectContentTypeFromMagicBytes(data.AsSpan(0, 12).ToArray()) : null;
        if (contentType is null)
        {
            return Task.FromResult(new SanitizedImageResult(false, "صيغة الصورة غير مدعومة (JPEG أو PNG أو WebP فقط)."));
        }

        try
        {
            var info = Identify(data);
            if (info is null)
            {
                return Task.FromResult(new SanitizedImageResult(false, "تعذر قراءة الصورة."));
            }

            var (width, height, frames) = info.Value;
            if (frames > 1)
            {
                return Task.FromResult(new SanitizedImageResult(false, "الصور المتحركة أو متعددة الإطارات غير مقبولة."));
            }

            if (width < _options.MinDimension || height < _options.MinDimension ||
                width > _options.DocumentMaxDimension || height > _options.DocumentMaxDimension ||
                (long)width * height > _options.DocumentMaxPixelCount)
            {
                logger.LogWarning("Document image rejected by dimension policy: {Width}x{Height}", width, height);
                return Task.FromResult(new SanitizedImageResult(false, "أبعاد الصورة خارج الحدود المسموح بها."));
            }

            using var bitmap = SKBitmap.Decode(data);
            if (bitmap is null)
            {
                return Task.FromResult(new SanitizedImageResult(false, "الصورة تالفة أو غير صالحة."));
            }

            var bytes = Encode(bitmap, ToSkiaFormat(contentType));
            var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            return Task.FromResult(new SanitizedImageResult(true, null, bytes, contentType, bitmap.Width, bitmap.Height, hash));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Document image could not be decoded.");
            return Task.FromResult(new SanitizedImageResult(false, "الصورة تالفة أو غير صالحة."));
        }
    }

    /// <summary>Header-only read: no pixel buffers are allocated.</summary>
    private static (int Width, int Height, int Frames)? Identify(byte[] data)
    {
        using var skData = SKData.CreateCopy(data);
        using var codec = SKCodec.Create(skData);
        if (codec is null)
        {
            return null;
        }

        return (codec.Info.Width, codec.Info.Height, Math.Max(1, codec.FrameCount));
    }

    private static SKBitmap CropResize(SKBitmap source, int targetWidth, int targetHeight)
    {
        // Equivalent of "cover" + centre crop.
        var scale = Math.Max((float)targetWidth / source.Width, (float)targetHeight / source.Height);
        var cropWidth = targetWidth / scale;
        var cropHeight = targetHeight / scale;
        var left = (source.Width - cropWidth) / 2f;
        var top = (source.Height - cropHeight) / 2f;

        var result = new SKBitmap(new SKImageInfo(targetWidth, targetHeight, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(result);
        using var image = SKImage.FromBitmap(source);
        canvas.Clear(SKColors.Transparent);
        canvas.DrawImage(
            image,
            new SKRect(left, top, left + cropWidth, top + cropHeight),
            new SKRect(0, 0, targetWidth, targetHeight),
            new SKSamplingOptions(SKCubicResampler.Mitchell));
        canvas.Flush();
        return result;
    }

    private static byte[] Encode(SKBitmap bitmap, SKEncodedImageFormat format)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(format, format == SKEncodedImageFormat.Png ? 100 : JpegWebpQuality)
            ?? throw new InvalidOperationException("The image could not be re-encoded.");
        return encoded.ToArray();
    }

    private static SKEncodedImageFormat ToSkiaFormat(string contentType) =>
        contentType.ToLowerInvariant() switch
        {
            "image/png" => SKEncodedImageFormat.Png,
            "image/webp" => SKEncodedImageFormat.Webp,
            _ => SKEncodedImageFormat.Jpeg
        };

    private static async Task<byte[]> ReadAllAsync(Stream stream, CancellationToken cancellationToken)
    {
        if (stream is MemoryStream ms && ms.TryGetBuffer(out var segment) && segment.Offset == 0 && segment.Count == ms.Length)
        {
            return segment.ToArray();
        }

        using var copy = new MemoryStream();
        stream.Position = 0;
        await stream.CopyToAsync(copy, cancellationToken);
        return copy.ToArray();
    }

    internal static string? DetectContentTypeFromMagicBytes(byte[] header)
    {
        if (header.Length < 12)
        {
            return null;
        }

        // JPEG: FF D8 FF
        if (header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            return "image/jpeg";
        }

        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
            header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
        {
            return "image/png";
        }

        // WebP: RIFF....WEBP
        if (header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46 &&
            header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50)
        {
            return "image/webp";
        }

        return null;
    }
}
