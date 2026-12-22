using EgxAnalyzer.Api.Analysis;
using EgxAnalyzer.Api.Data;
using EgxAnalyzer.Api.Providers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace EgxAnalyzer.Api.Services;

/// <param name="ConfirmLevel">أعلى سعر في آخر 20 جلسة: النص التاني بعد إقفال فوقه.</param>
/// <param name="LastLow">أقل سعر في آخر 20 جلسة: إقفال تحته (أو تحت متوسط 50) = خروج.</param>
public record ScreenerPlan(double? ConfirmLevel, double? Sma50, double? LastLow);

public record ScreenerRow(string Symbol, string Name, string? NameAr, string? Sector, bool Sharia, double Price,
    IReadOnlyList<StepResult> Steps, ScreenerPlan Plan);

public record ScreenerReport(DateTime GeneratedAt, int BigTradeSessions, string? BigTradesFrom, string? BigTradesTo,
    IReadOnlyList<string> UnavailableSources, IReadOnlyList<ScreenerRow> Stocks);

/// <summary>بيشغّل فلتر الـ 8 خطوات على كل أسهم الجنيه. النتيجة بتتخزن عشان المصادر متتضربش كتير.</summary>
public class ScreenerService(AppDbContext db, IScreenerMarketProvider market, IMarketReportsProvider reports,
    MembershipStore members, IMemoryCache cache, ILogger<ScreenerService> log)
{
    private const int SwingSessions = 20;
    /// <summary>20 جلسة = 4 أسابيع، والباقي هامش إجازات. أقدم من كده يبقى التاريخ المحلي فيه فجوة.</summary>
    private const int SwingMaxDays = 40;
    private static readonly TimeSpan MarketTtl = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ReportsTtl = TimeSpan.FromMinutes(30);

    public async Task<ScreenerReport> RunAsync(CancellationToken ct)
    {
        if (cache.TryGetValue("screener", out ScreenerReport? hit) && hit is not null) return hit;

        var bigTask = LoadAsync("bigmoney", reports.GetBigTradesAsync, ct);
        var newsTask = LoadAsync("disclosures", reports.GetDisclosuresAsync, ct);
        var resultsTask = LoadAsync("results", reports.GetResultsAsync, ct);
        var stocks = await market.GetAsync(ct);
        var inputs = new ScreenerInputs(MarketClock.Today, await bigTask, await newsTask, await resultsTask);

        var known = await db.Stocks.AsNoTracking().ToDictionaryAsync(s => s.Symbol, ct);
        members.Apply(known.Values.ToList());
        var swings = await RecentSwingsAsync(ct);

        var rows = stocks.Select(s =>
        {
            var info = known.GetValueOrDefault(s.Symbol);
            var swing = swings.GetValueOrDefault(s.Symbol);
            return new ScreenerRow(s.Symbol, s.Name, info?.NameAr, info?.Sector, info?.Sharia ?? false, s.Price,
                StepScreener.Evaluate(s, inputs), new ScreenerPlan(swing?.High, s.Sma50, swing?.Low));
        }).ToList();

        var since = inputs.Today.AddDays(-StepScreener.BigTradesDays);
        var sessions = inputs.BigTrades?.Sessions.Where(d => d >= since).Order().ToList() ?? [];
        var unavailable = new List<string>();
        if (inputs.BigTrades is null) unavailable.Add("صفقات الكبار");
        if (inputs.Disclosures is null) unavailable.Add("الإفصاحات");
        if (inputs.Results is null) unavailable.Add("نتايج الشركات");

        var report = new ScreenerReport(DateTime.UtcNow, sessions.Count,
            sessions.Count > 0 ? sessions[0].ToString("yyyy-MM-dd") : null,
            sessions.Count > 0 ? sessions[^1].ToString("yyyy-MM-dd") : null, unavailable, rows);
        cache.Set("screener", report, MarketTtl);
        return report;
    }

    /// <summary>لو المصدر وقع بنرجّع null، والخطوة بتبقى "محتاجة مراجعة" بدل ما الصفحة كلها تقع.</summary>
    private async Task<T?> LoadAsync<T>(string key, Func<CancellationToken, Task<T>> load, CancellationToken ct) where T : class
    {
        var cacheKey = $"screener:{key}";
        if (cache.TryGetValue(cacheKey, out T? hit)) return hit;
        try
        {
            return cache.Set(cacheKey, await load(ct), ReportsTtl);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException or FormatException)
        {
            log.LogWarning("Screener source {Source} unavailable: {Msg}", key, ex.Message);
            return null;
        }
    }

    private record Swing(double High, double Low);

    private async Task<Dictionary<string, Swing>> RecentSwingsAsync(CancellationToken ct)
    {
        var since = MarketClock.Today.AddDays(-SwingMaxDays);
        var candles = await db.Candles.AsNoTracking().Where(c => c.Date >= since && c.Close > 0).ToListAsync(ct);
        return candles.GroupBy(c => c.Symbol).Where(g => g.Count() >= SwingSessions).ToDictionary(g => g.Key, g =>
        {
            var recent = CandleAdjuster.Adjust(g.OrderBy(c => c.Date).ToList()).TakeLast(SwingSessions).ToList();
            return new Swing(recent.Max(c => c.High), recent.Min(c => c.Low));
        });
    }
}
