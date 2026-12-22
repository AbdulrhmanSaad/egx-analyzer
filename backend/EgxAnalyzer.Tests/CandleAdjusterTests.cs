using EgxAnalyzer.Api.Analysis;
using EgxAnalyzer.Api.Domain;
using Xunit;

namespace EgxAnalyzer.Tests;

public class CandleAdjusterTests
{
    // 2026-01-04 أحد
    private static readonly DateOnly Sun = new(2026, 1, 4);

    private static Candle C(DateOnly d, double close, double volume = 1000) =>
        new() { Symbol = "T", Date = d, Open = close, High = close * 1.01, Low = close * 0.99, Close = close, Volume = volume };

    private static List<Candle> Series(params double[] closes)
    {
        var list = new List<Candle>();
        var d = Sun;
        foreach (var c in closes)
        {
            while (d.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday) d = d.AddDays(1);
            list.Add(C(d, c));
            d = d.AddDays(1);
        }
        return list;
    }

    [Fact]
    public void NormalSeries_IsUnchanged()
    {
        var raw = Series(100, 105, 99, 108, 110);
        var adj = CandleAdjuster.Adjust(raw);
        Assert.Equal(raw.Select(c => c.Close), adj.Select(c => c.Close));
    }

    [Fact]
    public void LimitUpAndLimitDownDays_AreNotTreatedAsSplits()
    {
        var raw = Series(100, 110, 99, 108.9);   // ±10% بالظبط
        var adj = CandleAdjuster.Adjust(raw);
        Assert.Equal(raw.Select(c => c.Close), adj.Select(c => c.Close));
    }

    [Fact]
    public void TwoForOneSplit_BackAdjustsEarlierPricesAndVolume()
    {
        var raw = Series(100, 102, 50, 51);          // انقسام 1:2 في الشمعة التالتة
        raw[0].Volume = 1000; raw[1].Volume = 1000; raw[2].Volume = 2000; raw[3].Volume = 2000;
        var adj = CandleAdjuster.Adjust(raw);

        // التعديل بنسبة الإغلاقين (50/102)، فبيتحقق استمرارية السلسلة عند الانقسام (حركة اليوم نفسه بتتسطّح)
        var f = 50.0 / 102.0;
        Assert.Equal(100 * f, adj[0].Close, 6);
        Assert.Equal(50.0, adj[1].Close, 6);
        Assert.Equal(50.0, adj[2].Close, 6);
        Assert.Equal(51.0, adj[3].Close, 6);
        Assert.Equal(1000 / f, adj[0].Volume, 3);    // الحجم بيتكبّر عشان يبقى قابل للمقارنة
        Assert.Equal(2000, adj[3].Volume, 3);
        // الحركات بين الشموع القديمة بتفضل زي ما هي (نسبة 102/100)
        Assert.Equal(1.02, adj[1].Close / adj[0].Close, 6);
    }

    [Fact]
    public void MultipleEvents_AreChained()
    {
        var raw = Series(400, 200, 202, 20, 21);    // انقسامين: 1:2 ثم 1:10 تقريبًا
        var adj = CandleAdjuster.Adjust(raw);

        // آخر شمعتين مفيش تعديل، وكل اللي قبل الانقسام التاني اتشال معامله، واللي قبل الأول معامل الاتنين
        Assert.Equal(21.0, adj[4].Close, 6);
        Assert.Equal(20.0, adj[3].Close, 6);
        Assert.Equal(20.0, adj[2].Close, 6);                       // 202 × (20/202)
        Assert.InRange(adj[1].Close / adj[2].Close, 0.98, 0.995);  // 200/202 محفوظة
        Assert.Equal(adj[0].Close, adj[1].Close, 6);               // 400 → 200 اتسطّح عند الحدث
        Assert.All(adj, c => Assert.InRange(c.Close, 19, 21));     // سلسلة متصلة حوالين 20
    }

    [Fact]
    public void UnitMismatch_UpwardJump_ScalesHistoryUp()
    {
        // زي ORAS: تاريخ بوحدة وآخر شمعة بوحدة تانية (×11)
        var raw = Series(70, 71, 72, 800);
        var adj = CandleAdjuster.Adjust(raw);
        Assert.Equal(800, adj[3].Close, 6);
        Assert.Equal(70 * 800.0 / 72, adj[0].Close, 6);  // التاريخ اتحوّل لوحدة السعر الحالية
    }

    [Fact]
    public void GapOverSeveralSessions_AllowsBiggerMoveWithoutAdjusting()
    {
        // شمعتين بينهم أسبوعين تداول: حركة 25% ممكنة (1.1^11 كبير) من غير ما تتعدّل
        var raw = new List<Candle> { C(Sun, 100), C(Sun.AddDays(14), 125) };
        var adj = CandleAdjuster.Adjust(raw);
        Assert.Equal(100, adj[0].Close, 6);
    }

    [Fact]
    public void DoesNotMutateInput()
    {
        var raw = Series(100, 50);
        var before = raw.Select(c => c.Close).ToList();
        _ = CandleAdjuster.Adjust(raw);
        Assert.Equal(before, raw.Select(c => c.Close).ToList());
    }

    [Fact]
    public void EmptyAndSingle_AreHandled()
    {
        Assert.Empty(CandleAdjuster.Adjust([]));
        Assert.Single(CandleAdjuster.Adjust(Series(10)));
    }

    [Fact]
    public void FactorAt_ConvertsStoredPriceToAdjustedLevel()
    {
        var raw = Series(100, 102, 50, 51);
        var adj = CandleAdjuster.Adjust(raw);
        var f = CandleAdjuster.FactorAt(raw, adj, raw[1].Date);   // قبل الانقسام
        Assert.Equal(50.0 / 102.0, f, 6);
        Assert.Equal(1.0, CandleAdjuster.FactorAt(raw, adj, raw[3].Date), 6);
    }

    [Theory]
    [InlineData("2026-01-04", "2026-01-05", 1)]   // أحد → اثنين
    [InlineData("2026-01-08", "2026-01-11", 1)]   // خميس → أحد (جمعة وسبت إجازة)
    [InlineData("2026-01-04", "2026-01-18", 10)]  // أسبوعين = 10 جلسات
    public void SessionsBetween_CountsSundayToThursday(string from, string to, int expected) =>
        Assert.Equal(expected, CandleAdjuster.SessionsBetween(DateOnly.Parse(from), DateOnly.Parse(to)));
}
