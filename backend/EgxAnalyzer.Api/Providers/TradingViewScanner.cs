using System.Net.Http.Json;
using System.Text.Json;
using EgxAnalyzer.Api.Domain;
using EgxAnalyzer.Api.Services;

namespace EgxAnalyzer.Api.Providers;

/// <summary>أسعار متأخرة 15 دقيقة + مؤشرات مالية، طلب واحد لكل السوق. مصدر غير رسمي.</summary>
public class TradingViewScanner(HttpClient http) : IQuoteProvider
{
    private static readonly string[] Columns =
    [
        "name", "description", "type", "sector", "industry", "time",          // 0-5
        "close", "change", "open", "high", "low", "volume", "market_cap_basic", // 6-12
        "price_earnings_ttm", "earnings_per_share_basic_ttm", "price_book_fq",  // 13-15
        "return_on_equity_fq", "debt_to_equity_fq", "dividends_yield",          // 16-18
        "total_revenue_ttm", "net_income_ttm",                                  // 19-20
        "indexes"                                                               // 21
    ];

    public async Task<List<MarketSnapshot>> GetAllAsync(CancellationToken ct)
    {
        var body = new
        {
            columns = Columns,
            range = new[] { 0, 1000 },
            sort = new { sortBy = "name", sortOrder = "asc" }
        };

        using var resp = await http.PostAsJsonAsync("https://scanner.tradingview.com/egypt/scan", body, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var list = Parse(doc.RootElement);

        // الأسماء العربية: طلب تاني بـ lang=ar. لو فشل نكمّل بالإنجليزي.
        try
        {
            var arBody = new
            {
                columns = new[] { "name", "description" },
                options = new { lang = "ar" },
                range = new[] { 0, 1000 },
                sort = new { sortBy = "name", sortOrder = "asc" }
            };
            using var arResp = await http.PostAsJsonAsync("https://scanner.tradingview.com/egypt/scan", arBody, ct);
            arResp.EnsureSuccessStatusCode();
            using var arDoc = JsonDocument.Parse(await arResp.Content.ReadAsStringAsync(ct));
            var names = ParseArabicNames(arDoc.RootElement);
            foreach (var s in list)
                if (names.TryGetValue(s.Stock.Symbol, out var ar)) s.Stock.NameAr = ar;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            // نكمّل من غير أسماء عربي
        }
        return list;
    }

    /// <summary>symbol → الاسم العربي. الأسماء اللي لسه بالإنجليزي عند TradingView بتتتجاهل.</summary>
    public static Dictionary<string, string> ParseArabicNames(JsonElement root)
    {
        var map = new Dictionary<string, string>();
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return map;
        foreach (var row in data.EnumerateArray())
        {
            var d = row.GetProperty("d");
            var symbol = Str(d, 0);
            var name = Str(d, 1);
            if (symbol is not null && name is not null && name.Any(c => c is >= '؀' and <= 'ۿ'))
                map[symbol] = name.Trim();
        }
        return map;
    }

    public static List<MarketSnapshot> Parse(JsonElement root)
    {
        var list = new List<MarketSnapshot>();
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return list;

        var now = DateTime.UtcNow;
        foreach (var row in data.EnumerateArray())
        {
            var d = row.GetProperty("d");
            var type = Str(d, 2);
            if (type is not null && type != "stock") continue; // نستبعد السندات والصناديق

            var symbol = Str(d, 0);
            var price = Num(d, 6);
            if (string.IsNullOrWhiteSpace(symbol) || price is null) continue;
            if (symbol.StartsWith("EGS", StringComparison.Ordinal) && symbol.Length > 8) continue; // أدوات دين/ISIN مش أسهم

            var stock = new Stock
            {
                Symbol = symbol,
                Name = Str(d, 1) ?? symbol,
                Sector = Str(d, 3),
                Industry = Str(d, 4),
                Price = price,
                ChangePercent = Num(d, 7),
                Open = Num(d, 8),
                High = Num(d, 9),
                Low = Num(d, 10),
                Volume = Num(d, 11),
                MarketCap = Num(d, 12),
                PriceEarnings = Num(d, 13),
                Eps = Num(d, 14),
                PriceBook = Num(d, 15),
                ReturnOnEquity = Num(d, 16),
                DebtToEquity = Num(d, 17),
                DividendYield = Num(d, 18),
                Revenue = Num(d, 19),
                NetIncome = Num(d, 20),
                Egx30 = InIndex(d, 21, "EGX:EGX30"),
                QuoteUpdatedAt = now
            };

            // عمود time = بداية يوم التداول؛ بنستخدمه كتاريخ الشمعة (صح حتى في أيام الإجازة).
            Candle? candle = null;
            var t = Num(d, 5);
            var (o, h, l, v) = (stock.Open, stock.High, stock.Low, stock.Volume);
            if (t is not null && o > 0 && h > 0 && l > 0 && v > 0)
            {
                candle = new Candle
                {
                    Symbol = symbol,
                    Date = MarketClock.DateFromUnix((long)t.Value),
                    Open = o.Value, High = h.Value, Low = l.Value, Close = price.Value, Volume = v.Value
                };
            }

            list.Add(new MarketSnapshot(stock, candle));
        }
        return list;
    }

    /// <summary>عمود indexes بيرجع قايمة {name, proname}؛ بنشوف لو السهم عضو في المؤشر ده.</summary>
    private static bool InIndex(JsonElement d, int i, string proname)
    {
        if (i >= d.GetArrayLength() || d[i].ValueKind != JsonValueKind.Array) return false;
        foreach (var idx in d[i].EnumerateArray())
            if (idx.TryGetProperty("proname", out var p) && p.GetString() == proname) return true;
        return false;
    }

    private static string? Str(JsonElement d, int i) =>
        d[i].ValueKind == JsonValueKind.String ? d[i].GetString() : null;

    private static double? Num(JsonElement d, int i) =>
        d[i].ValueKind == JsonValueKind.Number ? d[i].GetDouble() : null;
}
