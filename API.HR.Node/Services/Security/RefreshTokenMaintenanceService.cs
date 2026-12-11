namespace API.HR.Node.Services.Security;

/// <summary>
/// P0-04 / P0-05 retention: prunes expired and long-used refresh token rows once a day,
/// so the table holds only what forensic review needs (see ApiSessionOptions.RetainUsedTokensFor).
/// </summary>
public sealed class RefreshTokenMaintenanceService(
    IServiceScopeFactory scopeFactory,
    ILogger<RefreshTokenMaintenanceService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Let startup (migrations, seeding) finish first.
        try { await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken); }
        catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var service = scope.ServiceProvider.GetRequiredService<IRefreshTokenService>();
                var removed = await service.PruneAsync(stoppingToken);
                if (removed > 0)
                {
                    logger.LogInformation("Pruned {Count} expired refresh token record(s).", removed);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Refresh token pruning failed; will retry at the next interval.");
            }

            try { await Task.Delay(Interval, stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }
}
