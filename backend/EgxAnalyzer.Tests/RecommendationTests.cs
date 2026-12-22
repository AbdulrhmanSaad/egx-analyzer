using EgxAnalyzer.Api.Analysis;
using EgxAnalyzer.Api.Services;
using Xunit;

namespace EgxAnalyzer.Tests;

public class RecommendationTests
{
    private static PickFeatures Strong(double price = 100) => new(
        price, Sma50: 95, Sma200: 85, Sma50Rising: true, Rsi: 62, MacdHistogram: 0.8,
        Breakout20: true, VolumeRatio: 1.8, Return3m: 0.25, RsPercentile: 0.95,
        PriceEarnings: 10, ReturnOnEquity: 20, NetIncome: 1e9);

    private static Level L(double price, Strength s = Strength.Medium) =>
        new(price, LevelKind.Swing, "x", s, 2, 0);

    private static LevelsResult Levels(double price, double[] supports, double[] resistances) =>
        new(price, 2, supports.Select(p => L(p)).ToList(), resistances.Select(p => L(p)).ToList(), null, null);

    [Fact]
    public void StrongSetup_ScoresHighAndIsEligible()
    {
        var r = RecommendationScorer.Score(Strong(), rewardRisk: 3);
        Assert.True(r.Score >= 85, $"score was {r.Score}");
        Assert.True(r.Eligible);
        Assert.NotEmpty(r.Reasons);
    }

    [Fact]
    public void PriceBelowSma50_IsNeverEligible()
    {
        var f = Strong() with { Price = 90 }; // تحت المتوسط 50 (95)
        Assert.False(RecommendationScorer.Score(f, 3).Eligible);
    }

    [Fact]
    public void PoorRewardRisk_IsNotEligible()
    {
        Assert.False(RecommendationScorer.Score(Strong(), rewardRisk: 1.0).Eligible);
    }

    [Fact]
    public void OverboughtRsi_IsPenalized()
    {
        var normal = RecommendationScorer.Score(Strong(), 3).Score;
        var hot = RecommendationScorer.Score(Strong() with { Rsi = 85 }, 3);
        Assert.True(hot.Score < normal - 15);
        Assert.Contains(hot.Reasons, r => r.Contains("تشبع"));
    }

    [Fact]
    public void WeakSetup_ScoresLow()
    {
        var f = new PickFeatures(100, 110, 120, false, 38, -0.5, false, 0.6, -0.2, 0.1, null, null, null);
        Assert.True(RecommendationScorer.Score(f, 0.5).Score < RecommendationScorer.MinScore);
    }

    [Fact]
    public void Plan_UsesFirstResistanceAtLeastOneAtrAway_AndSupportBelow()
    {
        // سعر 100، ATR=2: مقاومة 100.5 قريبة أوي (تتخطى)، الهدف الأول 103، التاني 108
        var plan = RecommendationScorer.Plan(100, 2, Levels(100, [97, 94], [100.5, 103, 108]));

        Assert.Equal(103, plan.Target1);
        Assert.Equal(108, plan.Target2);
        Assert.Equal(96.5, plan.StopLoss);                 // دعم 97 - 0.25*ATR
        Assert.Equal(Math.Round(3 / 3.5, 2), plan.RewardRisk);
        Assert.Equal(3.0, plan.UpsidePct);
    }

    [Fact]
    public void Plan_FallsBackToAtrWhenNoLevels()
    {
        var plan = RecommendationScorer.Plan(100, 2, Levels(100, [], []));
        Assert.Equal(104, plan.Target1);   // +2 ATR
        Assert.Equal(107, plan.Target2);   // +1.5 ATR فوق الأول
        Assert.Equal(96, plan.StopLoss);   // -2 ATR
        Assert.Equal(1.0, plan.RewardRisk);
    }

    [Fact]
    public void Plan_StopIsNeverFartherThanThreeAtr()
    {
        var plan = RecommendationScorer.Plan(100, 2, Levels(100, [80], [110]));
        Assert.Equal(94, plan.StopLoss);   // 100 - 3*2
    }

    [Theory]
    [InlineData("2026-11-11 19:00", "2026-11-11 20:00")] // أربعاء قبل 8
    [InlineData("2026-11-11 20:30", "2026-11-12 20:00")] // أربعاء بعد 8 → الخميس
    [InlineData("2026-11-12 21:00", "2026-11-15 20:00")] // خميس بعد 8 → الأحد (تخطي الجمعة والسبت)
    public void NextRun_SkipsWeekendAndPicksNext8pm(string now, string expected)
    {
        var next = MarketClock.NextRun(20, DateTime.Parse(now));
        Assert.Equal(DateTime.Parse(expected), next);
    }
}
