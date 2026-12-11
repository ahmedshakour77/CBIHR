using API.HR.Node.Contracts;
using API.HR.Node.Data;
using API.HR.Node.Data.Financial;
using API.HR.Node.Data.Notifications;
using API.HR.Node.Services.Financial;
using API.HR.Node.Services.Notifications;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace API.HR.Node.Tests;

/// <summary>
/// P0-Final (FC-10): financial idempotency key semantics and notification dedup,
/// using EF InMemory test doubles. (Concurrent-path guarantees are enforced by SQL
/// Server unique indexes and covered by the LocalDB integration suite.)
/// </summary>
public sealed class TransactionSafetyTests
{
    private static ApplicationDbContext NewDb() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"FC10_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options);

    [Fact]
    public async Task Financial_idempotency_key_with_different_amount_is_rejected()
    {
        await using var db = NewDb();
        db.Employees.Add(new Employee { Id = 71, EmployeeID = "FC10-71", Name = "موظف اصطناعي" });
        await db.SaveChangesAsync();
        var service = new EmployeeFinancialService(db, NullLogger<EmployeeFinancialService>.Instance);

        var key = Guid.NewGuid().ToString("N");
        var first = await service.AddTransactionAsync(71, FinancialTransactionType.Deposit, 100m, idempotencyKey: key);

        var act = () => service.AddTransactionAsync(71, FinancialTransactionType.Deposit, 250m, idempotencyKey: key);
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*FINANCIAL_IDEMPOTENCY_MISMATCH*");

        (await db.EmployeeBalanceTransactions.CountAsync()).Should().Be(1, "the different-content request must not be recorded");
        (await db.EmployeeFinancialAccounts.SingleAsync()).Balance.Should().Be(100m);
    }

    [Fact]
    public async Task Financial_idempotency_key_with_different_type_is_rejected()
    {
        await using var db = NewDb();
        db.Employees.Add(new Employee { Id = 72, EmployeeID = "FC10-72", Name = "موظف اصطناعي" });
        await db.SaveChangesAsync();
        var service = new EmployeeFinancialService(db, NullLogger<EmployeeFinancialService>.Instance);

        var key = Guid.NewGuid().ToString("N");
        await service.AddTransactionAsync(72, FinancialTransactionType.Deposit, 100m, idempotencyKey: key);

        var act = () => service.AddTransactionAsync(72, FinancialTransactionType.Withdrawal, 100m, idempotencyKey: key);
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*FINANCIAL_IDEMPOTENCY_MISMATCH*");

        (await db.EmployeeBalanceTransactions.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Financial_idempotency_key_with_same_content_replays_original()
    {
        await using var db = NewDb();
        db.Employees.Add(new Employee { Id = 73, EmployeeID = "FC10-73", Name = "موظف اصطناعي" });
        await db.SaveChangesAsync();
        var service = new EmployeeFinancialService(db, NullLogger<EmployeeFinancialService>.Instance);

        var key = Guid.NewGuid().ToString("N");
        var first = await service.AddTransactionAsync(73, FinancialTransactionType.Deposit, 100m, idempotencyKey: key);
        var replay = await service.AddTransactionAsync(73, FinancialTransactionType.Deposit, 100m, idempotencyKey: key);

        replay.Id.Should().Be(first.Id);
        (await db.EmployeeBalanceTransactions.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Notification_with_same_dedup_key_is_stored_once()
    {
        await using var db = NewDb();
        var notifications = new NotificationService(db, NullLogger<NotificationService>.Instance);

        var first = await notifications.SendAsync("user-1", "عنوان", "رسالة", NotificationType.Workflow,
            dedupKey: "wf-task:1:2:user-1");
        var second = await notifications.SendAsync("user-1", "عنوان", "رسالة", NotificationType.Workflow,
            dedupKey: "wf-task:1:2:user-1");

        second.Id.Should().Be(first.Id);
        (await db.UserNotifications.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Notification_without_dedup_key_keeps_previous_behaviour()
    {
        await using var db = NewDb();
        var notifications = new NotificationService(db, NullLogger<NotificationService>.Instance);

        await notifications.SendAsync("user-1", "a", "b");
        await notifications.SendAsync("user-1", "a", "b");

        (await db.UserNotifications.CountAsync()).Should().Be(2);
    }
}
