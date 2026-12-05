using MySqlConnector;
using AstralOath.Server.Battle;

namespace AstralOath.Server.Arena;

internal sealed class ArenaMatchTick(ArenaStore store, ArenaBattleCatalog catalog, ILogger<ArenaMatchTick> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!store.IsConfigured) return;
        string? cursor = null;
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                deadline.CancelAfter(TimeSpan.FromSeconds(8));
                try { cursor = await store.AdvanceMatchPage(catalog, cursor, deadline.Token); }
                catch (OperationCanceledException) when (deadline.IsCancellationRequested) { }
                catch (MySqlException error)
                {
                    logger.LogWarning("Arena authority tick failed with MySQL error {ErrorNumber}.", error.Number);
                }
                catch (ArenaProblem error)
                {
                    logger.LogWarning("Arena authority tick rejected stale match state ({Code}).", error.Code);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
