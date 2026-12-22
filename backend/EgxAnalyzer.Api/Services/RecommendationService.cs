using System.Text.Json;
using EgxAnalyzer.Api.Ai;
using EgxAnalyzer.Api.Analysis;
using EgxAnalyzer.Api.Data;
using EgxAnalyzer.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace EgxAnalyzer.Api.Services;

/// <summary>بيفحص كل الأسهم ويطلع أفضل الأوضاع الفنية الصعودية، ويخزّنها لليوم.</summary>
public class RecommendationService(AppDbContext db, IAiAnalyst ai, ILogger<RecommendationService> log)
{
    public const int TopN = 5;

    public async Task<int> GenerateAsync(CancellationToken ct)
    {
        var stocks = await db.Stocks.AsNoTracking().Where(s => s.Price > 0).ToListAsync(ct);
        var incomplete = !MarketClock.IsAfterClose();
        var candidates = new List<Candidate>();

        foreach (var stock in stocks)
        {
            var rawCandles = await db.Candles.AsNoTracking()
                .Where(c => c.Symbol == stock.Symbol && c.Close > 0)
                .OrderByDescending(c => c.Date).Take(320).ToListAsync(ct);
            rawCandles.Reverse();
            if (rawCandles.Count == 0) continue;
            var candles = CandleAdjuster.Adjust(rawCandles);

            var lastIncomplete = incomplete && candles[^1].Date == MarketClock.Today;
            var cand = RecommendationEngine.BuildCandidate(
                stock.Symbol, candles, stock.Price!.Value,
                new Fundamentals(stock.PriceEarnings, stock.ReturnOnEquity, stock.NetIncome), lastIncomplete);
            if (cand is not null) candidates.Add(cand);
        }

        var ranked = RecommendationEngine.Rank(candidates, TopN);
        var byStock = stocks.ToDictionary(s => s.Symbol);

        var summaries = new Dictionary<string, string>();
        string? model = null;
        if (ranked.Count > 0 && ai.IsConfigured)
        {
            try
            {
                var facts = ranked.Select(p =>
                {
                    var s = byStock[p.Candidate.Symbol];
                    return new PickFacts(s.Symbol, s.Name, s.Price!.Value, p.Score.Score,
                        p.Plan.Target1, p.Plan.Target2, p.Plan.StopLoss, p.Plan.RewardRisk, p.Score.Reasons);
                }).ToList();
                summaries = await ai.SummarizePicksAsync(facts, ct);
                model = ai.Model;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning("AI summaries failed, using rule-based reasons only: {Msg}", ex.Message);
            }
        }

        var date = MarketClock.Today;
        db.Recommendations.RemoveRange(await db.Recommendations.Where(r => r.Date == date).ToListAsync(ct));
        var rank = 1;
        foreach (var p in ranked)
        {
            var s = byStock[p.Candidate.Symbol];
            summaries.TryGetValue(s.Symbol.ToUpperInvariant(), out var summary);
            db.Recommendations.Add(new Recommendation
            {
                Date = date, Rank = rank++, Symbol = s.Symbol, Name = s.Name,
                Price = s.Price!.Value, Score = p.Score.Score,
                Target1 = p.Plan.Target1, Target2 = p.Plan.Target2, StopLoss = p.Plan.StopLoss, RewardRisk = p.Plan.RewardRisk,
                ReasonsJson = JsonSerializer.Serialize(p.Score.Reasons),
                Summary = summary, Model = summary is null ? null : model,
                CreatedAt = DateTime.UtcNow
            });
        }
        await db.SaveChangesAsync(ct);

        log.LogInformation("Recommendations generated: {Count} picks from {Scanned} scanned stocks", ranked.Count, candidates.Count);
        return ranked.Count;
    }
}
