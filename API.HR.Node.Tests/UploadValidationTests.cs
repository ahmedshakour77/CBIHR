using System.IO;
using System.Text;
using API.HR.Node.Options;
using API.HR.Node.Services.Images;
using API.HR.Node.Services.Security;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using SkiaSharp;
using Xunit;

namespace API.HR.Node.Tests;

public sealed class UploadValidationTests
{
    private readonly SkiaImageProcessor _processor;
    private readonly ProfilePhotoOptions _options;

    public UploadValidationTests()
    {
        _options = new ProfilePhotoOptions
        {
            MaxFileSizeBytes = 5 * 1024 * 1024,
            MinDimension = 50,
            MaxDimension = 4096,
            MaxPixelCount = 25_000_000,
            AllowedContentTypes = ["image/jpeg", "image/png", "image/webp"],
            AllowedExtensions = [".jpg", ".jpeg", ".png", ".webp"]
        };

        var optionsMock = new Mock<IOptions<ProfilePhotoOptions>>();
        optionsMock.Setup(o => o.Value).Returns(_options);

        var loggerMock = new Mock<ILogger<SkiaImageProcessor>>();
        _processor = new SkiaImageProcessor(optionsMock.Object, loggerMock.Object);
    }

    [Fact]
    public async Task ValidateImage_ValidJpeg_ShouldSucceed()
    {
        using var stream = CreateSampleImageStream("jpeg", 200, 200);

        var result = await _processor.ValidateImageAsync(stream, "photo.jpg", "image/jpeg", stream.Length);

        result.IsValid.Should().BeTrue();
        result.DetectedContentType.Should().Be("image/jpeg");
        result.Width.Should().Be(200);
        result.Height.Should().Be(200);
    }

    [Fact]
    public async Task ValidateImage_ValidPng_ShouldSucceed()
    {
        using var stream = CreateSampleImageStream("png", 150, 150);

        var result = await _processor.ValidateImageAsync(stream, "photo.png", "image/png", stream.Length);

        result.IsValid.Should().BeTrue();
        result.DetectedContentType.Should().Be("image/png");
    }

    [Fact]
    public async Task ValidateImage_ValidWebp_ShouldSucceed()
    {
        using var stream = CreateSampleImageStream("webp", 180, 180);

        var result = await _processor.ValidateImageAsync(stream, "photo.webp", "image/webp", stream.Length);

        result.IsValid.Should().BeTrue();
        result.DetectedContentType.Should().Be("image/webp");
    }

    [Fact]
    public async Task ValidateImage_OversizedFile_ShouldFail()
    {
        using var stream = new MemoryStream(new byte[100]);

        var result = await _processor.ValidateImageAsync(stream, "big.jpg", "image/jpeg", _options.MaxFileSizeBytes + 1);

        result.IsValid.Should().BeFalse();
        result.ErrorMessage.Should().Contain("exceeds maximum allowed limit");
    }

    [Fact]
    public async Task ValidateImage_InvalidExtension_ShouldFail()
    {
        using var stream = new MemoryStream(new byte[100]);

        var result = await _processor.ValidateImageAsync(stream, "malicious.exe", "image/jpeg", 100);

        result.IsValid.Should().BeFalse();
        result.ErrorMessage.Should().Contain("File extension '.exe' is not supported");
    }

    [Fact]
    public async Task ValidateImage_FakeExtensionWithExeContent_ShouldFailMagicBytesCheck()
    {
        // Renamed exe to photo.jpg
        var fakeExeBytes = Encoding.UTF8.GetBytes("MZ fake executable header content");
        using var stream = new MemoryStream(fakeExeBytes);

        var result = await _processor.ValidateImageAsync(stream, "photo.jpg", "image/jpeg", stream.Length);

        result.IsValid.Should().BeFalse();
        result.ErrorMessage.Should().Contain("does not match a valid image format");
    }

    [Fact]
    public async Task ValidateImage_CorruptedFile_ShouldFailDecoding()
    {
        // Valid JPEG header but broken body
        var corruptBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00 };
        using var stream = new MemoryStream(corruptBytes);

        var result = await _processor.ValidateImageAsync(stream, "corrupt.jpg", "image/jpeg", stream.Length);

        result.IsValid.Should().BeFalse();
        result.ErrorMessage.Should().Contain("corrupted");
    }

    [Fact]
    public async Task ValidateImage_DimensionsTooSmall_ShouldFail()
    {
        using var stream = CreateSampleImageStream("jpeg", 20, 20); // Less than 50x50

        var result = await _processor.ValidateImageAsync(stream, "tiny.jpg", "image/jpeg", stream.Length);

        result.IsValid.Should().BeFalse();
        result.ErrorMessage.Should().Contain("smaller than minimum allowed threshold");
    }

    // =========================================================================
    // Parameterized Policy Matrix: Development, Staging, Production x AV Config
    // =========================================================================

    [Theory]
    // Development: permits uploads after passing built-in signature guard regardless of RequireExternalAntivirus
    [InlineData("Development", null, MalwareScanStatus.Clean, "BuiltInSignatureScanner", false)]
    [InlineData("Development", "true", MalwareScanStatus.Clean, "BuiltInSignatureScanner", false)]
    [InlineData("Development", "false", MalwareScanStatus.Clean, "BuiltInSignatureScanner", false)]
    // Staging: fails closed by default (missing) and when enabled; allows signature-checked fallback only when explicitly disabled
    [InlineData("Staging", null, MalwareScanStatus.Failed, "FailClosedPolicy", true)]
    [InlineData("Staging", "true", MalwareScanStatus.Failed, "FailClosedPolicy", true)]
    [InlineData("Staging", "false", MalwareScanStatus.Clean, "BuiltInSignatureScanner", false)]
    // Production: fails closed by default (missing) and when enabled; allows signature-checked fallback only when explicitly disabled
    [InlineData("Production", null, MalwareScanStatus.Failed, "FailClosedPolicy", true)]
    [InlineData("Production", "true", MalwareScanStatus.Failed, "FailClosedPolicy", true)]
    [InlineData("Production", "false", MalwareScanStatus.Clean, "BuiltInSignatureScanner", false)]
    public async Task MalwareScanner_NullScanner_EnforcesEnvironmentAndAntivirusPolicy(
        string environmentName,
        string? requireExternalAntivirus,
        MalwareScanStatus expectedStatus,
        string expectedEngine,
        bool expectedIsRejected)
    {
        var scanner = CreateNullScanner(environmentName, requireExternalAntivirus);
        using var stream = CreateSampleImageStream("jpeg", 120, 120);

        var result = await scanner.ScanAsync(stream, "employee-photo.jpg");

        Assert.Equal(expectedStatus, result.Status);
        Assert.Equal(expectedEngine, result.EngineName);
        Assert.Equal(expectedIsRejected, result.IsRejected());
    }

    [Theory]
    [InlineData(MalwareScanStatus.Clean, false)]
    [InlineData(MalwareScanStatus.Infected, true)]
    [InlineData(MalwareScanStatus.Failed, true)]
    [InlineData(MalwareScanStatus.Bypassed, true)]
    public void MalwareScanResult_IsRejected_StrictlyRejectsEveryNonCleanStatus(
        MalwareScanStatus status,
        bool expectedRejected)
    {
        var result = new MalwareScanResult(status, "TestEngine");

        Assert.Equal(expectedRejected, result.IsRejected());
    }

    // =========================================================================
    // Executable Signature Detection (Windows PE MZ & Linux ELF)
    // =========================================================================

    [Theory]
    [InlineData("Development", null)]
    [InlineData("Development", "false")]
    [InlineData("Development", "true")]
    [InlineData("Staging", null)]
    [InlineData("Staging", "false")]
    [InlineData("Staging", "true")]
    [InlineData("Production", null)]
    [InlineData("Production", "false")]
    [InlineData("Production", "true")]
    public async Task MalwareScanner_WindowsPeExecutable_IsRejectedRegardlessOfEnvironmentOrConfig(
        string environmentName,
        string? requireExternalAntivirus)
    {
        var scanner = CreateNullScanner(environmentName, requireExternalAntivirus);
        var pePayload = new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00 };
        using var stream = new MemoryStream(pePayload);

        var result = await scanner.ScanAsync(stream, "payload.exe");

        Assert.Equal(MalwareScanStatus.Infected, result.Status);
        Assert.Equal("BuiltInSignatureScanner", result.EngineName);
        Assert.True(result.IsRejected());
        Assert.Contains("MZ", result.Details ?? string.Empty);
    }

    [Theory]
    [InlineData("Development", null)]
    [InlineData("Development", "false")]
    [InlineData("Development", "true")]
    [InlineData("Staging", null)]
    [InlineData("Staging", "false")]
    [InlineData("Staging", "true")]
    [InlineData("Production", null)]
    [InlineData("Production", "false")]
    [InlineData("Production", "true")]
    public async Task MalwareScanner_LinuxElfExecutable_IsRejectedRegardlessOfEnvironmentOrConfig(
        string environmentName,
        string? requireExternalAntivirus)
    {
        var scanner = CreateNullScanner(environmentName, requireExternalAntivirus);
        var elfPayload = new byte[] { 0x7F, 0x45, 0x4C, 0x46, 0x02, 0x01, 0x01, 0x00 };
        using var stream = new MemoryStream(elfPayload);

        var result = await scanner.ScanAsync(stream, "payload.bin");

        Assert.Equal(MalwareScanStatus.Infected, result.Status);
        Assert.Equal("BuiltInSignatureScanner", result.EngineName);
        Assert.True(result.IsRejected());
        Assert.Contains("ELF", result.Details ?? string.Empty);
    }

    [Theory]
    [InlineData("disguised-pe.jpg", "image/jpeg", new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x04, 0x00 })]
    [InlineData("disguised-pe.png", "image/png", new byte[] { 0x4D, 0x5A, 0x50, 0x00, 0x02, 0x00, 0x00, 0x00 })]
    [InlineData("disguised-elf.jpg", "image/jpeg", new byte[] { 0x7F, 0x45, 0x4C, 0x46, 0x02, 0x01, 0x01, 0x00 })]
    [InlineData("disguised-elf.png", "image/png", new byte[] { 0x7F, 0x45, 0x4C, 0x46, 0x01, 0x01, 0x01, 0x00 })]
    public async Task DisguisedExecutables_AsJpegOrPng_AreRejectedByBothMalwareScannerAndImageValidator(
        string disguisedFileName,
        string claimedMimeType,
        byte[] payload)
    {
        // Even in Development with external AV disabled, disguised executables must be flagged Infected
        var devScanner = CreateNullScanner(Environments.Development, "false");
        var prodScanner = CreateNullScanner(Environments.Production, "false");

        using var stream = new MemoryStream(payload);

        var devScan = await devScanner.ScanAsync(stream, disguisedFileName);
        Assert.Equal(MalwareScanStatus.Infected, devScan.Status);
        Assert.Equal("BuiltInSignatureScanner", devScan.EngineName);
        Assert.True(devScan.IsRejected());

        var prodScan = await prodScanner.ScanAsync(stream, disguisedFileName);
        Assert.Equal(MalwareScanStatus.Infected, prodScan.Status);
        Assert.Equal("BuiltInSignatureScanner", prodScan.EngineName);
        Assert.True(prodScan.IsRejected());

        var imageCheck = await _processor.ValidateImageAsync(stream, disguisedFileName, claimedMimeType, stream.Length);
        Assert.False(imageCheck.IsValid);
    }

    // =========================================================================
    // Empty & Truncated Streams + Stream Position Restoration
    // =========================================================================

    [Theory]
    [InlineData(new byte[] { }, MalwareScanStatus.Clean, MalwareScanStatus.Failed)]
    [InlineData(new byte[] { 0x4D }, MalwareScanStatus.Clean, MalwareScanStatus.Failed)] // 1-byte truncated 'M'
    [InlineData(new byte[] { 0x7F, 0x45 }, MalwareScanStatus.Clean, MalwareScanStatus.Failed)] // 2-byte truncated ELF
    [InlineData(new byte[] { 0x7F, 0x45, 0x4C }, MalwareScanStatus.Clean, MalwareScanStatus.Failed)] // 3-byte truncated ELF
    [InlineData(new byte[] { 0x4D, 0x5A }, MalwareScanStatus.Infected, MalwareScanStatus.Infected)] // Exact 2-byte MZ header
    public async Task MalwareScanner_EmptyAndTruncatedStreams_HandledSafelyWithoutException(
        byte[] bytes,
        MalwareScanStatus expectedDevStatus,
        MalwareScanStatus expectedProdDefaultStatus)
    {
        var devScanner = CreateNullScanner(Environments.Development, null);
        var prodScanner = CreateNullScanner(Environments.Production, null);

        using var stream = new MemoryStream(bytes);

        var devResult = await devScanner.ScanAsync(stream, "truncated.jpg");
        Assert.Equal(expectedDevStatus, devResult.Status);

        var prodResult = await prodScanner.ScanAsync(stream, "truncated.jpg");
        Assert.Equal(expectedProdDefaultStatus, prodResult.Status);
        Assert.True(prodResult.IsRejected());

        var imgResult = await _processor.ValidateImageAsync(stream, "truncated.jpg", "image/jpeg", stream.Length);
        Assert.False(imgResult.IsValid);
    }

    [Fact]
    public async Task MalwareScanner_RestoresOriginalStreamPosition_AcrossCleanInfectedAndFailedScans()
    {
        const long initialOffset = 14;

        // 1. Clean scan in Development
        using (var cleanStream = CreateSampleImageStream("png", 100, 100))
        {
            cleanStream.Position = initialOffset;
            var devScanner = CreateNullScanner(Environments.Development, null);

            var res = await devScanner.ScanAsync(cleanStream, "clean.png");

            Assert.Equal(MalwareScanStatus.Clean, res.Status);
            Assert.Equal(initialOffset, cleanStream.Position);
        }

        // 2. Infected PE (MZ) scan
        using (var peStream = new MemoryStream(new byte[32]))
        {
            peStream.WriteByte(0x4D);
            peStream.WriteByte(0x5A);
            peStream.Position = initialOffset;
            var prodScanner = CreateNullScanner(Environments.Production, "false");

            var res = await prodScanner.ScanAsync(peStream, "bad.jpg");

            Assert.Equal(MalwareScanStatus.Infected, res.Status);
            Assert.Equal(initialOffset, peStream.Position);
        }

        // 3. Infected ELF scan
        using (var elfStream = new MemoryStream(new byte[32]))
        {
            elfStream.Write([0x7F, 0x45, 0x4C, 0x46]);
            elfStream.Position = initialOffset;
            var devScanner = CreateNullScanner(Environments.Development, null);

            var res = await devScanner.ScanAsync(elfStream, "bad.png");

            Assert.Equal(MalwareScanStatus.Infected, res.Status);
            Assert.Equal(initialOffset, elfStream.Position);
        }

        // 4. Fail-closed Production scan
        using (var prodStream = CreateSampleImageStream("jpeg", 100, 100))
        {
            prodStream.Position = initialOffset;
            var prodScanner = CreateNullScanner(Environments.Production, null);

            var res = await prodScanner.ScanAsync(prodStream, "photo.jpg");

            Assert.Equal(MalwareScanStatus.Failed, res.Status);
            Assert.Equal("FailClosedPolicy", res.EngineName);
            Assert.Equal(initialOffset, prodStream.Position);
        }
    }

    // =========================================================================
    // External Antivirus Unavailability & Production Configuration Defaults
    // =========================================================================

    [Theory]
    [InlineData("Production", null)]
    [InlineData("Production", "true")]
    [InlineData("Staging", null)]
    [InlineData("Staging", "true")]
    public async Task DefenderScanner_WhenExternalEngineIsUnavailable_FailsClosedInNonDevelopment(
        string environmentName,
        string? requireExternalAntivirus)
    {
        var tempQuarantine = Path.Combine(Path.GetTempPath(), "API.HR.Node.Tests", Guid.NewGuid().ToString("N"));
        try
        {
            var missingEnginePath = Path.Combine(tempQuarantine, "nonexistent-MpCmdRun.exe");
            var env = CreateHostEnvironment(environmentName);
            var config = CreateConfiguration(requireExternalAntivirus);
            var logger = new Mock<ILogger<DefenderFileMalwareScanner>>().Object;

            var scanner = new DefenderFileMalwareScanner(missingEnginePath, tempQuarantine, logger, env, config);

            using var stream = CreateSampleImageStream("jpeg", 120, 120);
            stream.Position = 9;

            var result = await scanner.ScanAsync(stream, "confidential-id.jpg");

            Assert.Equal(MalwareScanStatus.Failed, result.Status);
            Assert.Equal("FailClosedPolicy", result.EngineName);
            Assert.True(result.IsRejected());
            Assert.Equal(9, stream.Position);
            Assert.Empty(Directory.GetFiles(tempQuarantine));
        }
        finally
        {
            if (Directory.Exists(tempQuarantine))
            {
                Directory.Delete(tempQuarantine, recursive: true);
            }
        }
    }

    [Fact]
    public async Task DefenderScanner_RejectsDisguisedExecutable_EvenInDevelopmentWhenEngineUnavailable()
    {
        var tempQuarantine = Path.Combine(Path.GetTempPath(), "API.HR.Node.Tests", Guid.NewGuid().ToString("N"));
        try
        {
            var missingEnginePath = Path.Combine(tempQuarantine, "nonexistent-MpCmdRun.exe");
            var env = CreateHostEnvironment(Environments.Development);
            var config = CreateConfiguration("false");
            var logger = new Mock<ILogger<DefenderFileMalwareScanner>>().Object;

            var scanner = new DefenderFileMalwareScanner(missingEnginePath, tempQuarantine, logger, env, config);

            using var peDisguisedAsJpg = new MemoryStream([0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00]);
            var result = await scanner.ScanAsync(peDisguisedAsJpg, "avatar.jpg");

            Assert.Equal(MalwareScanStatus.Infected, result.Status);
            Assert.Equal("BuiltInSignatureScanner", result.EngineName);
            Assert.True(result.IsRejected());
        }
        finally
        {
            if (Directory.Exists(tempQuarantine))
            {
                Directory.Delete(tempQuarantine, recursive: true);
            }
        }
    }

    [Fact]
    public async Task ProductionAppSettings_DefaultConfiguration_RequiresExternalAntivirusAndFailsClosed()
    {
        var appSettingsPath = FindProductionAppSettingsPath();
        Assert.True(File.Exists(appSettingsPath), $"Expected appsettings.json at '{appSettingsPath}'.");

        var config = new ConfigurationBuilder()
            .AddJsonFile(appSettingsPath, optional: false, reloadOnChange: false)
            .Build();

        Assert.True(config.GetValue<bool>("Security:RequireExternalAntivirus", defaultValue: false));

        var prodEnv = CreateHostEnvironment(Environments.Production);
        var logger = new Mock<ILogger<NullFileMalwareScanner>>().Object;
        var scanner = new NullFileMalwareScanner(prodEnv, config, logger);

        using var stream = CreateSampleImageStream("jpeg", 100, 100);
        var result = await scanner.ScanAsync(stream, "employee.jpg");

        Assert.Equal(MalwareScanStatus.Failed, result.Status);
        Assert.Equal("FailClosedPolicy", result.EngineName);
        Assert.True(result.IsRejected());
    }

    private static NullFileMalwareScanner CreateNullScanner(string environmentName, string? requireExternalAntivirus)
    {
        var env = CreateHostEnvironment(environmentName);
        var config = CreateConfiguration(requireExternalAntivirus);
        var logger = new Mock<ILogger<NullFileMalwareScanner>>().Object;
        return new NullFileMalwareScanner(env, config, logger);
    }

    private static IHostEnvironment CreateHostEnvironment(string environmentName)
    {
        var envMock = new Mock<IHostEnvironment>();
        envMock.Setup(e => e.EnvironmentName).Returns(environmentName);
        return envMock.Object;
    }

    private static IConfiguration CreateConfiguration(string? requireExternalAntivirus)
    {
        var values = new Dictionary<string, string?>();
        if (requireExternalAntivirus is not null)
        {
            values["Security:RequireExternalAntivirus"] = requireExternalAntivirus;
        }

        return new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();
    }

    private static string FindProductionAppSettingsPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "API.HR.Node", "appsettings.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }
            dir = dir.Parent;
        }

        return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "API.HR.Node", "appsettings.json"));
    }

    internal static MemoryStream CreateSampleImageStream(string format, int width, int height)
    {
        // Synthetic image (no real person): a flat colour with a diagonal line.
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        using (var paint = new SKPaint { Color = SKColors.DarkSlateBlue, StrokeWidth = 3 })
        {
            canvas.Clear(SKColors.LightGray);
            canvas.DrawLine(0, 0, width, height, paint);
        }

        var skFormat = format.ToLowerInvariant() switch
        {
            "png" => SKEncodedImageFormat.Png,
            "webp" => SKEncodedImageFormat.Webp,
            _ => SKEncodedImageFormat.Jpeg
        };

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(skFormat, 90);
        var ms = new MemoryStream(data.ToArray());
        ms.Position = 0;
        return ms;
    }
}
