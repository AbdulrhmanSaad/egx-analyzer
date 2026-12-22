using System.Net.Http.Json;
using System.Text.Json;
using EgxAnalyzer.Api.Services;

namespace EgxAnalyzer.Api.Providers;

/// <summary>مؤشرات البورصة (EGX30 وغيره) من TradingView، متأخرة 15 دقيقة. مصدر غير رسمي.</summary>
public class TradingViewIndices(HttpClient http) : IIndexProvider
{
    private static readonly (string Ticker, string NameAr)[] Indices =
    [
        ("EGX:EGX30", "إيجي إكس 30"),
        ("EGX:EGX70EWI", "إيجي إكس 70 متساوي الأوزان"),
        ("EGX:EGX100EWI", "إيجي إكس 100 متساوي الأوزان")
    ];

    public async Task<List<IndexQuote>> GetAsync(CancellationToken ct)
    {
        var body = new
        {
            symbols = new { tickers = Indices.Select(i => i.Ticker) },
            columns = new[] { "name", "close", "change", "high", "low", "time" }
        };
        using var resp = await http.PostAsJsonAsync("https://scanner.tradingview.com/global/scan", body, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return Parse(doc.RootElement);
    }

    public static List<IndexQuote> Parse(JsonElement root)
    {
        var byTicker = new Dictionary<string, IndexQuote>();
        if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
        {
            foreach (var row in data.EnumerateArray())
            {
                var ticker = row.GetProperty("s").GetString() ?? "";
                var d = row.GetProperty("d");
                var meta = Array.Find(Indices, i => i.Ticker == ticker);
                if (meta.Ticker is null || d[1].ValueKind != JsonValueKind.Number) continue;

                DateOnly? date = d[5].ValueKind == JsonValueKind.Number
                    ? MarketClock.DateFromUnix(d[5].GetInt64()) : null;
                byTicker[ticker] = new IndexQuote(
                    d[0].GetString() ?? ticker, meta.NameAr, d[1].GetDouble(),
                    d[2].ValueKind == JsonValueKind.Number ? d[2].GetDouble() : 0,
                    Num(d, 3), Num(d, 4), date);
            }
        }
        // بنفس ترتيب التعريف
        return Indices.Where(i => byTicker.ContainsKey(i.Ticker)).Select(i => byTicker[i.Ticker]).ToList();
    }

    private static double? Num(JsonElement d, int i) => d[i].ValueKind == JsonValueKind.Number ? d[i].GetDouble() : null;
}
