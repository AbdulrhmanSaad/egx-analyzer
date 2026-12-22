using EgxAnalyzer.Api.Domain;

namespace EgxAnalyzer.Api.Analysis;

public enum LevelKind { Swing, MovingAverage, Extreme52w, Pivot }
public enum Strength { Weak, Medium, Strong }

/// <param name="DistancePct">البعد عن السعر الحالي بالنسبة المئوية (سالب للدعوم).</param>
public record Level(double Price, LevelKind Kind, string Label, Strength Strength, int Touches, double DistancePct);

public record PivotSet(double P, double R1, double R2, double R3, double S1, double S2, double S3);

public record LevelsResult(
    double Price, double Atr,
    List<Level> Supports, List<Level> Resistances,
    PivotSet? DailyPivot, PivotSet? WeeklyPivot);

public static class SupportResistanceService
{
    private const int SwingWindow = 5;
    private const int Lookback = 252;
    private const int PerSide = 3;

    /// <param name="candles">مرتبة تصاعديًا بالتاريخ.</param>
    /// <param name="lastCandleIncomplete">آخر شمعة لسه متكملتش (الجلسة شغالة).</param>
    public static LevelsResult? Compute(IReadOnlyList<Candle> candles, double price, double? atr,
        double? sma50, double? sma200, bool lastCandleIncomplete)
    {
        if (candles.Count < IndicatorService.MinCandles || price <= 0) return null;

        var window = candles.TakeLast(Lookback).ToList();
        var effAtr = atr is > 0 ? atr.Value : price * 0.02;
        var tolerance = Math.Max(0.5 * effAtr, price * 0.005);

        var candidates = new List<Level>();
        candidates.AddRange(SwingClusters(window, tolerance, price));

        if (sma50 is > 0)
            candidates.Add(MakeLevel(sma50.Value, LevelKind.MovingAverage, "المتوسط 50", Strength.Medium, 0, price));
        if (sma200 is > 0)
            candidates.Add(MakeLevel(sma200.Value, LevelKind.MovingAverage, "المتوسط 200", Strength.Strong, 0, price));

        var hi = window.Max(c => c.High);
        var lo = window.Min(c => c.Low);
        candidates.Add(MakeLevel(hi, LevelKind.Extreme52w, "أعلى سعر خلال 52 أسبوع", Strength.Strong, 0, price));
        candidates.Add(MakeLevel(lo, LevelKind.Extreme52w, "أدنى سعر خلال 52 أسبوع", Strength.Strong, 0, price));

        var complete = lastCandleIncomplete ? candles.Take(candles.Count - 1).ToList() : candles.ToList();
        var daily = complete.Count > 0 ? Pivots(complete[^1].High, complete[^1].Low, complete[^1].Close) : null;
        var weekly = WeeklyPivot(candles);

        if (weekly is not null)
        {
            candidates.Add(MakeLevel(weekly.S1, LevelKind.Pivot, "دعم بيفوت أسبوعي S1", Strength.Weak, 0, price));
            candidates.Add(MakeLevel(weekly.S2, LevelKind.Pivot, "دعم بيفوت أسبوعي S2", Strength.Weak, 0, price));
            candidates.Add(MakeLevel(weekly.R1, LevelKind.Pivot, "مقاومة بيفوت أسبوعي R1", Strength.Weak, 0, price));
            candidates.Add(MakeLevel(weekly.R2, LevelKind.Pivot, "مقاومة بيفوت أسبوعي R2", Strength.Weak, 0, price));
        }

        var kept = Dedupe(candidates.Where(l => l.Price > 0), Math.Max(0.25 * effAtr, price * 0.003));

        var supports = kept.Where(l => l.Price < price).OrderByDescending(l => l.Price).Take(PerSide).ToList();
        var resistances = kept.Where(l => l.Price > price).OrderBy(l => l.Price).Take(PerSide).ToList();

        return new LevelsResult(price, effAtr, supports, resistances, daily, weekly);
    }

    public static PivotSet Pivots(double high, double low, double close)
    {
        var p = (high + low + close) / 3;
        return new PivotSet(
            P: p,
            R1: 2 * p - low, R2: p + (high - low), R3: high + 2 * (p - low),
            S1: 2 * p - high, S2: p - (high - low), S3: low - 2 * (high - p));
    }

    /// <summary>بيفوت الأسبوع السابق (الأسبوع يبدأ الأحد).</summary>
    public static PivotSet? WeeklyPivot(IReadOnlyList<Candle> candles)
    {
        static DateOnly WeekStart(DateOnly d) => d.AddDays(-(int)d.DayOfWeek);

        var currentWeek = WeekStart(candles[^1].Date);
        var prev = candles.Where(c => WeekStart(c.Date) < currentWeek).ToList();
        if (prev.Count == 0) return null;

        var prevWeek = WeekStart(prev[^1].Date);
        var w = prev.Where(c => WeekStart(c.Date) == prevWeek).ToList();
        return Pivots(w.Max(c => c.High), w.Min(c => c.Low), w[^1].Close);
    }

    private static List<Level> SwingClusters(IReadOnlyList<Candle> w, double tolerance, double price)
    {
        var n = w.Count;
        var avgVol = w.Average(c => c.Volume);
        if (avgVol <= 0) avgVol = 1;

        // (السعر، ترتيب الشمعة، حجمها)
        var swings = new List<(double Price, int Idx, double Vol)>();
        for (var i = SwingWindow; i < n - SwingWindow; i++)
        {
            var isHigh = true;
            var isLow = true;
            for (var j = i - SwingWindow; j <= i + SwingWindow; j++)
            {
                if (j == i) continue;
                if (w[j].High >= w[i].High) isHigh = false;
                if (w[j].Low <= w[i].Low) isLow = false;
            }
            if (isHigh) swings.Add((w[i].High, i, w[i].Volume));
            if (isLow) swings.Add((w[i].Low, i, w[i].Volume));
        }

        var result = new List<Level>();
        var sorted = swings.OrderBy(s => s.Price).ToList();
        var k = 0;
        while (k < sorted.Count)
        {
            var anchor = sorted[k].Price;
            var cluster = new List<(double Price, int Idx, double Vol)>();
            while (k < sorted.Count && sorted[k].Price - anchor <= tolerance)
                cluster.Add(sorted[k++]);

            var touches = cluster.Count;
            var recency = cluster.Average(s => 0.5 + 0.5 * s.Idx / Math.Max(1, n - 1));
            var volFactor = Math.Clamp(cluster.Average(s => s.Vol) / avgVol, 0.5, 1.5);
            var score = touches * recency * volFactor;
            var strength = score >= 3.5 ? Strength.Strong : score >= 1.8 ? Strength.Medium : Strength.Weak;

            result.Add(MakeLevel(cluster.Average(s => s.Price), LevelKind.Swing,
                $"قمم وقيعان سابقة ({touches} لمسات)", strength, touches, price));
        }
        return result;
    }

    /// <summary>لو مستويين متقاربين، بنحتفظ بالأقوى.</summary>
    private static List<Level> Dedupe(IEnumerable<Level> levels, double tolerance)
    {
        var kept = new List<Level>();
        foreach (var l in levels
                     .OrderByDescending(l => l.Strength)
                     .ThenBy(l => l.Kind)
                     .ThenByDescending(l => l.Touches))
        {
            if (kept.All(k => Math.Abs(k.Price - l.Price) > tolerance)) kept.Add(l);
        }
        return kept;
    }

    private static Level MakeLevel(double level, LevelKind kind, string label, Strength strength, int touches, double price) =>
        new(Math.Round(level, 2), kind, label, strength, touches, Math.Round((level - price) / price * 100, 2));
}
