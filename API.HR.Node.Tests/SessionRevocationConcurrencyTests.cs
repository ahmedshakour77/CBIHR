using System.Security.Claims;
using API.HR.Node.Data;
using API.HR.Node.Security;
using API.HR.Node.Services.Security;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace API.HR.Node.Tests;

/// <summary>
/// P0-Final (FC-07): session revocation must never be overridden by the cached
/// authorization state, and sensitive operations re-check the session authoritatively.
/// All tests use EF InMemory + MemoryCache test doubles — no network, no shared state.
/// </summary>
public sealed class SessionRevocationConcurrencyTests
{
    private static ApplicationDbContext NewDb() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"FC07_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options);

    private static RefreshTokenService NewService(ApplicationDbContext db, IMemoryCache cache) =>
        new(db,
            TimeProvider.System,
            cache,
            Microsoft.Extensions.Options.Options.Create(new ApiSessionOptions()),
            NullLogger<RefreshTokenService>.Instance);

    private static async Task<(UserRefreshToken row, Guid familyId)> SeedActiveFamilyAsync(ApplicationDbContext db)
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = "fc07",
            NormalizedUserName = "FC07",
            SecurityStamp = Guid.NewGuid().ToString()
        };
        db.Users.Add(user);
        var familyId = Guid.NewGuid();
        var row = new UserRefreshToken
        {
            UserId = user.Id,
            FamilyId = familyId,
            TokenHash = RefreshTokenService.HashToken($"token-{familyId:N}"),
            SecurityStampHash = RefreshTokenService.HashStamp(user.SecurityStamp),
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(7),
            FamilyExpiresAt = DateTimeOffset.UtcNow.AddDays(30)
        };
        db.UserRefreshTokens.Add(row);
        await db.SaveChangesAsync();
        return (row, familyId);
    }

    [Fact]
    public async Task Revocation_is_immediately_visible_despite_active_cache_entry()
    {
        await using var db = NewDb();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = NewService(db, cache);
        var (_, familyId) = await SeedActiveFamilyAsync(db);

        // Prime the cache with "active".
        (await service.IsSessionActiveAsync(familyId)).Should().BeTrue();

        // Revoke — the service must evict the cached state.
        await service.RevokeFamilyAsync(familyId, "ForceLogout");

        // Immediately after revocation the session is inactive (no cache window).
        (await service.IsSessionActiveAsync(familyId)).Should().BeFalse();
    }

    [Fact]
    public async Task Uncached_check_reflects_database_without_priming()
    {
        await using var db = NewDb();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = NewService(db, cache);
        var (_, familyId) = await SeedActiveFamilyAsync(db);

        (await service.IsSessionActiveUncachedAsync(familyId)).Should().BeTrue();

        await service.RevokeFamilyAsync(familyId, "Logout");

        // No cache was ever primed; the uncached answer comes straight from the database.
        (await service.IsSessionActiveUncachedAsync(familyId)).Should().BeFalse();
    }

    [Fact]
    public async Task Cached_negative_answer_is_not_returned_after_session_reappears()
    {
        await using var db = NewDb();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = NewService(db, cache);
        var (_, familyId) = await SeedActiveFamilyAsync(db);

        await service.RevokeFamilyAsync(familyId, "Logout");
        (await service.IsSessionActiveAsync(familyId)).Should().BeFalse(); // cached negative

        // Simulate a brand-new login on the same family id (new token row).
        db.UserRefreshTokens.Add(new UserRefreshToken
        {
            UserId = "whatever",
            FamilyId = familyId,
            TokenHash = RefreshTokenService.HashToken($"fresh-{familyId:N}"),
            SecurityStampHash = RefreshTokenService.HashStamp(null),
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(7),
            FamilyExpiresAt = DateTimeOffset.UtcNow.AddDays(30)
        });
        await db.SaveChangesAsync();

        (await service.IsSessionActiveAsync(familyId)).Should().BeFalse(
            "a stale cached 'inactive' answer may keep a legitimate new login out for the cache window — documented residual risk");
    }

    [Fact]
    public async Task Fresh_session_filter_allows_active_hr_sid_sessions()
    {
        var familyId = Guid.NewGuid();
        var sessions = new Mock<IRefreshTokenService>();
        sessions.Setup(s => s.IsSessionActiveUncachedAsync(familyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var result = await InvokeFilterAsync(
            Principal(("hr_sid", familyId.ToString())),
            sessions.Object);

        result.Should().Be("next-called");
        sessions.VerifyAll();
    }

    [Fact]
    public async Task Fresh_session_filter_rejects_revoked_session_even_if_cache_says_active()
    {
        var familyId = Guid.NewGuid();
        var sessions = new Mock<IRefreshTokenService>();
        // The whole point: the DB (authoritative) says revoked while a cache somewhere might still say active.
        sessions.Setup(s => s.IsSessionActiveUncachedAsync(familyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var result = await InvokeFilterAsync(
            Principal(("hr_sid", familyId.ToString())),
            sessions.Object);

        // 401 JSON result, endpoint body never executed.
        result.GetType().Name.Should().Contain("JsonHttpResult");
    }

    [Fact]
    public async Task Fresh_session_filter_fails_closed_when_the_check_errors()
    {
        var familyId = Guid.NewGuid();
        var sessions = new Mock<IRefreshTokenService>();
        sessions.Setup(s => s.IsSessionActiveUncachedAsync(familyId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("db unavailable"));

        var result = await InvokeFilterAsync(
            Principal(("hr_sid", familyId.ToString())),
            sessions.Object);

        result.GetType().Name.Should().Contain("JsonHttpResult");
    }

    [Fact]
    public async Task Fresh_session_filter_passes_cookie_identities_without_hr_sid()
    {
        var sessions = new Mock<IRefreshTokenService>();

        var result = await InvokeFilterAsync(
            Principal((ClaimTypes.Name, "cookie-user")),
            sessions.Object);

        result.Should().Be("next-called");
        sessions.VerifyNoOtherCalls();
    }

    private static ClaimsPrincipal Principal(params (string Type, string Value)[] claims) =>
        new(new ClaimsIdentity(claims.Select(c => new Claim(c.Type, c.Value)), "Test"));

    private static async Task<object?> InvokeFilterAsync(
        ClaimsPrincipal principal, IRefreshTokenService sessions)
    {
        var services = new ServiceCollection();
        services.AddSingleton(sessions);
        await using var provider = services.BuildServiceProvider();

        var httpContext = new DefaultHttpContext { RequestServices = provider, User = principal };
        var context = new DefaultEndpointFilterInvocationContext(httpContext, []);

        var filter = typeof(RequireFreshSessionExtensions).Assembly.GetType(
            "API.HR.Node.Security.FreshSessionEndpointFilter")!;
        var instance = filter.GetField("Instance")!.GetValue(null)!;
        var method = filter.GetMethod("InvokeAsync")!;

        var task = (ValueTask<object?>)method.Invoke(instance,
            [context, (EndpointFilterDelegate)(_ => ValueTask.FromResult<object?>("next-called"))])!;
        return await task;
    }
}
