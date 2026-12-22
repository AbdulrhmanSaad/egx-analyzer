using EgxAnalyzer.Api.Analysis;
using EgxAnalyzer.Api.Domain;
using Xunit;

namespace EgxAnalyzer.Tests;

public class EngineTests
{
    private static List<Candle> Series(int days, Func<int, (double Close, double Volume, double Range)> f)
    {
        var list = new List<Candle>();
        var d = new DateOnly(2025, 1, 5);
        for (var i = 0; i < days; i++)
        {
            while (d.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday) d = d.AddDays(1);
            var (close, vol, range) = f(i);
            list.Add(new Candle { Symbol = "T", Date = d, Open = close, Close = close, High = close * (1 + range), Low = close * (1 - range), Volume = vol });
            d = d.AddDays(1);
        }
        return list;
    }

    [Fact]
    public void FlatZeroVolumeSeries_IsRejected_EvenIfLastCandleLooksLiquid()
    {
        // زي ORAS: شموع ثابتة بحجم صفر، وآخر شمعة بس فيها حجم
        var s = Series(300, i => (800, i == 299 ? 500_000 : 0, i == 299 ? 0.01 : 0));
        Assert.Null(RecommendationEngine.BuildCandidate("T", s, 800, null, false));
    }

    [Fact]
    public void ActivelyTradedSeries_PassesTheDataQualityGate()
    {
        var rnd = new Random(3);
        var s = Series(300, i => (20 * Math.Pow(1.002, i) * (1 + (rnd.NextDouble() - 0.5) * 0.01), 2_000_000, 0.01));
        Assert.NotNull(RecommendationEngine.BuildCandidate("T", s, s[^1].Close, null, false));
    }
}
