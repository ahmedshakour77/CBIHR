using System.IO.Compression;
using System.Security.Claims;
using API.HR.Node.Data;
using API.HR.Node.Data.Financial;
using API.HR.Node.Options;
using API.HR.Node.Security;
using API.HR.Node.Services.Financial;
using API.HR.Node.Services.Images;
using API.HR.Node.Services.Import;
using API.HR.Node.Services.Logging;
using API.HR.Node.Services.Security;
using API.HR.Node.Services.Storage;
using ClosedXML.Excel;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace API.HR.Node.Tests;

/// <summary>
/// P0 security regression suite. Every test uses synthetic data only.
/// Each test name carries the finding it guards (see Docs/Maturity/P0/P0_Security_Findings.md).
/// </summary>
public sealed class P0SecurityRegressionTests
{
    // ------------------------------------------------------------------ helpers

    private static ApplicationDbContext NewDb() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"P0_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options);

    private static ClaimsPrincipal Principal(params (string Type, string Value)[] claims) =>
        new(new ClaimsIdentity(claims.Select(c => new Claim(c.Type, c.Value)), "Test"));

    private static RefreshTokenService NewRefreshService(ApplicationDbContext db, ApiSessionOptions? options = null) =>
        new(db,
            TimeProvider.System,
            new MemoryCache(new MemoryCacheOptions()),
            Microsoft.Extensions.Options.Options.Create(options ?? new ApiSessionOptions()),
            NullLogger<RefreshTokenService>.Instance);

    private static async Task<ApplicationUser> SeedUserAsync(ApplicationDbContext db)
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = "synthetic.user",
            NormalizedUserName = "SYNTHETIC.USER",
            SecurityStamp = Guid.NewGuid().ToString(),
            EmployeeID = "SYN-0001"
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    // ------------------------------------------------- P0-03 authorization / IDOR

    [Fact]
    public void SEC_AUTHZ_01_IsStaff_IsFalse_ForOrdinaryEmployeeWithSelfServicePermissionsOnly()
    {
        var employee = Principal(
            ("permission", Permissions.DossierView),
            ("permission", Permissions.MyFeedbackView),
            ("permission", Permissions.MyFeedbackSubmit));

        StaffRoles.IsStaff(employee).Should().BeFalse(
            "self-service permissions every employee holds must not unlock other employees' records");
    }

    [Fact]
    public void SEC_AUTHZ_01_RecordAccess_DeniesOtherEmployeeWithoutPermission()
    {
        var employee = Principal(("permission", Permissions.DossierView));

        RecordAccess.CanAccessEmployee(employee, "SYN-0001", "SYN-0002", Permissions.PassportsEdit)
            .Should().BeFalse();
        RecordAccess.CanAccessEmployee(employee, "SYN-0001", "syn-0001", Permissions.PassportsEdit)
            .Should().BeTrue("an employee always reaches their own record");
    }

    [Fact]
    public void SEC_AUTHZ_01_RecordAccess_AllowsOtherEmployeeWithSpecificPermission()
    {
        var hrClerk = Principal(("permission", Permissions.PassportsEdit));

        RecordAccess.CanAccessEmployee(hrClerk, "SYN-0001", "SYN-0002", Permissions.PassportsEdit)
            .Should().BeTrue();
        RecordAccess.CanAccessEmployee(hrClerk, "SYN-0001", "SYN-0002", Permissions.ResidencesEdit)
            .Should().BeFalse("one feature permission does not grant another");
    }

    [Fact]
    public void SEC_AUTHZ_01_ResolveTarget_RefusesExplicitOtherEmployee_InsteadOfRedirecting()
    {
        var employee = Principal(("permission", Permissions.DossierView));

        var decision = RecordAccess.ResolveTarget(employee, "SYN-0001", "SYN-0002", Permissions.PassportsEdit);

        decision.Outcome.Should().Be(RecordAccess.Outcome.Forbidden);
    }

    [Fact]
    public void SEC_AUTHZ_01_RecordAccess_AnonymousIsAlwaysDenied()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity());

        RecordAccess.CanAccessEmployee(anonymous, "SYN-0001", "SYN-0001", Permissions.PassportsEdit)
            .Should().BeFalse();
    }

    // ------------------------------------------- P0-04 refresh rotation / replay

    [Fact]
    public async Task SEC_AUTHN_01_Rotation_IssuesNewToken_AndOldTokenBecomesUnusable()
    {
        await using var db = NewDb();
        var user = await SeedUserAsync(db);
        var service = NewRefreshService(db);

        var issued = await service.IssueNewSessionAsync(user, deviceId: null, ipAddress: "127.0.0.1");
        var rotated = await service.RotateAsync(issued.Token, "127.0.0.1");

        rotated.Outcome.Should().Be(RefreshOutcome.Success);
        rotated.NewRefreshToken.Should().NotBeNullOrWhiteSpace().And.NotBe(issued.Token);
        rotated.FamilyId.Should().Be(issued.FamilyId);
    }

    [Fact]
    public async Task SEC_AUTHN_01_Replay_OfConsumedToken_RevokesWholeFamily()
    {
        await using var db = NewDb();
        var user = await SeedUserAsync(db);
        var service = NewRefreshService(db);

        var issued = await service.IssueNewSessionAsync(user, null, null);
        var first = await service.RotateAsync(issued.Token, null);

        // Attacker (or client) replays the already-rotated token.
        var replay = await service.RotateAsync(issued.Token, null);
        replay.Outcome.Should().Be(RefreshOutcome.ReplayDetected);

        // The legitimate successor is now dead too (family revocation).
        var successor = await service.RotateAsync(first.NewRefreshToken!, null);
        successor.Outcome.Should().Be(RefreshOutcome.Revoked);
        (await service.IsSessionActiveAsync(issued.FamilyId)).Should().BeFalse();
    }

    [Fact]
    public async Task SEC_AUTHN_01_TokensAreStoredHashed_NeverInClear()
    {
        await using var db = NewDb();
        var user = await SeedUserAsync(db);
        var service = NewRefreshService(db);

        var issued = await service.IssueNewSessionAsync(user, null, null);

        var row = await db.UserRefreshTokens.SingleAsync();
        row.TokenHash.Should().Be(RefreshTokenService.HashToken(issued.Token));
        row.TokenHash.Should().NotContain(issued.Token);
        row.TokenHash.Should().HaveLength(64);
    }

    [Fact]
    public async Task SEC_AUTHN_01_UnknownOrMalformedToken_IsInvalid()
    {
        await using var db = NewDb();
        var service = NewRefreshService(db);

        (await service.RotateAsync("not-a-real-token", null)).Outcome.Should().Be(RefreshOutcome.Invalid);
        (await service.RotateAsync(new string('a', 600), null)).Outcome.Should().Be(RefreshOutcome.Invalid);
        (await service.RotateAsync("", null)).Outcome.Should().Be(RefreshOutcome.Invalid);
    }

    [Fact]
    public async Task SEC_AUTHN_02_SecurityStampChange_EndsSession()
    {
        await using var db = NewDb();
        var user = await SeedUserAsync(db);
        var service = NewRefreshService(db);
        var issued = await service.IssueNewSessionAsync(user, null, null);

        // Password change / force logout rotates the stamp.
        user.SecurityStamp = Guid.NewGuid().ToString();
        await db.SaveChangesAsync();

        var result = await service.RotateAsync(issued.Token, null);
        result.Outcome.Should().Be(RefreshOutcome.Revoked);
        result.FailureReason.Should().Be("SecurityStampChanged");
    }

    [Fact]
    public async Task SEC_AUTHN_02_LockedOutUser_CannotRefresh()
    {
        await using var db = NewDb();
        var user = await SeedUserAsync(db);
        var service = NewRefreshService(db);
        var issued = await service.IssueNewSessionAsync(user, null, null);

        user.LockoutEnabled = true;
        user.LockoutEnd = DateTimeOffset.UtcNow.AddHours(1);
        await db.SaveChangesAsync();

        (await service.RotateAsync(issued.Token, null)).Outcome.Should().Be(RefreshOutcome.Revoked);
    }

    [Fact]
    public async Task SEC_AUTHN_02_UnboundDevice_CannotRefresh()
    {
        await using var db = NewDb();
        var user = await SeedUserAsync(db);
        db.UserDevices.Add(new UserDevice { UserId = user.Id, EmployeeID = "SYN-0001", DeviceId = "device-A", IsActive = true });
        await db.SaveChangesAsync();
        var service = NewRefreshService(db);

        var issued = await service.IssueNewSessionAsync(user, "device-A", null);
        var ok = await service.RotateAsync(issued.Token, null);
        ok.Outcome.Should().Be(RefreshOutcome.Success);

        // Administrator unbinds the device.
        var device = await db.UserDevices.SingleAsync();
        device.IsActive = false;
        await db.SaveChangesAsync();

        var after = await service.RotateAsync(ok.NewRefreshToken!, null);
        after.Outcome.Should().Be(RefreshOutcome.Revoked);
        after.FailureReason.Should().Be("DeviceUnbound");
    }

    [Fact]
    public async Task SEC_AUTHN_03_Logout_RevokesOnlyThatSession_LogoutAll_RevokesEverySession()
    {
        await using var db = NewDb();
        var user = await SeedUserAsync(db);
        var service = NewRefreshService(db);

        var phone = await service.IssueNewSessionAsync(user, null, null);
        var tablet = await service.IssueNewSessionAsync(user, null, null);

        (await service.RevokeByTokenAsync(phone.Token, "Logout")).Should().BeTrue();
        (await service.IsSessionActiveAsync(phone.FamilyId)).Should().BeFalse();
        (await service.IsSessionActiveAsync(tablet.FamilyId)).Should().BeTrue();

        await service.RevokeAllForUserAsync(user.Id, "LogoutAll");
        (await service.RotateAsync(tablet.Token, null)).Outcome.Should().Be(RefreshOutcome.Revoked);
    }

    [Fact]
    public async Task SEC_AUTHN_03_ExpiredSession_IsRejected()
    {
        await using var db = NewDb();
        var user = await SeedUserAsync(db);
        var service = NewRefreshService(db);
        var issued = await service.IssueNewSessionAsync(user, null, null);

        var row = await db.UserRefreshTokens.SingleAsync();
        row.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
        await db.SaveChangesAsync();

        var result = await service.RotateAsync(issued.Token, null);
        result.Outcome.Should().Be(RefreshOutcome.Invalid);
        result.FailureReason.Should().Be("Expired");
    }

    [Fact]
    public async Task SEC_AUTHN_01_LegacyToken_IsAcceptedOnce_ThenReplayIsDetected()
    {
        await using var db = NewDb();
        var user = await SeedUserAsync(db);
        var service = NewRefreshService(db);

        var first = await service.ExchangeLegacyTokenAsync(user, "legacy-protected-token-synthetic", null, null);
        first.Outcome.Should().Be(RefreshOutcome.Success);

        var second = await service.ExchangeLegacyTokenAsync(user, "legacy-protected-token-synthetic", null, null);
        second.Outcome.Should().Be(RefreshOutcome.ReplayDetected);

        (await service.RotateAsync(first.NewRefreshToken!, null)).Outcome
            .Should().Be(RefreshOutcome.Revoked, "the session created from the legacy token is revoked by the replay");
    }

    [Fact]
    public async Task SEC_AUTHN_01_LegacyToken_SecondUseThroughRefreshEndpointPath_IsReplay()
    {
        await using var db = NewDb();
        var user = await SeedUserAsync(db);
        var service = NewRefreshService(db);

        var first = await service.ExchangeLegacyTokenAsync(user, "legacy-protected-token-synthetic-2", null, null);

        // The refresh endpoint calls RotateAsync first: the stored (consumed) legacy hash is found.
        (await service.RotateAsync("legacy-protected-token-synthetic-2", null)).Outcome
            .Should().Be(RefreshOutcome.ReplayDetected);
        (await service.RotateAsync(first.NewRefreshToken!, null)).Outcome
            .Should().Be(RefreshOutcome.Revoked);
    }

    [Fact]
    public void SEC_AUTHN_ApiSessionOptions_RejectsNonPositiveLifetimes()
    {
        var options = new ApiSessionOptions { RefreshTokenIdleLifetime = TimeSpan.Zero };
        options.IsValid(out var error).Should().BeFalse();
        error.Should().NotBeNullOrWhiteSpace();

        new ApiSessionOptions().IsValid(out _).Should().BeTrue();
    }

    // ------------------------------------------------ P0-11 business integrity

    [Fact]
    public async Task SEC_BIZ_02_FinancialTransaction_WithSameIdempotencyKey_IsRecordedOnce()
    {
        await using var db = NewDb();
        db.Employees.Add(new Employee { Id = 77, EmployeeID = "SYN-0077", Name = "موظف تجريبي" });
        await db.SaveChangesAsync();
        var service = new EmployeeFinancialService(db, NullLogger<EmployeeFinancialService>.Instance);

        var key = Guid.NewGuid().ToString("N");
        var first = await service.AddTransactionAsync(77, FinancialTransactionType.Deposit, 100m, idempotencyKey: key);
        var second = await service.AddTransactionAsync(77, FinancialTransactionType.Deposit, 100m, idempotencyKey: key);

        second.Id.Should().Be(first.Id);
        (await db.EmployeeBalanceTransactions.CountAsync()).Should().Be(1);
        (await db.EmployeeFinancialAccounts.SingleAsync()).Balance.Should().Be(100m, "a double submit must not double the balance");
    }

    [Fact]
    public async Task SEC_BIZ_02_FinancialTransaction_WithoutKey_KeepsPreviousBehaviour()
    {
        await using var db = NewDb();
        db.Employees.Add(new Employee { Id = 78, EmployeeID = "SYN-0078", Name = "موظف تجريبي" });
        await db.SaveChangesAsync();
        var service = new EmployeeFinancialService(db, NullLogger<EmployeeFinancialService>.Instance);

        await service.AddTransactionAsync(78, FinancialTransactionType.Deposit, 10m);
        await service.AddTransactionAsync(78, FinancialTransactionType.Deposit, 10m);

        (await db.EmployeeBalanceTransactions.CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task SEC_BIZ_02_NegativeAmount_IsRejected()
    {
        await using var db = NewDb();
        var service = new EmployeeFinancialService(db, NullLogger<EmployeeFinancialService>.Instance);

        var act = () => service.AddTransactionAsync(1, FinancialTransactionType.Deposit, -5m);
        await act.Should().ThrowAsync<ArgumentException>();
    }

    // --------------------------------------------------------- P0-08 files

    private sealed class MemoryStorage : IFileStorageService
    {
        public Dictionary<string, byte[]> Files { get; } = new();

        public async Task<string> SaveAsync(Stream stream, string storageKey, CancellationToken cancellationToken = default)
        {
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms, cancellationToken);
            Files[storageKey] = ms.ToArray();
            return storageKey;
        }

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default) =>
            Task.FromResult<Stream?>(Files.TryGetValue(storageKey, out var b) ? new MemoryStream(b) : null);

        public Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken = default) =>
            Task.FromResult(Files.ContainsKey(storageKey));

        public Task<bool> DeleteAsync(string storageKey, CancellationToken cancellationToken = default) =>
            Task.FromResult(Files.Remove(storageKey));
    }

    private static (DocumentImageIntake Intake, MemoryStorage Storage) NewIntake(MalwareScanStatus scanStatus = MalwareScanStatus.Clean)
    {
        var options = Microsoft.Extensions.Options.Options.Create(new ProfilePhotoOptions());
        var processor = new SkiaImageProcessor(options, NullLogger<SkiaImageProcessor>.Instance);
        var scanner = new Mock<IFileMalwareScanner>();
        scanner.Setup(s => s.ScanAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MalwareScanResult(scanStatus, "test"));
        var storage = new MemoryStorage();
        return (new DocumentImageIntake(processor, scanner.Object, storage, options, NullLogger<DocumentImageIntake>.Instance), storage);
    }

    private static string SyntheticJpegBase64() =>
        Convert.ToBase64String(UploadValidationTests.CreateSampleImageStream("jpeg", 120, 160).ToArray());

    [Fact]
    public async Task SEC_FILE_01_ValidImage_IsReencoded_AndStoredUnderServerKey()
    {
        var (intake, storage) = NewIntake();

        var stored = await intake.SaveAsync("data:image/jpeg;base64," + SyntheticJpegBase64(), "passports/SYN-0001/bio_test");

        stored.StorageKey.Should().Be("passports/SYN-0001/bio_test.jpg");
        stored.ContentType.Should().Be("image/jpeg");
        storage.Files.Should().ContainKey(stored.StorageKey);
    }

    [Theory]
    [InlineData(MalwareScanStatus.Infected)]
    [InlineData(MalwareScanStatus.Failed)]
    [InlineData(MalwareScanStatus.Bypassed)]
    public async Task SEC_FILE_02_MalwareScan_IsFailClosed(MalwareScanStatus status)
    {
        var (intake, storage) = NewIntake(status);

        var act = () => intake.SaveAsync(SyntheticJpegBase64(), "passports/SYN-0001/bio_test");

        await act.Should().ThrowAsync<DocumentImageRejectedException>();
        storage.Files.Should().BeEmpty("nothing is stored when the scan is not Clean");
    }

    [Fact]
    public async Task SEC_FILE_01_NonImagePayload_IsRejected()
    {
        var (intake, storage) = NewIntake();
        var html = Convert.ToBase64String("<html><script>alert(1)</script></html>"u8.ToArray());

        var act = () => intake.SaveAsync(html, "passports/SYN-0001/bio_test");

        await act.Should().ThrowAsync<DocumentImageRejectedException>();
        storage.Files.Should().BeEmpty();
    }

    [Fact]
    public async Task SEC_FILE_01_InvalidBase64_And_Oversize_AreRejected()
    {
        var (intake, _) = NewIntake();

        await ((Func<Task>)(() => intake.SaveAsync("%%%not-base64%%%", "passports/SYN-0001/x")))
            .Should().ThrowAsync<DocumentImageRejectedException>();

        var huge = new string('A', 20 * 1024 * 1024);
        await ((Func<Task>)(() => intake.SaveAsync(huge, "passports/SYN-0001/x")))
            .Should().ThrowAsync<DocumentImageRejectedException>();
    }

    [Theory]
    [InlineData("../../etc/passwd")]
    [InlineData("passports/../secret")]
    [InlineData("passports/SYN 0001/x")]
    [InlineData("C:\\windows\\x")]
    public async Task SEC_FILE_03_StorageKey_PathTraversal_IsRefused(string key)
    {
        var (intake, storage) = NewIntake();

        var act = () => intake.SaveAsync(SyntheticJpegBase64(), key);

        await act.Should().ThrowAsync<ArgumentException>();
        storage.Files.Should().BeEmpty();
    }

    [Fact]
    public async Task SEC_FILE_01_Jpeg2000_IsAcceptedOnlyForChipPhoto()
    {
        var (intake, storage) = NewIntake();
        var jp2 = new byte[64];
        new byte[] { 0x00, 0x00, 0x00, 0x0C, 0x6A, 0x50, 0x20, 0x20, 0x0D, 0x0A, 0x87, 0x0A }.CopyTo(jp2, 0);
        var b64 = Convert.ToBase64String(jp2);

        await ((Func<Task>)(() => intake.SaveAsync(b64, "documents/national-cards/1/front_x")))
            .Should().ThrowAsync<DocumentImageRejectedException>("JPEG 2000 is not accepted for ordinary photos");

        var stored = await intake.SaveAsync(b64, "documents/national-cards/1/dg2_face_x", allowChipJpeg2000: true);
        stored.Extension.Should().Be(".jp2");
        storage.Files.Should().ContainKey("documents/national-cards/1/dg2_face_x.jp2");
    }

    [Fact]
    public async Task SEC_FILE_04_Sanitizer_StripsMetadata_ByReencoding()
    {
        var options = Microsoft.Extensions.Options.Options.Create(new ProfilePhotoOptions());
        var processor = new SkiaImageProcessor(options, NullLogger<SkiaImageProcessor>.Instance);
        var original = UploadValidationTests.CreateSampleImageStream("jpeg", 120, 160).ToArray();

        // Inject a fake EXIF APP1 segment with a GPS-like marker right after SOI.
        var exifPayload = "Exif\0\0GPS-SYNTHETIC-MARKER"u8.ToArray();
        var app1 = new byte[4 + exifPayload.Length];
        app1[0] = 0xFF; app1[1] = 0xE1;
        app1[2] = (byte)((exifPayload.Length + 2) >> 8); app1[3] = (byte)((exifPayload.Length + 2) & 0xFF);
        exifPayload.CopyTo(app1, 4);
        var withExif = original.Take(2).Concat(app1).Concat(original.Skip(2)).ToArray();

        var result = await processor.SanitizeDocumentImageAsync(withExif);

        result.IsValid.Should().BeTrue();
        System.Text.Encoding.ASCII.GetString(result.Bytes!).Should().NotContain("GPS-SYNTHETIC-MARKER");
    }

    [Fact]
    public void SEC_FILE_05_Excel_ValidWorkbook_Opens()
    {
        using var ms = new MemoryStream();
        using (var wb = new XLWorkbook())
        {
            wb.AddWorksheet("Sheet1").Cell(1, 1).Value = "synthetic";
            wb.SaveAs(ms);
        }
        ms.Position = 0;

        using var opened = ExcelWorkbookGuard.Open(ms);
        opened.Worksheet(1).Cell(1, 1).GetString().Should().Be("synthetic");
    }

    [Fact]
    public void SEC_FILE_05_Excel_NonZipFile_IsRejected()
    {
        using var ms = new MemoryStream("employee_id,name\n1,x"u8.ToArray());

        var act = () => ExcelWorkbookGuard.Open(ms);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void SEC_FILE_05_Excel_ZipBomb_IsRejected()
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = zip.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.SmallestSize);
            using var es = entry.Open();
            var zeros = new byte[1024 * 1024];
            for (var i = 0; i < 8; i++) es.Write(zeros);   // 8 MB of zeros => ratio >> 250
        }
        ms.Position = 0;

        var act = () => ExcelWorkbookGuard.Open(ms);

        act.Should().Throw<InvalidOperationException>().WithMessage("*ZIP bomb*");
    }

    [Fact]
    public void SEC_FILE_05_Excel_EmptyFile_IsRejected()
    {
        using var ms = new MemoryStream();
        ((Action)(() => ExcelWorkbookGuard.Open(ms))).Should().Throw<InvalidOperationException>();
    }

    // ------------------------------------------------------- P0-09 logging

    [Fact]
    public void SEC_LOG_01_ForLog_NeutralisesLineBreaks_SoLogLinesCannotBeForged()
    {
        var hostile = "login ok\r\n[2026-01-01] [Information] [Auth] admin logged in";

        var safe = LogSanitizer.ForLog(hostile)!;

        safe.Should().NotContain("\n").And.NotContain("\r");
        safe.Should().Contain("\\r\\n");
    }

    [Fact]
    public void SEC_LOG_01_ForLog_TruncatesLongValues()
    {
        LogSanitizer.ForLog(new string('x', 5000), 100)!.Length.Should().BeLessThanOrEqualTo(101);
    }

    [Theory]
    [InlineData("199012345678", "[REDACTED]")]
    [InlineData("بحث ١٩٩٠١٢٣٤٥٦٧٨", "بحث [REDACTED]")]
    [InlineData("contact someone@example.org", "contact [EMAIL]")]
    [InlineData("IQ98NBIQ850123456789012", "[REDACTED]")]
    [InlineData("محمد", "محمد")]
    public void SEC_PRIV_01_RedactIdentifiers_MasksIdentifiers(string input, string expected)
    {
        LogSanitizer.RedactIdentifiers(input).Should().Be(expected);
    }

    [Fact]
    public void SEC_PRIV_02_Masking_HidesPersonalDataInLogs()
    {
        LogSanitizer.MaskEmail("someone@example.org").Should().Be("s***@example.org");
        LogSanitizer.MaskTail("A60275642").Should().Be("*****5642");
        LogSanitizer.MaskTail(null).Should().Be("-");
        var fp = LogSanitizer.Fingerprint("synthetic-secret-token");
        fp.Should().StartWith("sha256:").And.NotContain("synthetic");
        LogSanitizer.Fingerprint("synthetic-secret-token").Should().Be(fp, "fingerprints are stable for correlation");
    }

    // ------------------------------------------------- P0-07 safe errors

    [Fact]
    public void SEC_HTTP_05_SafeErrorMessage_HidesInternalExceptionDetails()
    {
        var sqlLike = new InvalidOperationException("Invalid object name 'dbo.Secret'.", new Exception("inner"));

        var message = SafeErrorMessage.For(sqlLike);

        message.Should().NotContain("dbo.Secret");
        message.Should().Contain("رقم التتبع");
    }

    [Fact]
    public void SEC_HTTP_05_SafeErrorMessage_KeepsBusinessValidationMessages()
    {
        SafeErrorMessage.For(new ArgumentException("قيمة المبلغ يجب أن تكون موجبة."))
            .Should().Be("قيمة المبلغ يجب أن تكون موجبة.");
        SafeErrorMessage.For(new DocumentImageRejectedException("الصورة غير صالحة."))
            .Should().Be("الصورة غير صالحة.");
    }

    [Fact]
    public void SEC_HTTP_05_SafeErrorMessage_HidesUnexpectedExceptionTypes()
    {
        SafeErrorMessage.For(new NullReferenceException("Object reference at Foo.Bar"))
            .Should().NotContain("Foo.Bar");
    }
}
