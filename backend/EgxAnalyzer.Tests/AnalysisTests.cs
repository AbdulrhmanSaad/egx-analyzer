using EgxAnalyzer.Api.Analysis;
using EgxAnalyzer.Api.Domain;
using Xunit;

namespace EgxAnalyzer.Tests;

public class AnalysisTests
{
    private static Candle C(DateOnly d, double o, double h, double l, double c, double v = 1000) =>
        new() { Symbol = "T", Date = d, Open = o, High = h, Low = l, Close = c, Volume = v };

    /// <summary>سعر بيتذبذب بين 100 و 110، فالمفروض يطلع دعم قرب 100 ومقاومة قرب 110.</summary>
    private static List<Candle> Oscillating(int days = 120)
    {
        var list = new List<Candle>();
        var start = new DateOnly(2026, 1, 4); // أحد
        for (var i = 0; i < days; i++)
        {
            var mid = 105 + 5 * Math.Sin(i * 2 * Math.PI / 20.0);
            var date = start.AddDays(i + (i / 5) * 2); // نتخطى الجمعة والسبت
            list.Add(C(date, mid, mid + 0.4, mid - 0.4, mid));
        }
        return list;
    }

    [Fact]
    public void Pivots_MatchClassicFormula()
    {
        var p = SupportResistanceService.Pivots(high: 110, low: 100, close: 106);
        Assert.Equal(105.3333, p.P, 3);
        Assert.Equal(110.6667, p.R1, 3);   // 2P - L
        Assert.Equal(100.6667, p.S1, 3);   // 2P - H
        Assert.Equal(115.3333, p.R2, 3);   // P + (H-L)
        Assert.Equal(95.3333, p.S2, 3);    // P - (H-L)
        Assert.Equal(120.6667, p.R3, 3);   // H + 2(P-L)
        Assert.Equal(90.6667, p.S3, 3);    // L - 2(H-P)
    }

    [Fact]
    public void Levels_FindSupportAndResistanceFromRepeatedSwings()
    {
        var candles = Oscillating();
        var price = 105.0;
        var r = SupportResistanceService.Compute(candles, price, atr: 1.0, sma50: null, sma200: null, lastCandleIncomplete: false);

        Assert.NotNull(r);
        var support = r!.Supports.First(s => s.Kind == LevelKind.Swing);
        var resistance = r.Resistances.First(s => s.Kind == LevelKind.Swing);
        Assert.InRange(support.Price, 99, 101.5);
        Assert.InRange(resistance.Price, 108.5, 111);
        Assert.True(support.Touches >= 3);
        Assert.True(support.Strength >= Strength.Medium);
    }

    [Fact]
    public void Levels_AreOnCorrectSideAndSorted()
    {
        var candles = Oscillating();
        var r = SupportResistanceService.Compute(candles, 105, 1.0, 104, 106, false)!;

        Assert.All(r.Supports, s => Assert.True(s.Price < 105 && s.DistancePct < 0));
        Assert.All(r.Resistances, s => Assert.True(s.Price > 105 && s.DistancePct > 0));
        Assert.Equal(r.Supports.OrderByDescending(s => s.Price), r.Supports);
        Assert.Equal(r.Resistances.OrderBy(s => s.Price), r.Resistances);
        Assert.True(r.Supports.Count <= 3 && r.Resistances.Count <= 3);
    }

    [Fact]
    public void Levels_NearbyLevelsAreMergedKeepingStronger()
    {
        var candles = Oscillating();
        // المتوسط 200 قريب جدًا من مقاومة 110: لازم واحد بس يفضل
        var r = SupportResistanceService.Compute(candles, 105, 1.0, null, 110.1, false)!;
        var near = r.Resistances.Where(l => Math.Abs(l.Price - 110) < 0.5).ToList();
        Assert.Single(near);
    }

    [Fact]
    public void Levels_ReturnNullWhenNotEnoughHistory()
    {
        var few = Oscillating(10);
        Assert.Null(SupportResistanceService.Compute(few, 105, 1, null, null, false));
    }

    [Fact]
    public void WeeklyPivot_UsesPreviousWeekOnly()
    {
        // أسبوع سابق (أحد–خميس): أعلى 120 وأدنى 100 وإغلاق 110، وبعده شمعة الأسبوع الحالي
        var sun = new DateOnly(2026, 1, 4);
        var candles = new List<Candle>
        {
            C(sun, 105, 110, 100, 104), C(sun.AddDays(1), 104, 120, 102, 108),
            C(sun.AddDays(4), 108, 115, 105, 110),
            C(sun.AddDays(7), 110, 200, 50, 90) // الأسبوع الحالي: لازم يتتجاهل
        };
        var p = SupportResistanceService.WeeklyPivot(candles)!;
        Assert.Equal((120 + 100 + 110) / 3.0, p.P, 6);
    }

    [Fact]
    public void Indicators_ComputeAndAlignSeries()
    {
        var candles = Oscillating(120);
        var r = IndicatorService.Compute(candles, candles[^1].Close)!;

        Assert.Equal(candles.Count, r.Series.Sma20.Length);
        Assert.Null(r.Series.Sma20[0]);
        Assert.NotNull(r.Snapshot.Sma20);
        Assert.NotNull(r.Snapshot.Sma50);
        Assert.Null(r.Snapshot.Sma200); // 120 شمعة أقل من 200
        Assert.InRange(r.Snapshot.Rsi14!.Value, 0, 100);
    }

    [Fact]
    public void Indicators_NullWhenTooFewCandles() =>
        Assert.Null(IndicatorService.Compute(Oscillating(10), 100));
}
