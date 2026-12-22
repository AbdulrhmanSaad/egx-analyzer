using System.Text.Json;
using EgxAnalyzer.Api.Ai;
using EgxAnalyzer.Api.Analysis;
using EgxAnalyzer.Api.Data;
using EgxAnalyzer.Api.Domain;
using EgxAnalyzer.Api.Providers;
using EgxAnalyzer.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace EgxAnalyzer.Api.Endpoints;

public static class StockEndpoints
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public record StockListItem(string Symbol, string Name, string? NameAr, string? Sector, double? Price,
        double? ChangePercent, double? Volume, double? MarketCap, double? PriceEarnings,
        bool Egx30, bool Egx70, bool Egx100, bool Sharia);

    public record CandleDto(string Date, double Open, double High, double Low, double Close, double Volume,
        double? Sma20, double? Sma50, double? Sma200);

    public record AnalysisDto(string Symbol, string Date, string Model, DateTime CreatedAt,
        AiAnalysisResult Analysis, string Disclaimer);

    public static void MapStockEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/market/summary", async (AppDbContext db, MembershipStore members, IIndexProvider indexProvider, IMemoryCache cache, CancellationToken ct) =>
        {
            var entities = await db.Stocks.AsNoTracking()
                .Where(s => s.Price != null && s.ChangePercent != null).ToListAsync(ct);
            members.Apply(entities);
            var rows = entities.Select(ToItem).ToList();
            var traded = rows.Where(s => s.Volume > 0).ToList();
            var updated = await db.Stocks.MaxAsync(s => s.QuoteUpdatedAt, ct);

            // المؤشرات بتتخزن دقيقة؛ لو المصدر وقع نكمّل من غيرها
            List<IndexQuote> indices = [];
            try
            {
                indices = await cache.GetOrCreateAsync("indices", e =>
                {
                    e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
                    return indexProvider.GetAsync(ct);
                }) ?? [];
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException) { }

            var tradingDate = indices.Select(i => i.TradingDate).FirstOrDefault(d => d is not null);
            var nowCairo = MarketClock.Now;
            var session = MarketClock.GetSession(nowCairo, tradingDate);

            return new
            {
                updatedAt = updated,
                sessionOpen = session.Phase == MarketClock.SessionPhase.Open,
                session = new
                {
                    phase = session.Phase.ToString(),
                    nextEvent = session.NextEvent,
                    nextEventAtUtc = DateTime.SpecifyKind(MarketClock.CairoToUtc(session.NextEventCairo), DateTimeKind.Utc),
                    nowUtc = DateTime.UtcNow,
                    openTime = MarketClock.OpenAt.ToString(@"hh\:mm"),
                    closeTime = MarketClock.CloseAt.ToString(@"hh\:mm"),
                    lastTradingDate = tradingDate?.ToString("yyyy-MM-dd")
                },
                indices,
                breadth = new
                {
                    up = rows.Count(s => s.ChangePercent > 0),
                    down = rows.Count(s => s.ChangePercent < 0),
                    flat = rows.Count(s => s.ChangePercent == 0),
                    total = rows.Count
                },
                totals = new
                {
                    tradedStocks = traded.Count,
                    volume = traded.Sum(s => s.Volume ?? 0),
                    value = traded.Sum(s => (s.Volume ?? 0) * (s.Price ?? 0))
                },
                gainers = traded.OrderByDescending(s => s.ChangePercent).Take(5),
                losers = traded.OrderBy(s => s.ChangePercent).Take(5),
                mostActive = traded.OrderByDescending(s => s.Volume * s.Price).Take(5)
            };
        });

        // معلومات مصدر ومواعيد قوايم المؤشرات والشريعة (عشان الواجهة تنبّه إنها غير رسمية)
        api.MapGet("/memberships", async (AppDbContext db, MembershipStore members, CancellationToken ct) =>
            members.Info(await db.Stocks.AsNoTracking().ToListAsync(ct)));

        api.MapGet("/stocks", async (AppDbContext db, MembershipStore members, string? search, string? sector, CancellationToken ct) =>
        {
            var q = db.Stocks.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var like = $"%{search.Trim()}%";
                q = q.Where(s => EF.Functions.Like(s.Symbol, like) || EF.Functions.Like(s.Name, like)
                                 || (s.NameAr != null && EF.Functions.Like(s.NameAr, like)));
            }
            if (!string.IsNullOrWhiteSpace(sector)) q = q.Where(s => s.Sector == sector);
            var list = await q.OrderBy(s => s.Symbol).ToListAsync(ct);
            members.Apply(list);
            return list.Select(ToItem).ToList();
        });

        api.MapGet("/stocks/{symbol}", async (string symbol, AppDbContext db, MembershipStore members, CancellationToken ct) =>
        {
            var s = await db.Stocks.AsNoTracking().FirstOrDefaultAsync(x => x.Symbol == symbol.ToUpper(), ct);
            if (s is null) return Results.NotFound();
            members.Apply(s);
            return Results.Ok(s);
        });

        api.MapGet("/stocks/{symbol}/candles", async (string symbol, string? range, StockAnalysisService svc, CancellationToken ct) =>
        {
            var ctx = await svc.BuildAsync(symbol, ct);
            if (ctx is null) return Results.NotFound();

            var take = range switch { "6m" => 130, "1y" => 260, "2y" => 520, _ => int.MaxValue };
            var skip = Math.Max(0, ctx.Candles.Count - take);
            var series = ctx.Indicators?.Series;
            var dto = ctx.Candles.Select((c, i) => new CandleDto(
                c.Date.ToString("yyyy-MM-dd"), c.Open, c.High, c.Low, c.Close, c.Volume,
                series?.Sma20[i], series?.Sma50[i], series?.Sma200[i])).Skip(skip);
            return Results.Ok(dto);
        });

        api.MapGet("/stocks/{symbol}/indicators", async (string symbol, StockAnalysisService svc, CancellationToken ct) =>
        {
            var ctx = await svc.BuildAsync(symbol, ct);
            if (ctx is null) return Results.NotFound();
            return ctx.Indicators is null
                ? Results.Problem("بيانات التاريخ لسه مش كفاية لحساب المؤشرات.", statusCode: 409)
                : Results.Ok(ctx.Indicators.Snapshot);
        });

        api.MapGet("/stocks/{symbol}/levels", async (string symbol, StockAnalysisService svc, CancellationToken ct) =>
        {
            var ctx = await svc.BuildAsync(symbol, ct);
            if (ctx is null) return Results.NotFound();
            return ctx.Levels is null
                ? Results.Problem("بيانات التاريخ لسه مش كفاية لحساب الدعوم والمقاومات.", statusCode: 409)
                : Results.Ok(ctx.Levels);
        });

        // خطة التداول (هدفين ووقف خسارة) من الدعوم والمقاومات، لحاسبة الميزانية
        api.MapGet("/stocks/{symbol}/plan", async (string symbol, StockAnalysisService svc, CancellationToken ct) =>
        {
            var ctx = await svc.BuildAsync(symbol, ct);
            if (ctx is null) return Results.NotFound();
            if (ctx.Levels is null || ctx.Indicators?.Snapshot.Atr14 is not > 0)
                return Results.Problem("بيانات التاريخ لسه مش كفاية لحساب الخطة.", statusCode: 409);

            var plan = RecommendationScorer.Plan(ctx.Price, ctx.Indicators.Snapshot.Atr14.Value, ctx.Levels);
            return Results.Ok(new { price = ctx.Price, plan.Target1, plan.Target2, plan.StopLoss, plan.RewardRisk, plan.UpsidePct });
        });

        api.MapGet("/stocks/{symbol}/news", async (string symbol, AppDbContext db, INewsProvider news, CancellationToken ct) =>
        {
            var s = await db.Stocks.AsNoTracking().FirstOrDefaultAsync(x => x.Symbol == symbol.ToUpper(), ct);
            if (s is null) return Results.NotFound();
            return Results.Ok(await LoadNewsAsync(db, news, s, ct));
        });

        api.MapGet("/stocks/{symbol}/analysis", async (string symbol, AppDbContext db, CancellationToken ct) =>
        {
            var sym = symbol.ToUpper();
            var row = await db.AiAnalyses.AsNoTracking().FirstOrDefaultAsync(a => a.Symbol == sym && a.Date == MarketClock.Today, ct);
            return row is null ? Results.NoContent() : Results.Ok(ToDto(row));
        });

        api.MapPost("/stocks/{symbol}/analysis/refresh", async (string symbol, AppDbContext db, StockAnalysisService svc,
            INewsProvider news, IAiAnalyst ai, CancellationToken ct) =>
        {
            var ctx = await svc.BuildAsync(symbol, ct);
            if (ctx is null) return Results.NotFound();
            if (ctx.Indicators is null || ctx.Levels is null)
                return Results.Problem("بيانات التاريخ لسه مش كفاية للتحليل.", statusCode: 409);

            try
            {
                var headlines = await LoadNewsAsync(db, news, ctx.Stock, ct);
                var result = await ai.AnalyzeAsync(ctx,
                    headlines.Select(h => new NewsHeadline(h.Title, h.Url, h.Source, h.PublishedAt)).ToList(), ct);

                var today = MarketClock.Today;
                var row = await db.AiAnalyses.FirstOrDefaultAsync(a => a.Symbol == ctx.Stock.Symbol && a.Date == today, ct);
                if (row is null) db.AiAnalyses.Add(row = new AiAnalysis { Symbol = ctx.Stock.Symbol, Date = today });
                row.Model = ai.Model;
                row.Json = JsonSerializer.Serialize(result, Web);
                row.CreatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
                return Results.Ok(ToDto(row));
            }
            catch (AiNotConfiguredException ex)
            {
                return Results.Problem(ex.Message, statusCode: 503);
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.ClientModel.ClientResultException or JsonException)
            {
                return Results.Problem($"فشل توليد التحليل: {ex.Message}", statusCode: 502);
            }
        });
    }

    private static StockListItem ToItem(Stock s) =>
        new(s.Symbol, s.Name, s.NameAr, s.Sector, s.Price, s.ChangePercent, s.Volume, s.MarketCap, s.PriceEarnings,
            s.Egx30, s.Egx70, s.Egx100, s.Sharia);

    private static AnalysisDto ToDto(AiAnalysis a) => new(a.Symbol, a.Date.ToString("yyyy-MM-dd"), a.Model,
        DateTime.SpecifyKind(a.CreatedAt, DateTimeKind.Utc),
        JsonSerializer.Deserialize<AiAnalysisResult>(a.Json, Web)!, PromptBuilder.Disclaimer);

    private static readonly HashSet<string> NameNoise = new(StringComparer.OrdinalIgnoreCase)
        { "co", "co.", "company", "s.a.e", "s.a.e.", "sae", "for", "the", "and", "&", "of", "egypt", "egyptian", "holding", "group", "corp", "corporation" };

    /// <summary>استعلامات بالترتيب: اسم الشركة (أول كلمتين) بين علامتي تنصيص، وبعدين الاسم كامل. آخر 90 يوم.</summary>
    public static List<string> NewsQueries(Stock s)
    {
        var name = s.Name;
        var cut = name.IndexOfAny(['(', '-']);
        if (cut > 3) name = name[..cut];

        var words = name.Split([' ', ',', '.'], StringSplitOptions.RemoveEmptyEntries)
            .Where(w => !NameNoise.Contains(w)).ToList();
        if (words.Count == 0) words = [s.Symbol];

        return
        [
            $"\"{string.Join(' ', words.Take(2))}\" when:90d",
            $"{string.Join(' ', words.Take(4))} when:90d"
        ];
    }

    private static async Task<List<NewsItem>> LoadNewsAsync(AppDbContext db, INewsProvider provider, Stock s, CancellationToken ct)
    {
        var fresh = DateTime.UtcNow.AddHours(-1);
        var cached = await db.NewsItems.Where(n => n.Symbol == s.Symbol).OrderByDescending(n => n.PublishedAt).ToListAsync(ct);
        if (cached.Count > 0 && cached.Max(n => n.FetchedAt) > fresh) return cached.Take(20).ToList();

        try
        {
            var items = new List<NewsHeadline>();
            foreach (var q in NewsQueries(s))
            {
                items = (await provider.SearchAsync(q, ct)).Take(20).ToList();
                if (items.Count >= 3) break;
            }
            db.NewsItems.RemoveRange(cached);
            var rows = items.Select(h => new NewsItem
            {
                Symbol = s.Symbol, Title = h.Title, Url = h.Url, Source = h.Source,
                PublishedAt = h.PublishedAt, FetchedAt = DateTime.UtcNow
            }).ToList();
            db.NewsItems.AddRange(rows);
            await db.SaveChangesAsync(ct);
            return rows;
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Xml.XmlException)
        {
            return cached.Take(20).ToList(); // لو المصدر وقع نرجّع القديم
        }
    }
}
