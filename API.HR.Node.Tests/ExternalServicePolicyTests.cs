using API.HR.Node.Options;
using API.HR.Node.Services.Storage;
using API.HR.Node.Services.Telegram;
using FluentAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace API.HR.Node.Tests;

/// <summary>
/// P0-Final (FC-05): the optional Telegram integration is disabled by default at the
/// policy level, and the bot token is never stored in plaintext on disk.
/// </summary>
public sealed class ExternalServicePolicyTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"fc05-{Guid.NewGuid():N}");

    public ExternalServicePolicyTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private static TelegramBirthdayBotConfig EnabledConfig() => new()
    {
        IsEnabled = true,
        BotToken = " synthetic-token-do-not-use ",
        AuthorizedChats = [new TelegramAuthorizedChat { ChatId = 42, Title = "hr" }]
    };

    private static TelegramBirthdayBotService NewService(
        string folder, bool policyEnabled, IDataProtectionProvider? protection = null)
    {
        var options = Microsoft.Extensions.Options.Options.Create(
            new ExternalServiceSecurityOptions { TelegramEnabled = policyEnabled });
        return new TelegramBirthdayBotService(
            Mock.Of<IServiceScopeFactory>(),
            Mock.Of<IFileStorageService>(),
            Mock.Of<IHostEnvironment>(e => e.ContentRootPath == folder),
            NullLogger<TelegramBirthdayBotService>.Instance,
            options,
            protection);
    }

    [Fact]
    public async Task Telegram_is_inert_when_the_institutional_policy_switch_is_off()
    {
        var service = NewService(_folder, policyEnabled: false);
        await service.SaveConfigAsync(EnabledConfig());

        // Even with local config fully enabled, no employee data may leave the system.
        var broadcast = await service.BroadcastTodayBirthdaysNowAsync();
        broadcast.SentCount.Should().Be(0);
        broadcast.Message.Should().Contain("Telegram");

        var single = await service.SendEmployeeBirthdayToChatsAsync("EMP-1");
        single.Ok.Should().BeFalse();
    }

    [Fact]
    public async Task Telegram_operates_when_policy_and_local_config_both_allow_it()
    {
        var service = NewService(_folder, policyEnabled: true);
        var config = EnabledConfig();
        config.AuthorizedChats = []; // no recipients → the broadcast stops before any network/DB access
        await service.SaveConfigAsync(config);

        // Passing the policy gate reaches the recipients check (not the policy refusal).
        var broadcast = await service.BroadcastTodayBirthdaysNowAsync();
        broadcast.Message.Should().Contain("لا توجد محادثات");
    }

    [Fact]
    public async Task Bot_token_is_encrypted_on_disk_and_recovered_on_load()
    {
        var protection = new EphemeralDataProtectionProvider();
        var service = NewService(_folder, policyEnabled: true, protection: protection);
        var config = EnabledConfig();
        await service.SaveConfigAsync(config);

        var file = Path.Combine(_folder, "App_Data", "telegram-birthday-bot.json");
        var onDisk = await File.ReadAllTextAsync(file);
        onDisk.Should().NotContain("synthetic-token-do-not-use", "the plaintext token must never be persisted");
        onDisk.Should().NotContain(config.BotToken.Trim());
        onDisk.Should().Contain("BotTokenProtected");

        // A fresh service over the same file recovers the working token.
        var reloaded = NewService(_folder, policyEnabled: true, protection: protection);
        reloaded.GetConfig().BotToken.Should().Be(config.BotToken.Trim());
    }

    [Fact]
    public void Protected_token_blob_never_leaves_the_server_through_GetConfig()
    {
        var service = NewService(_folder, policyEnabled: true);
        var exposed = service.GetConfig();
        exposed.BotTokenProtected.Should().BeNull();
    }
}
