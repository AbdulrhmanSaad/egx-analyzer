using EgxAnalyzer.Api.Data;
using EgxAnalyzer.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace EgxAnalyzer.Api.Jobs;

/// <summary>
/// بيولّد ترشيحات اليوم الساعة 8 مساءً بتوقيت القاهرة (في أيام التداول).
/// لو التطبيق اتشغّل بعد 8 ومفيش ترشيحات لليوم، بيولّدها فورًا.
/// </summary>
public class DailyRecommendationJob(IServiceScopeFactory scopes, ILogger<DailyRecommendationJob> log) : BackgroundService
{
    public const int RunHour = 20;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var now = MarketClock.Now;
                if (MarketClock.IsTradingDay(now) && now.Hour >= RunHour && !await HasTodayAsync(ct))
                {
                    // استنى لحد ما بيانات اليوم تكون موجودة (الأسعار والتاريخ)
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<RecommendationService>().GenerateAsync(ct);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning(ex, "Daily recommendation run failed; will retry");
                await Task.Delay(TimeSpan.FromMinutes(10), ct); // لو فشل نحاول تاني بعد 10 دقايق
                continue;
            }
            await Task.Delay(TimeSpan.FromMinutes(1), ct);
        }
    }

    private async Task<bool> HasTodayAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var today = MarketClock.Today;
        return await db.Recommendations.AnyAsync(r => r.Date == today, ct);
    }
}
