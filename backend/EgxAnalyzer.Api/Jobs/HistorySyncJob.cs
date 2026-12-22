using EgxAnalyzer.Api.Data;
using EgxAnalyzer.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace EgxAnalyzer.Api.Jobs;

/// <summary>
/// تاريخ الأسهم: 5 سنين أول مرة، وبعد كده تحديث مرة في اليوم بعد الإغلاق (عشان الشمعة النهائية).
/// </summary>
public class HistorySyncJob(IServiceScopeFactory scopes, ILogger<HistorySyncJob> log) : BackgroundService
{
    private readonly Dictionary<string, DateOnly> _syncedOn = new();

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var hadStocks = false;
            try { hadStocks = await RunOnceAsync(ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning(ex, "History sync pass failed");
            }
            // لو الأسعار لسه ماجتش نحاول تاني بسرعة
            await Task.Delay(hadStocks ? TimeSpan.FromMinutes(30) : TimeSpan.FromSeconds(15), ct);
        }
    }

    private async Task<bool> RunOnceAsync(CancellationToken ct)
    {
        List<string> symbols;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            symbols = await db.Stocks.Select(s => s.Symbol).OrderBy(s => s).ToListAsync(ct);
        }
        if (symbols.Count == 0) return false;

        var today = MarketClock.Today;
        var afterClose = MarketClock.IsAfterClose();
        var done = 0;

        foreach (var symbol in symbols)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                var count = await db.Candles.CountAsync(c => c.Symbol == symbol, ct);
                // شمعة النهارده بتتسجل مع الأسعار قبل المزامنة، فلو حسبناها الفجوة اللي قبلها (التطبيق كان مقفول) مش هتبان
                var last = await db.Candles.Where(c => c.Symbol == symbol && c.Date < today).MaxAsync(c => (DateOnly?)c.Date, ct);

                string? range = null;
                if (count < 60) range = "5y";
                else if (last is { } l && l < today.AddDays(-5) && !(_syncedOn.TryGetValue(symbol, out var s0) && s0 == today))
                    range = (today.DayNumber - l.DayNumber) > 150 ? "5y" : "6mo";
                else if (afterClose && !(_syncedOn.TryGetValue(symbol, out var s1) && s1 == today))
                    range = "1mo";

                if (range is null) continue;

                await scope.ServiceProvider.GetRequiredService<MarketSyncService>()
                    .SyncHistoryAsync(symbol, range, ct);
                _syncedOn[symbol] = today;
                done++;
                await Task.Delay(400, ct); // مهلة بسيطة عشان مانتحظرش
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning("History sync failed for {Symbol}: {Msg}", symbol, ex.Message);
            }
        }
        if (done > 0) log.LogInformation("History sync pass done: {Done} symbols", done);
        return true;
    }
}
