using System.Text.Json;
using API.HR.Node.Services.Audit;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace API.HR.Node.Tests;

/// <summary>
/// P0-Final (FC-08): the user-activity trail is tamper-evident. These tests build a
/// synthetic trail in a temporary folder, then verify detection of modification,
/// deletion, insertion and reordering — without touching any real log directory.
/// </summary>
public sealed class AuditLogChainTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"fc08-{Guid.NewGuid():N}");
    private string LogsDir => Path.Combine(_folder, "App_Data", "ActivityLogs");

    public AuditLogChainTests() => Directory.CreateDirectory(LogsDir);

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private UserActivityService NewService() =>
        new(Mock.Of<IWebHostEnvironment>(e => e.ContentRootPath == _folder),
            NullLogger<UserActivityService>.Instance);

    private static UserActivityEvent Event(string actionCode, string user = "u1") => new()
    {
        UserId = user,
        UserName = user,
        Category = ActivityCategories.Security,
        ActionCode = actionCode,
        ActionTitle = actionCode,
        TimestampUtc = DateTimeOffset.UtcNow
    };

    [Fact]
    public async Task Fresh_trail_verifies_as_valid()
    {
        using var service = NewService();
        await service.StartAsync(CancellationToken.None);
        service.RecordEvent(Event("LOGIN_OK"));
        service.RecordEvent(Event("NATIONAL_CARD_VIEW"));
        await service.StopAsync(CancellationToken.None);

        var result = service.VerifyTrail().Should().ContainSingle().Subject;
        result.ChainedLines.Should().Be(2);
        result.LegacyLines.Should().Be(0);
        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Modified_line_is_detected()
    {
        using var service = NewService();
        await service.StartAsync(CancellationToken.None);
        service.RecordEvent(Event("A"));
        service.RecordEvent(Event("B"));
        await service.StopAsync(CancellationToken.None);

        var file = Directory.GetFiles(LogsDir, "activity-*.jsonl").Single();
        var lines = File.ReadAllLines(file);
        lines[0] = lines[0].Replace("\"success\":true", "\"success\":false");
        File.WriteAllLines(file, lines);

        var result = service.VerifyTrail().Single();
        result.IsValid.Should().BeFalse();
        result.FirstBrokenSequence.Should().Be(1);
    }

    [Fact]
    public async Task Deleted_line_is_detected()
    {
        using var service = NewService();
        await service.StartAsync(CancellationToken.None);
        service.RecordEvent(Event("A"));
        service.RecordEvent(Event("B"));
        service.RecordEvent(Event("C"));
        await service.StopAsync(CancellationToken.None);

        var file = Directory.GetFiles(LogsDir, "activity-*.jsonl").Single();
        var lines = File.ReadAllLines(file);
        File.WriteAllLines(file, [lines[0], lines[2]]); // drop the middle event

        var result = service.VerifyTrail().Single();
        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Inserted_forged_line_is_detected()
    {
        using var service = NewService();
        await service.StartAsync(CancellationToken.None);
        service.RecordEvent(Event("A"));
        await service.StopAsync(CancellationToken.None);

        var file = Directory.GetFiles(LogsDir, "activity-*.jsonl").Single();
        var lines = File.ReadAllLines(file).ToList();
        var day = Path.GetFileNameWithoutExtension(file)["activity-".Length..];
        // Craft a line that reuses the previous hash (a naive forger's best attempt).
        var forged = ActivityLogChain.WrapLine(2, ActivityLogChain.GenesisHash(day), "deadbeef",
            JsonSerializer.Serialize(Event("FORGED_LOGIN_SUCCESS"), new JsonSerializerOptions()));
        lines.Add(forged);
        File.WriteAllLines(file, lines);

        var result = service.VerifyTrail().Single();
        result.IsValid.Should().BeFalse();
        result.FirstBrokenSequence.Should().Be(2);
    }

    [Fact]
    public async Task Legacy_bare_event_lines_are_tolerated_and_reported()
    {
        using var service = NewService();
        var file = Path.Combine(LogsDir, $"activity-{DateTime.UtcNow:yyyy-MM-dd}.jsonl");
        var jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        File.WriteAllLines(file,
        [
            System.Text.Json.JsonSerializer.Serialize(Event("OLD_EVENT"), jsonOptions) // pre-chaining format
        ]);

        await service.StartAsync(CancellationToken.None);
        service.RecordEvent(Event("NEW_EVENT"));
        await service.StopAsync(CancellationToken.None);

        var result = service.VerifyTrail().Single();
        result.LegacyLines.Should().Be(1, "historical lines are never deleted or rewritten");
        result.ChainedLines.Should().Be(1);
        result.IsValid.Should().BeTrue("the chain starts after the legacy line");
    }

    [Fact]
    public async Task Event_recorded_after_shutdown_still_reaches_the_chained_trail()
    {
        using var service = NewService();
        await service.StartAsync(CancellationToken.None);
        service.RecordEvent(Event("BEFORE_SHUTDOWN"));
        await service.StopAsync(CancellationToken.None);

        // After StopAsync the queue writer is completed: TryWrite fails, and the
        // fail-safe direct writer must still persist the event (FC-08 fail-safe handling).
        service.RecordEvent(Event("AFTER_SHUTDOWN"));

        var file = Directory.GetFiles(LogsDir, "activity-*.jsonl").Single();
        var result = service.VerifyTrail().Single();
        result.ChainedLines.Should().Be(2);
        result.IsValid.Should().BeTrue();
        (await File.ReadAllTextAsync(file)).Should().Contain("AFTER_SHUTDOWN");
    }

    [Fact]
    public async Task Chain_survives_across_service_restarts()
    {
        using (var first = NewService())
        {
            await first.StartAsync(CancellationToken.None);
            first.RecordEvent(Event("R1"));
            await first.StopAsync(CancellationToken.None);
        }

        using var second = NewService();
        await second.StartAsync(CancellationToken.None);
        second.RecordEvent(Event("R2"));
        await second.StopAsync(CancellationToken.None);

        var result = second.VerifyTrail().Single();
        result.ChainedLines.Should().Be(2);
        result.IsValid.Should().BeTrue("the chain state is re-initialized from the file tail");
    }
}
