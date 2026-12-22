using EgxAnalyzer.Api.Services;

namespace EgxAnalyzer.Api.Jobs;

/// <summary>تحديث الأسعار: عند التشغيل، وكل 5 دقايق وقت الجلسة.</summary>
public class QuoteRefreshJob(IServiceScopeFactory scopes, ILogger<QuoteRefreshJob> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var first = true;
        while (!ct.IsCancellationRequested)
        {
            if (first || MarketClock.IsSessionWindow())
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<MarketSyncService>().RefreshQuotesAsync(ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    log.LogWarning(ex, "Quote refresh failed");
                }
                first = false;
            }
            await Task.Delay(TimeSpan.FromMinutes(5), ct);
        }
    }
}
