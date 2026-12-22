using EgxAnalyzer.Api.Analysis;
using EgxAnalyzer.Api.Domain;
using Xunit;

namespace EgxAnalyzer.Tests;

public class OutcomeTests
{
    private static readonly DateOnly D0 = new(2026, 1, 4);

    private static Candle C(int dayOffset, double o, double h, double l, double c) =>
        new() { Symbol = "T", Date = D0.AddDays(dayOffset), Open = o, High = h, Low = l, Close = c, Volume = 1000 };

    // سعر 100، هدف1 = 106، هدف2 = 110، وقف = 96
    private static OutcomeResult Eval(params Candle[] future) =>
        OutcomeEvaluator.Evaluate(100, 106, 110, 96, future, horizon: 5);

    [Fact]
    public void HitsTarget1_ExitsAtTarget_PositiveReturn()
    {
        var r = Eval(C(1, 100, 103, 99, 102), C(2, 102, 107, 101, 106));
        Assert.Equal(OutcomeKind.Target1, r.Kind);
        Assert.Equal(2, r.Days);
        Assert.Equal(6.0, r.ReturnPct);
        Assert.False(r.ReachedTarget2);
    }

    [Fact]
    public void HitsStop_ExitsAtStop_NegativeReturn()
    {
        var r = Eval(C(1, 100, 101, 95, 96));
        Assert.Equal(OutcomeKind.Stop, r.Kind);
        Assert.Equal(1, r.Days);
        Assert.Equal(-4.0, r.ReturnPct);
    }

    [Fact]
    public void SameDayStopAndTarget_AssumesStopFirst_Conservative()
    {
        var r = Eval(C(1, 100, 108, 95, 100));
        Assert.Equal(OutcomeKind.Stop, r.Kind);
    }

    [Fact]
    public void GapDownBelowStop_ExitsAtOpen_WorseThanStop()
    {
        var r = Eval(C(1, 92, 93, 90, 91));
        Assert.Equal(OutcomeKind.Stop, r.Kind);
        Assert.Equal(-8.0, r.ReturnPct);
    }

    [Fact]
    public void Target2ReachedAfterTarget1_IsFlagged()
    {
        var r = Eval(C(1, 100, 107, 99, 106), C(2, 106, 111, 105, 110));
        Assert.Equal(OutcomeKind.Target1, r.Kind);
        Assert.True(r.ReachedTarget2);
    }

    [Fact]
    public void Target2OnSameCandleAsTarget1_IsFlagged()
    {
        var r = Eval(C(1, 100, 112, 99, 111));
        Assert.Equal(OutcomeKind.Target1, r.Kind);
        Assert.True(r.ReachedTarget2);
    }

    [Fact]
    public void NeitherHitWithinHorizon_Expires_ReturnAtLastClose()
    {
        var future = Enumerable.Range(1, 5).Select(i => C(i, 100, 102, 98, 101)).ToArray();
        var r = Eval(future);
        Assert.Equal(OutcomeKind.Expired, r.Kind);
        Assert.Equal(5, r.Days);
        Assert.Equal(1.0, r.ReturnPct);
        Assert.Equal(2.0, r.MaxGainPct);
        Assert.Equal(-2.0, r.MaxDrawdownPct);
    }

    [Fact]
    public void NotEnoughSessionsYet_IsOpen_WithUnrealizedReturn()
    {
        var r = Eval(C(1, 100, 102, 99, 103));
        Assert.Equal(OutcomeKind.Open, r.Kind);
        Assert.Equal(1, r.Days);
        Assert.Equal(3.0, r.ReturnPct);
        Assert.Null(r.ExitDate);
    }

    [Fact]
    public void NoFutureCandles_IsOpen_WithZeroReturn()
    {
        var r = Eval();
        Assert.Equal(OutcomeKind.Open, r.Kind);
        Assert.Equal(0, r.Days);
        Assert.Equal(0, r.ReturnPct);
    }

    [Fact]
    public void CandlesBeyondHorizon_AreIgnored()
    {
        // الهدف اتحقق في اليوم 6 بس والمدة 5 أيام
        var future = Enumerable.Range(1, 5).Select(i => C(i, 100, 102, 98, 101)).Append(C(6, 101, 120, 100, 118)).ToArray();
        Assert.Equal(OutcomeKind.Expired, Eval(future).Kind);
    }

    [Fact]
    public void Stats_AggregateClosedOnly_AndShares()
    {
        var results = new List<OutcomeResult>
        {
            new(OutcomeKind.Target1, 3, 6, 7, -1, true, null),
            new(OutcomeKind.Target1, 5, 6, 8, -2, false, null),
            new(OutcomeKind.Stop, 2, -4, 1, -5, false, null),
            new(OutcomeKind.Expired, 10, 1, 3, -2, false, null),
            new(OutcomeKind.Open, 1, 2, 3, 0, false, null)
        };
        var s = OutcomeStatsCalculator.Compute(results);

        Assert.Equal(5, s.Picks);
        Assert.Equal(4, s.Closed);
        Assert.Equal(1, s.Open);
        Assert.Equal(50.0, s.WinRatePct);        // 2 من 4
        Assert.Equal(25.0, s.StopRatePct);
        Assert.Equal(2.25, s.AvgReturnPct);      // (6+6-4+1)/4
        Assert.Equal(4.33, s.AvgWinPct);         // (6+6+1)/3
        Assert.Equal(-4.0, s.AvgLossPct);
        Assert.Equal(5.0, s.AvgDays);            // (3+5+2+10)/4
        Assert.Equal(25.0, s.Target2Pct);
    }

    [Fact]
    public void Stats_OfNothing_AreZero()
    {
        var s = OutcomeStatsCalculator.Compute([]);
        Assert.Equal(0, s.Picks);
        Assert.Equal(0, s.WinRatePct);
        Assert.Equal(0, s.AvgReturnPct);
    }
}

public class BacktesterTests
{
    /// <summary>سهم بيطلع تدريجي مع ضوضاء خفيفة، سيولة عالية، 600 يوم.</summary>
    private static List<Candle> Trending(string symbol, int days, double drift, int seed)
    {
        var rnd = new Random(seed);
        var list = new List<Candle>();
        var price = 20.0;
        var date = new DateOnly(2024, 1, 7);
        for (var i = 0; i < days; i++)
        {
            while (date.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday) date = date.AddDays(1);
            var open = price;
            price *= 1 + drift + (rnd.NextDouble() - 0.5) * 0.02;
            list.Add(new Candle
            {
                Symbol = symbol, Date = date, Open = open, Close = price,
                High = Math.Max(open, price) * 1.004, Low = Math.Min(open, price) * 0.996, Volume = 2_000_000
            });
            date = date.AddDays(1);
        }
        return list;
    }

    [Fact]
    public void Run_OnSyntheticMarket_ProducesConsistentResult()
    {
        var data = new Dictionary<string, List<Candle>>();
        for (var i = 0; i < 12; i++) data[$"S{i}"] = Trending($"S{i}", 600, drift: i < 4 ? 0.003 : i < 8 ? 0.0 : -0.002, seed: i);

        var r = Backtester.Run(data, sessions: 100, step: 5, horizon: 10, topN: 3);

        Assert.True(r.Dates > 5);
        Assert.True(r.From < r.To);
        Assert.Equal(r.Stats.Picks, r.Stats.Closed + r.Stats.Open);
        Assert.Equal(0, r.Stats.Open);                       // الاختبار بيستبعد الأيام اللي مدتها ماخلصتش
        Assert.InRange(r.Stats.WinRatePct + r.Stats.StopRatePct, 0, 100);
        Assert.All(r.Recent, p => Assert.True(p.Date >= r.From && p.Date <= r.To));
    }

    [Fact]
    public void Run_DoesNotPeekIntoTheFuture()
    {
        // نفس السلسلة، بس بعد يوم الاختبار بنبوّظ كل الأسعار: لازم ترشيحات الأيام الأقدم ما تتغيرش
        var a = new Dictionary<string, List<Candle>>();
        var b = new Dictionary<string, List<Candle>>();
        for (var i = 0; i < 8; i++)
        {
            a[$"S{i}"] = Trending($"S{i}", 600, 0.002, seed: i);
            b[$"S{i}"] = Trending($"S{i}", 600, 0.002, seed: i); // نفس البيانات (نفس الـ seed) في كائنات منفصلة
        }
        Candle Poison(Candle c) { c.Close *= 0.5; c.Open *= 0.5; c.High *= 0.5; c.Low *= 0.5; return c; }

        var cutoff = a["S0"][^40].Date;
        foreach (var l in b.Values) for (var k = 0; k < l.Count; k++) if (l[k].Date > cutoff) l[k] = Poison(l[k]);

        var ra = Backtester.Run(a, 200, 5, 5, 3);
        var rb = Backtester.Run(b, 200, 5, 5, 3);

        // اختيارات الأيام اللي قبل cutoff لازم تكون نفسها (بيانات التقييم نفسها)
        // Recent مقصوصة على آخر 40 ترشيح، فبنقارن فترة مشتركة بين النتيجتين بس
        var limit = cutoff.AddDays(-14);
        var lower = new[] { ra.Recent.Min(p => p.Date), rb.Recent.Min(p => p.Date) }.Max();
        List<(DateOnly, string)> Window(BacktestResult r) => r.Recent
            .Where(p => p.Date >= lower && p.Date <= limit).Select(p => (p.Date, p.Symbol)).OrderBy(x => x).ToList();

        var pa = Window(ra);
        Assert.NotEmpty(pa);
        Assert.Equal(pa, Window(rb));
    }

    [Fact]
    public void Run_WithTooLittleHistory_ReturnsEmpty()
    {
        var data = new Dictionary<string, List<Candle>> { ["S0"] = Trending("S0", 100, 0.001, 1) };
        var r = Backtester.Run(data, 100, 5, 10, 3);
        Assert.Equal(0, r.Dates);
        Assert.Equal(0, r.Stats.Picks);
    }
}
