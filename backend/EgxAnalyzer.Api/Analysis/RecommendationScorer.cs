namespace EgxAnalyzer.Api.Analysis;

public record PickFeatures(
    double Price, double? Sma50, double? Sma200, bool Sma50Rising,
    double? Rsi, double? MacdHistogram,
    bool Breakout20, double VolumeRatio,
    double? Return3m, double RsPercentile,
    double? PriceEarnings, double? ReturnOnEquity, double? NetIncome);

public record PickPlan(double Target1, double Target2, double StopLoss, double RewardRisk, double UpsidePct);

public record PickScore(double Score, List<string> Reasons, bool Eligible);

/// <summary>
/// ترتيب الأسهم بقواعد ثابتة وقابلة للتفسير (اتجاه + زخم + اختراق وحجم + قوة نسبية + عائد/مخاطرة + أساسيات).
/// ده ترتيب لأفضل "أوضاع فنية" حاليًا، مش تنبؤ مضمون بالصعود.
/// </summary>
public static class RecommendationScorer
{
    public const double MinScore = 55;
    public const double MinRewardRisk = 1.5;

    public static PickScore Score(PickFeatures f, double rewardRisk)
    {
        double s = 0;
        var why = new List<string>();

        // الاتجاه (25)
        if (f.Sma50 is { } m50 && f.Price > m50) { s += 8; why.Add($"السعر فوق المتوسط 50 ({m50:F2})"); }
        if (f.Sma200 is { } m200 && f.Price > m200) { s += 7; why.Add($"السعر فوق المتوسط 200 ({m200:F2})"); }
        if (f.Sma50 is { } a && f.Sma200 is { } b && a > b) { s += 5; why.Add("المتوسط 50 فوق المتوسط 200 (تقاطع ذهبي)"); }
        if (f.Sma50Rising) { s += 5; why.Add("المتوسط 50 في صعود"); }

        // الزخم (20)
        if (f.Rsi is { } rsi)
        {
            if (rsi is >= 50 and <= 70) { s += 12; why.Add($"RSI عند {rsi:F1} (زخم صاعد بدون تشبع)"); }
            else if (rsi is >= 45 and < 50 or > 70 and <= 75) s += 6;
            else if (rsi > 78) { s -= 10; why.Add($"تحذير: RSI عند {rsi:F1} (تشبع شرائي مرتفع)"); }
        }
        if (f.MacdHistogram is > 0) { s += 8; why.Add("MACD فوق خط الإشارة"); }

        // الاختراق والحجم (20)
        if (f.Breakout20) { s += 10; why.Add("اختراق أعلى سعر في آخر 20 جلسة"); }
        if (f.VolumeRatio >= 1.5) { s += 10; why.Add($"حجم التداول {f.VolumeRatio:F1} ضعف المتوسط"); }
        else if (f.VolumeRatio >= 1.2) s += 5;

        // القوة النسبية مقابل باقي السوق (15)
        s += 15 * Math.Clamp(f.RsPercentile, 0, 1);
        if (f.Return3m is { } r && f.RsPercentile >= 0.7) why.Add($"أداء 3 شهور {r * 100:F1}% (أفضل من {f.RsPercentile * 100:F0}% من الأسهم المفحوصة)");

        // العائد/المخاطرة (15)
        if (rewardRisk >= 3) { s += 15; why.Add($"عائد/مخاطرة ممتاز ({rewardRisk:F1})"); }
        else if (rewardRisk >= 2) { s += 10; why.Add($"عائد/مخاطرة جيد ({rewardRisk:F1})"); }
        else if (rewardRisk >= MinRewardRisk) s += 5;

        // أساسيات (5)
        if (f.PriceEarnings is > 0 and < 25) s += 2;
        if (f.ReturnOnEquity is > 10) s += 2;
        if (f.NetIncome is > 0) s += 1;

        s = Math.Clamp(s, 0, 100);
        var eligible = f.Sma50 is { } ma && f.Price > ma && s >= MinScore && rewardRisk >= MinRewardRisk;
        return new PickScore(Math.Round(s, 1), why, eligible);
    }

    /// <summary>هدف أول وتاني ووقف خسارة من مستويات الدعم والمقاومة و ATR.</summary>
    public static PickPlan Plan(double price, double atr, LevelsResult levels)
    {
        var minStep = Math.Max(atr, price * 0.01); // مقاومة أقرب من كده مش هدف مجدي

        var above = levels.Resistances.Where(l => l.Price - price >= minStep).OrderBy(l => l.Price).ToList();
        var t1 = above.Count > 0 ? above[0].Price : price + 2 * atr;
        var t2 = above.Count > 1 ? above[1].Price : t1 + 1.5 * atr;

        var support = levels.Supports.FirstOrDefault(l => price - l.Price >= 0.5 * atr);
        var stop = support is not null ? support.Price - 0.25 * atr : price - 2 * atr;
        stop = Math.Max(stop, price - 3 * atr); // مش هنقبل وقف بعيد أوي
        if (stop >= price) stop = price - atr;

        var risk = price - stop;
        var rr = risk > 0 ? (t1 - price) / risk : 0;
        return new PickPlan(
            Math.Round(t1, 2), Math.Round(t2, 2), Math.Round(stop, 2),
            Math.Round(rr, 2), Math.Round((t1 - price) / price * 100, 1));
    }
}
