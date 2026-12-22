using System.Text.Json;
using EgxAnalyzer.Api.Analysis;
using EgxAnalyzer.Api.Providers;

namespace EgxAnalyzer.Tests;

public class StepScreenerTests
{
    private static readonly DateOnly Today = new(2026, 12, 22);
    private static readonly DateOnly Q3End = new(2026, 9, 30);
    private static readonly double?[] Growing = [30, 20, 10, 99, 20, 10, 5, 99];

    private static ScreenerStock Stock(double price = 100, double sma20 = 100, double sma50 = 95, double sma100 = 90,
        double? sma200 = 80, double? avgValue = 5e6, string? period = "2026-Q3", DateOnly? periodEnd = null, double?[]? quarters = null) =>
        new("AAAA", "Test", price, sma20, sma50, sma100, sma200, avgValue, period, periodEnd ?? Q3End, quarters ?? Growing);

    private static ScreenerInputs Inputs(double buy = 10, double sell = 5, Disclosure[]? news = null, CompanyResult[]? results = null) =>
        new(Today, new BigTradeSheet([Today.AddDays(-1)], [new BigTrade("AAAA", Today.AddDays(-1), buy, sell)]), news ?? [], results ?? []);

    [Fact]
    public void HealthyStock_PassesAllEightSteps()
    {
        var steps = StepScreener.Evaluate(Stock(), Inputs());
        Assert.Equal(8, steps.Count);
        Assert.All(steps, s => Assert.Equal(StepStatus.Pass, s.Status));
    }

    [Theory]
    [InlineData(103, StepStatus.Pass)]
    [InlineData(97, StepStatus.Pass)]
    [InlineData(103.1, StepStatus.Fail)]
    [InlineData(96.9, StepStatus.Fail)]
    public void NearSma20_AllowsThreePercentEitherSide(double price, StepStatus expected) =>
        Assert.Equal(expected, StepScreener.Evaluate(Stock(price: price), Inputs())[3].Status);

    [Theory]
    [InlineData(2_000_000, StepStatus.Pass)]
    [InlineData(1_999_999, StepStatus.Fail)]
    public void Liquidity_NeedsTwoMillion(double value, StepStatus expected) =>
        Assert.Equal(expected, StepScreener.Evaluate(Stock(avgValue: value), Inputs())[4].Status);

    [Fact]
    public void MissingData_IsUnknown_NeverPass()
    {
        var steps = StepScreener.Evaluate(Stock(sma200: null, avgValue: null, periodEnd: new DateOnly(2026, 6, 30)),
            new ScreenerInputs(Today, null, null, null));
        foreach (var i in new[] { 0, 4, 5, 6, 7 }) Assert.Equal(StepStatus.Unknown, steps[i].Status);
    }

    [Fact]
    public void Earnings_ComparesOnlyQuartersOfCurrentFiscalYear()
    {
        Assert.Equal((60, 35), StepScreener.YearToDate(Stock()));
        Assert.Equal((30, 20), StepScreener.YearToDate(Stock(period: "2027-Q1")));
        Assert.Null(StepScreener.YearToDate(Stock(quarters: [30, null, 10, 99, 20, 10, 5, 99])));
    }

    [Fact]
    public void Earnings_SmallerLossIsNotProfitGrowth() =>
        Assert.Equal(StepStatus.Fail, StepScreener.Evaluate(Stock(quarters: [-1, -1, -1, 0, -5, -5, -5, 0]), Inputs())[5].Status);

    [Theory]
    [InlineData("9 شهور", "صافي ربح 239.2 مليون +56% | نمو قوي", StepStatus.Pass)]
    [InlineData("9 شهور", "صافي ربح 14.5 مليون (كان 181.5 مليون) −92% | نزل", StepStatus.Fail)]
    [InlineData("9 شهور", "صافي ربح مجمع 2.949 مليار (ثابت تقريبًا) | المستقل −1%", StepStatus.Unknown)]
    [InlineData("سنة 2025", "صافي ربح 25 مليون +32% | متأخرة", StepStatus.Fail)]
    public void Earnings_StaleNumbers_FallBackToPublishedResults(string period, string text, StepStatus expected)
    {
        var stale = Stock(period: "2026-Q2", periodEnd: new DateOnly(2026, 6, 30));
        Assert.Equal(expected, StepScreener.Evaluate(stale, Inputs(results: [new("AAAA", period, text)]))[5].Status);
    }

    [Theory]
    [InlineData("2026-12-22", "2026-09-30")]
    [InlineData("2026-11-20", "2026-06-30")]
    [InlineData("2026-02-15", "2025-09-30")]
    public void LatestDueQuarterEnd_RespectsFilingGrace(string today, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), StepScreener.LatestDueQuarterEnd(DateOnly.Parse(today)));

    [Fact]
    public void BigMoney_NetSellFails_AndNoTradesIsUnknown()
    {
        Assert.Equal(StepStatus.Fail, StepScreener.Evaluate(Stock(), Inputs(buy: 5, sell: 10))[6].Status);
        var none = Inputs() with { BigTrades = new BigTradeSheet([Today], []) };
        Assert.Equal(StepStatus.Unknown, StepScreener.Evaluate(Stock(), none)[6].Status);
    }

    [Theory]
    [InlineData("AAAA: غرامة 10,000 جنيه من لجنة القيد", true)]
    [InlineData("AAAA: دعوى فسخ عقد الأرض اتأجلت", true)]
    [InlineData("AAAA: زيادة رأس المال 700 مليون جنيه", true)]
    [InlineData("AAAA: زيادة رأس المال 100% (سهم مجاني لكل سهم)", false)]
    [InlineData("AAAA: الجمعية وافقت على اندماج شركة تانية فيها", true)]
    [InlineData("إيقاف 10 دقايق: AAAA", false)]
    [InlineData("اللجنة رجعت في غرامات سابقة على AAAA", false)]
    [InlineData("أكبر صفقات الكبار: بيع في AAAA وشرا في BBBB بعد إفصاح الشطب", false)]
    [InlineData("تنبيهات: AAAA هتشغّل مصنعين", false)]
    [InlineData("AAAA: كوبون 1 جنيه للسهم", false)]
    public void RedFlags_IgnoreRoutineNews(string text, bool expected) =>
        Assert.Equal(expected, StepScreener.IsRedFlag(text));

    [Fact]
    public void Disclosures_OlderThanWindow_AreIgnored()
    {
        var old = new Disclosure(Today.AddDays(-31), "AAAA: غرامة", ["AAAA"]);
        var recent = old with { Date = Today.AddDays(-30) };
        Assert.Equal(StepStatus.Pass, StepScreener.Evaluate(Stock(), Inputs(news: [old]))[7].Status);
        Assert.Equal(StepStatus.Fail, StepScreener.Evaluate(Stock(), Inputs(news: [recent]))[7].Status);
    }

    [Fact]
    public void ParseBigTrades_ReadsTables_AndSkipsImageOnlySessions()
    {
        const string html = """
        <section class="card day" id="d2026-12-21"><table><thead><tr><th>#</th></tr></thead><tbody>
        <tr><td>1</td><td>سهم <small>AAAA</small></td><td><span>126</span></td><td><span class="n">5,094.1</span> <small>(2)</small></td><td><span class="n">86.7</span> <small>(1)</small></td><td>−70.7</td></tr>
        </tbody></table></section>
        <section class="card day" id="d2026-12-10"><img src="c01.jpg"></section>
        """;
        var sheet = RaylReportsProvider.ParseBigTrades(html);
        Assert.Equal(new DateOnly(2026, 12, 21), Assert.Single(sheet.Sessions));
        Assert.Equal(new BigTrade("AAAA", new DateOnly(2026, 12, 21), 5094.1, 86.7), Assert.Single(sheet.Trades));
    }

    [Fact]
    public void ParseDisclosures_KeepsNewsOfEachCompanySeparate_AndInheritsHeading()
    {
        const string html = """
        <section class="card day" id="d1213"><p>🔁 أولى AAAA اشترت أسهم خزينة • ⚖️ تانية BBBB: دعوى اتأجلت • ⏸️ إيقاف 10 دقايق: تالتة CCCC • رابعة DDDD</p></section>
        <section class="card day" id="d1229"><p>أولى AAAA: خبر</p></section>
        """;
        var list = RaylReportsProvider.ParseDisclosures(html, Today);
        string TextOf(string s) => list.First(d => d.Symbols.Contains(s)).Text;
        Assert.DoesNotContain("دعوى", TextOf("AAAA"));
        Assert.Contains("دعوى", TextOf("BBBB"));
        Assert.Contains("10 دقايق", TextOf("DDDD"));
        Assert.Equal(new DateOnly(2026, 12, 13), list[0].Date);
        Assert.Equal(new DateOnly(2025, 12, 29), list[^1].Date);
    }

    [Fact]
    public void ParseScreener_KeepsPoundStocksOnly_AndExactPeriodEnd()
    {
        const string json = """
        {"data":[
          {"d":["AAAA","A","stock","EGP",10,1,2,3,4,5,"2026-Q3",1790726400,[1,null,3]]},
          {"d":["USDX","U","stock","USD",10,1,2,3,4,5,null,null,null]}
        ]}
        """;
        using var doc = JsonDocument.Parse(json);
        var s = Assert.Single(TradingViewScreener.Parse(doc.RootElement));
        Assert.Equal(Q3End, s.FiscalPeriodEnd);
        Assert.Equal([1, null, 3], s.QuarterlyNetIncome);
    }
}
