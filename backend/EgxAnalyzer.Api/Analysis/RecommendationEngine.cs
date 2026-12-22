using EgxAnalyzer.Api.Domain;

namespace EgxAnalyzer.Api.Analysis;

public record Fundamentals(double? PriceEarnings, double? ReturnOnEquity, double? NetIncome);

public record Candidate(string Symbol, PickFeatures Features, double Atr, LevelsResult Levels);

public record ScoredPick(Candidate Candidate, PickPlan Plan, PickScore Score);

/// <summary>
/// منطق اختيار الأسهم المرشّحة، مشترك بين الترشيحات الحية والاختبار التاريخي (Backtest)،
/// عشان نفس القواعد بالظبط هي اللي بتتقاس.
/// </summary>
public static class RecommendationEngine
{
    public const int MinCandles = 200;
    public const double MinDailyValue = 1_000_000; // حد أدنى للسيولة (جنيه/يوم)
    public const int MinActiveDays = 40;           // أيام تداول فعلي من آخر 60

    /// <param name="candles">مرتبة تصاعديًا وتنتهي في يوم التقييم (من غير أي بيانات مستقبلية).</param>
    public static Candidate? BuildCandidate(string symbol, IReadOnlyList<Candle> candles, double price,
        Fundamentals? fundamentals, bool lastCandleIncomplete)
    {
        if (candles.Count < MinCandles || price <= 0) return null;

        // جودة البيانات: سهم شموعه ثابتة بحجم صفر (مفيش تداول فعلي في المصدر) مبيتقيّمش
        if (candles.Skip(candles.Count - 60).Count(c => c.Volume > 0 && c.High > c.Low) < MinActiveDays) return null;

        var ind = IndicatorService.Compute(candles, price);
        if (ind is null) return null;
        var snap = ind.Snapshot;
        if ((snap.AvgVolume20 ?? 0) * price < MinDailyValue || snap.Atr14 is not > 0) return null;

        var levels = SupportResistanceService.Compute(candles, price, snap.Atr14, snap.Sma50, snap.Sma200, lastCandleIncomplete);
        if (levels is null) return null;

        var prior20High = candles.Skip(candles.Count - 21).Take(20).Max(c => c.High);
        var sma50 = ind.Series.Sma50;
        var rising = sma50[^1] is { } now && sma50[^11] is { } before && now > before;
        double? ret3m = candles.Count > 63 ? price / candles[^64].Close - 1 : null;

        var features = new PickFeatures(
            price, snap.Sma50, snap.Sma200, rising, snap.Rsi14, snap.MacdHistogram,
            Breakout20: price >= prior20High,
            VolumeRatio: snap.AvgVolume20 > 0 ? candles[^1].Volume / snap.AvgVolume20.Value : 0,
            ret3m, RsPercentile: 0,
            fundamentals?.PriceEarnings, fundamentals?.ReturnOnEquity, fundamentals?.NetIncome);

        return new Candidate(symbol, features, snap.Atr14.Value, levels);
    }

    /// <summary>بيحسب القوة النسبية بين المرشّحين، ويقيّم، ويرجّع أفضل <paramref name="topN"/>.</summary>
    public static List<ScoredPick> Rank(IReadOnlyList<Candidate> candidates, int topN)
    {
        var returns = candidates.Where(c => c.Features.Return3m is not null)
            .Select(c => c.Features.Return3m!.Value).OrderBy(x => x).ToList();

        return candidates
            .Select(c =>
            {
                var rs = c.Features.Return3m is { } r && returns.Count > 0
                    ? (double)returns.Count(x => x <= r) / returns.Count : 0.5;
                var f = c.Features with { RsPercentile = rs };
                var plan = RecommendationScorer.Plan(f.Price, c.Atr, c.Levels);
                return new ScoredPick(c with { Features = f }, plan, RecommendationScorer.Score(f, plan.RewardRisk));
            })
            .Where(x => x.Score.Eligible)
            .OrderByDescending(x => x.Score.Score).ThenByDescending(x => x.Plan.RewardRisk)
            .Take(topN)
            .ToList();
    }
}
