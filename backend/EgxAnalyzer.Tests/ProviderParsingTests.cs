using System.Text.Json;
using EgxAnalyzer.Api.Ai;
using EgxAnalyzer.Api.Providers;
using Xunit;

namespace EgxAnalyzer.Tests;

public class ProviderParsingTests
{
    [Fact]
    public void TradingView_ParsesStockAndTodayCandle_SkipsNonStocks()
    {
        const string json = """
        {"totalCount":2,"data":[
          {"s":"EGX:COMI","d":["COMI","Commercial International Bank","stock","Finance","Regional Banks",1794384000,
            130.34,-0.5,131,131,129,2633466,446073134033,6.27,21.15,1.86,34.3,0.35,4.58,239712949000,71380337000]},
          {"s":"EGX:EGS65861C014","d":["EGS65861C014","Some bond","bond",null,null,null,
            100,0,null,null,null,null,null,null,null,null,null,null,null,null,null]}
        ]}
        """;
        using var doc = JsonDocument.Parse(json);
        var r = TradingViewScanner.Parse(doc.RootElement);

        var s = Assert.Single(r);
        Assert.Equal("COMI", s.Stock.Symbol);
        Assert.Equal(130.34, s.Stock.Price);
        Assert.Equal(6.27, s.Stock.PriceEarnings);
        Assert.NotNull(s.TodayCandle);
        Assert.Equal(new DateOnly(2026, 11, 11), s.TodayCandle!.Date);
        Assert.Equal(130.34, s.TodayCandle.Close);
    }

    [Fact]
    public void TradingView_SkipsIsinStyleSymbols()
    {
        const string json = """
        {"data":[{"s":"EGX:X","d":["EGS30AJ1C016-EGP","Sukuk","stock",null,null,1794384000,
          10.06,0,10,10,10,100,null,null,null,null,null,null,null,null,null]}]}
        """;
        using var doc = JsonDocument.Parse(json);
        Assert.Empty(TradingViewScanner.Parse(doc.RootElement));
    }

    [Fact]
    public void TradingView_ArabicNames_KeepsOnlyArabicOnes()
    {
        const string json = """
        {"data":[
          {"s":"EGX:ABUK","d":["ABUK","ابوقير للاسمدة"]},
          {"s":"EGX:ACAP","d":["ACAP","A Capital Holding"]}
        ]}
        """;
        using var doc = JsonDocument.Parse(json);
        var map = TradingViewScanner.ParseArabicNames(doc.RootElement);

        Assert.Single(map);
        Assert.Equal("ابوقير للاسمدة", map["ABUK"]);
    }

    [Fact]
    public void Yahoo_SkipsNullCandles()
    {
        const string json = """
        {"chart":{"result":[{"meta":{"gmtoffset":7200},
          "timestamp":[1793865600,1794124800,1794384000],
          "indicators":{"quote":[{
            "open":[126.5,128.0,null],"high":[128.9,128.0,null],"low":[126.5,126.8,null],
            "close":[128.0,127.3,null],"volume":[4085715,1295713,null]}]}}]}}
        """;
        using var doc = JsonDocument.Parse(json);
        var r = YahooChartProvider.Parse("COMI", doc.RootElement);

        Assert.Equal(2, r.Count);
        Assert.Equal(new DateOnly(2026, 11, 5), r[0].Date);
        Assert.Equal(128.0, r[0].Close);
    }

    [Fact]
    public void Yahoo_ErrorResponseGivesEmptyList()
    {
        using var doc = JsonDocument.Parse("""{"chart":{"result":null,"error":{"code":"Not Found"}}}""");
        Assert.Empty(YahooChartProvider.Parse("XXX", doc.RootElement));
    }

    [Fact]
    public void GoogleNews_ParsesAndSortsNewestFirst()
    {
        const string xml = """
        <rss><channel>
          <item><title>خبر قديم - عكاظ</title><link>https://x/1</link><pubDate>Mon, 09 Nov 2026 13:15:19 GMT</pubDate><source>عكاظ</source></item>
          <item><title>خبر جديد</title><link>https://x/2</link><pubDate>Tue, 10 Nov 2026 08:41:22 GMT</pubDate></item>
        </channel></rss>
        """;
        var r = GoogleNewsProvider.Parse(xml);
        Assert.Equal(2, r.Count);
        Assert.Equal("خبر جديد", r[0].Title);
        Assert.Equal("عكاظ", r[1].Source);
    }

    [Fact]
    public void Ai_ParsesJsonWrappedInCodeFence()
    {
        const string text = """
        ```json
        {"trend":"صاعد","technicalSummary":"أ","fundamentalSummary":"ب","newsSummary":"ج",
         "scenarios":[{"name":"صاعد","description":"د","levels":[132.2]}],"risks":["خطر"]}
        ```
        """;
        var r = OpenAiCompatibleAnalyst.Parse(text);
        Assert.Equal("صاعد", r.Trend);
        Assert.Equal(132.2, r.Scenarios[0].Levels![0]);
    }

    [Fact]
    public void Ai_RejectsNonJson() =>
        Assert.Throws<InvalidOperationException>(() => OpenAiCompatibleAnalyst.Parse("مفيش JSON هنا"));
}
