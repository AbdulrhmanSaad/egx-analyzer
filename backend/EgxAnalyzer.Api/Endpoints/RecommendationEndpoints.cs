using System.Text.Json;
using EgxAnalyzer.Api.Ai;
using EgxAnalyzer.Api.Analysis;
using EgxAnalyzer.Api.Data;
using EgxAnalyzer.Api.Domain;
using EgxAnalyzer.Api.Jobs;
using EgxAnalyzer.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace EgxAnalyzer.Api.Endpoints;

public static class RecommendationEndpoints
{
    public record PickDto(int Rank, string Symbol, string Name, string? NameAr, bool Sharia, double Price, double Score,
        double Target1, double Target2, double StopLoss, double RewardRisk, double UpsidePct,
        string[] Reasons, string? Summary);

    public record TrackPickDto(string Date, int Rank, string Symbol, string Name, string? NameAr,
        double Price, double Target1, double Target2, double StopLoss, double Score,
        OutcomeKind Outcome, int Days, double ReturnPct, double MaxGainPct, double MaxDrawdownPct,
        bool ReachedTarget2, string? ExitDate, double? LastClose);

    public record TrackRecordDto(int Horizon, OutcomeStats Stats, List<TrackPickDto> Picks);

    private static readonly SemaphoreSlim BacktestGate = new(1, 1);

    public record BatchDto(string Date, DateTime CreatedAt, string? Model, string NextRunAt,
        List<PickDto> Picks, string Disclaimer);

    public static void MapRecommendationEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/recommendations");

        // آخر دفعة ترشيحات (أو 204 لو لسه مفيش)
        g.MapGet("", async (AppDbContext db, MembershipStore members, CancellationToken ct) =>
        {
            var latest = await db.Recommendations.AsNoTracking().OrderByDescending(r => r.Date)
                .Select(r => (DateOnly?)r.Date).FirstOrDefaultAsync(ct);
            if (latest is null) return Results.NoContent();

            var rows = await db.Recommendations.AsNoTracking().Where(r => r.Date == latest).OrderBy(r => r.Rank).ToListAsync(ct);
            return Results.Ok(ToBatch(rows, await ArabicNames(db, rows, ct), members));
        });

        // سجل نتائج الترشيحات الفعلية: كل ترشيح اتحفظ، ونشوف وصل الهدف ولا ضرب الوقف
        g.MapGet("/track-record", async (AppDbContext db, int? days, int? horizon, CancellationToken ct) =>
        {
            var h = Math.Clamp(horizon ?? OutcomeEvaluator.DefaultHorizon, 3, 30);
            var since = MarketClock.Today.AddDays(-Math.Clamp(days ?? 365, 7, 1000));
            var recs = await db.Recommendations.AsNoTracking().Where(r => r.Date >= since)
                .OrderByDescending(r => r.Date).ThenBy(r => r.Rank).ToListAsync(ct);
            if (recs.Count == 0) return Results.Ok(new TrackRecordDto(h, OutcomeStatsCalculator.Compute([]), []));

            var symbols = recs.Select(r => r.Symbol).Distinct().ToList();
            var minDate = recs.Min(r => r.Date);
            var candles = (await db.Candles.AsNoTracking().Where(c => symbols.Contains(c.Symbol) && c.Date >= minDate).ToListAsync(ct))
                .GroupBy(c => c.Symbol).ToDictionary(g => g.Key, g => g.OrderBy(c => c.Date).ToList());
            var arabic = await db.Stocks.AsNoTracking().Where(s => symbols.Contains(s.Symbol)).ToDictionaryAsync(s => s.Symbol, s => s.NameAr, ct);

            var picks = new List<TrackPickDto>();
            var results = new List<OutcomeResult>();
            foreach (var r in recs)
            {
                var raw = candles.GetValueOrDefault(r.Symbol) ?? [];
                var adj = CandleAdjuster.Adjust(raw);
                // لو حصل انقسام بعد الترشيح، السعر والهدف والوقف المتخزنين بالسعر القديم؛ بنحوّلهم لمستوى الشموع المعدّلة
                var k = CandleAdjuster.FactorAt(raw, adj, r.Date);
                var future = adj.Where(c => c.Date > r.Date).ToList();
                var o = OutcomeEvaluator.Evaluate(r.Price * k, r.Target1 * k, r.Target2 * k, r.StopLoss * k, future, h);
                results.Add(o);
                picks.Add(new TrackPickDto(r.Date.ToString("yyyy-MM-dd"), r.Rank, r.Symbol, r.Name, arabic.GetValueOrDefault(r.Symbol),
                    r.Price, r.Target1, r.Target2, r.StopLoss, r.Score, o.Kind, o.Days, o.ReturnPct, o.MaxGainPct, o.MaxDrawdownPct,
                    o.ReachedTarget2, o.ExitDate?.ToString("yyyy-MM-dd"), future.Count > 0 ? future[^1].Close / k : null));
            }
            return Results.Ok(new TrackRecordDto(h, OutcomeStatsCalculator.Compute(results), picks));
        });

        // اختبار تاريخي: نفس القواعد على أيام ماضية. بياخد وقت (عشرات الثواني) فبيتخزن ساعة.
        g.MapGet("/backtest", async (AppDbContext db, IMemoryCache cache, int? sessions, int? step, int? horizon, int? top, bool? refresh, CancellationToken ct) =>
        {
            var s = Math.Clamp(sessions ?? 250, 20, 1000);
            var st = Math.Clamp(step ?? 5, 1, 20);
            var h = Math.Clamp(horizon ?? OutcomeEvaluator.DefaultHorizon, 3, 30);
            var n = Math.Clamp(top ?? RecommendationService.TopN, 1, 10);
            var key = $"backtest:{s}:{st}:{h}:{n}";

            if (refresh != true && cache.TryGetValue(key, out BacktestResult? hit) && hit is not null) return Results.Ok(hit);

            await BacktestGate.WaitAsync(ct);
            try
            {
                if (refresh != true && cache.TryGetValue(key, out hit) && hit is not null) return Results.Ok(hit);

                var symbols = (await db.Stocks.AsNoTracking().Select(x => x.Symbol).ToListAsync(ct)).ToHashSet();
                var rows = await db.Candles.AsNoTracking().Where(c => c.Close > 0).OrderBy(c => c.Symbol).ThenBy(c => c.Date).ToListAsync(ct);
                var bySymbol = rows.Where(c => symbols.Contains(c.Symbol)).GroupBy(c => c.Symbol)
                    .ToDictionary(g => g.Key, g => CandleAdjuster.Adjust(g.ToList()));

                var result = await Task.Run(() => Backtester.Run(bySymbol, s, st, h, n, ct), ct);
                cache.Set(key, result, TimeSpan.FromHours(1));
                return Results.Ok(result);
            }
            finally { BacktestGate.Release(); }
        });

        // توليد يدوي (بيستبدل ترشيحات النهارده)
        g.MapPost("/refresh", async (AppDbContext db, MembershipStore members, RecommendationService svc, CancellationToken ct) =>
        {
            await svc.GenerateAsync(ct);
            var today = MarketClock.Today;
            var rows = await db.Recommendations.AsNoTracking().Where(r => r.Date == today).OrderBy(r => r.Rank).ToListAsync(ct);
            return Results.Ok(ToBatch(rows, await ArabicNames(db, rows, ct), members));
        });
    }

    private static async Task<Dictionary<string, string?>> ArabicNames(AppDbContext db, List<Recommendation> rows, CancellationToken ct)
    {
        var symbols = rows.Select(r => r.Symbol).ToList();
        return await db.Stocks.AsNoTracking().Where(s => symbols.Contains(s.Symbol))
            .ToDictionaryAsync(s => s.Symbol, s => s.NameAr, ct);
    }

    private static BatchDto ToBatch(List<Recommendation> rows, Dictionary<string, string?> arabic, MembershipStore members) => new(
        (rows.FirstOrDefault()?.Date ?? MarketClock.Today).ToString("yyyy-MM-dd"),
        rows.Count > 0 ? DateTime.SpecifyKind(rows[0].CreatedAt, DateTimeKind.Utc) : DateTime.UtcNow,
        rows.FirstOrDefault(r => r.Model is not null)?.Model,
        MarketClock.NextRun(DailyRecommendationJob.RunHour).ToString("yyyy-MM-dd HH:mm"),
        rows.Select(r => new PickDto(r.Rank, r.Symbol, r.Name, arabic.GetValueOrDefault(r.Symbol), members.IsSharia(r.Symbol), r.Price, r.Score, r.Target1, r.Target2, r.StopLoss,
            r.RewardRisk, Math.Round((r.Target1 - r.Price) / r.Price * 100, 1),
            JsonSerializer.Deserialize<string[]>(r.ReasonsJson) ?? [], r.Summary)).ToList(),
        "ترشيحات آلية مبنية على قواعد فنية، وليست توصية بالشراء أو البيع ولا ضمانًا لأي ارتفاع. الالتزام بوقف الخسارة والتنويع مسؤوليتك.");
}
