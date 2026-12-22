using EgxAnalyzer.Api.Domain;

namespace EgxAnalyzer.Api.Analysis;

public enum OutcomeKind
{
    /// <summary>لسه ماوصلش هدف ولا وقف، والمدة ماخلصتش.</summary>
    Open,
    /// <summary>وصل الهدف الأول قبل وقف الخسارة.</summary>
    Target1,
    /// <summary>ضرب وقف الخسارة (أو اليوم اللي فيه الاتنين، بنفترض الوقف الأول).</summary>
    Stop,
    /// <summary>المدة خلصت من غير هدف ولا وقف؛ العائد عند إغلاق آخر يوم.</summary>
    Expired
}

public record OutcomeResult(
    OutcomeKind Kind, int Days, double ReturnPct,
    double MaxGainPct, double MaxDrawdownPct, bool ReachedTarget2, DateOnly? ExitDate);

/// <summary>بيحدد نتيجة ترشيح من الشموع اللي بعده: هدف ولا وقف ولا انتهت المدة.</summary>
public static class OutcomeEvaluator
{
    public const int DefaultHorizon = 10; // جلسات

    /// <param name="future">الشموع بعد يوم الترشيح بالترتيب (يوم الترشيح نفسه مش داخل).</param>
    public static OutcomeResult Evaluate(double price, double target1, double target2, double stop,
        IReadOnlyList<Candle> future, int horizon = DefaultHorizon)
    {
        var window = future.Take(horizon).ToList();
        double maxHigh = price, minLow = price;

        for (var i = 0; i < window.Count; i++)
        {
            var c = window[i];
            maxHigh = Math.Max(maxHigh, c.High);
            minLow = Math.Min(minLow, c.Low);

            var hitStop = c.Low <= stop;
            var hitT1 = c.High >= target1;

            if (hitStop)
            {
                // فجوة هبوط تحت الوقف: الخروج عند الافتتاح (أسوأ من الوقف)
                var exit = c.Open < stop ? c.Open : stop;
                return Result(OutcomeKind.Stop, i + 1, exit, c.Date);
            }
            if (hitT1)
            {
                var reached2 = window.Skip(i).Any(x => x.High >= target2);
                return Result(OutcomeKind.Target1, i + 1, target1, c.Date, reached2);
            }
        }

        if (window.Count >= horizon && window.Count > 0)
            return Result(OutcomeKind.Expired, window.Count, window[^1].Close, window[^1].Date);

        // لسه شغال: العائد غير المحقق عند آخر إغلاق (صفر لو مفيش شموع بعد)
        var last = window.Count > 0 ? window[^1].Close : price;
        return Result(OutcomeKind.Open, window.Count, last, null);

        OutcomeResult Result(OutcomeKind kind, int days, double exit, DateOnly? date, bool reached2 = false) => new(
            kind, days, Pct(exit),
            Math.Round((maxHigh - price) / price * 100, 2), Math.Round((minLow - price) / price * 100, 2),
            reached2, date);

        double Pct(double x) => Math.Round((x - price) / price * 100, 2);
    }
}

public record OutcomeStats(
    int Picks, int Closed, int Open, int Target1, int Stops, int Expired,
    double WinRatePct, double StopRatePct, double AvgReturnPct, double AvgWinPct, double AvgLossPct,
    double AvgDays, double Target2Pct);

public static class OutcomeStatsCalculator
{
    public static OutcomeStats Compute(IReadOnlyCollection<OutcomeResult> results)
    {
        var closed = results.Where(r => r.Kind != OutcomeKind.Open).ToList();
        var t1 = closed.Count(r => r.Kind == OutcomeKind.Target1);
        var stops = closed.Count(r => r.Kind == OutcomeKind.Stop);
        var expired = closed.Count(r => r.Kind == OutcomeKind.Expired);

        double Avg(IEnumerable<double> xs) { var l = xs.ToList(); return l.Count == 0 ? 0 : Math.Round(l.Average(), 2); }
        double Share(int n) => closed.Count == 0 ? 0 : Math.Round(100.0 * n / closed.Count, 1);

        return new OutcomeStats(
            results.Count, closed.Count, results.Count - closed.Count, t1, stops, expired,
            Share(t1), Share(stops),
            Avg(closed.Select(r => r.ReturnPct)),
            Avg(closed.Where(r => r.ReturnPct > 0).Select(r => r.ReturnPct)),
            Avg(closed.Where(r => r.ReturnPct < 0).Select(r => r.ReturnPct)),
            Avg(closed.Select(r => (double)r.Days)),
            Share(closed.Count(r => r.ReachedTarget2)));
    }
}
