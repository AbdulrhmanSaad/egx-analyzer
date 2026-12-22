using System.Text.Json;
using EgxAnalyzer.Api.Domain;
using EgxAnalyzer.Api.Services;

namespace EgxAnalyzer.Api.Providers;

/// <summary>تاريخ يومي OHLCV من Yahoo Finance (رمز السهم + ".CA"). مصدر غير رسمي.</summary>
public class YahooChartProvider(HttpClient http) : IHistoryProvider
{
    public async Task<List<Candle>> GetDailyAsync(string symbol, string range, CancellationToken ct)
    {
        var url = $"https://query1.finance.yahoo.com/v8/finance/chart/{Uri.EscapeDataString(symbol)}.CA?range={range}&interval=1d";
        using var resp = await http.GetAsync(url, ct);
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound) return [];
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return Parse(symbol, doc.RootElement);
    }

    public static List<Candle> Parse(string symbol, JsonElement root)
    {
        var list = new List<Candle>();
        if (!root.TryGetProperty("chart", out var chart)
            || !chart.TryGetProperty("result", out var results)
            || results.ValueKind != JsonValueKind.Array || results.GetArrayLength() == 0) return list;

        var r = results[0];
        if (!r.TryGetProperty("timestamp", out var ts) || ts.ValueKind != JsonValueKind.Array) return list;

        var offset = r.GetProperty("meta").TryGetProperty("gmtoffset", out var g) ? g.GetInt32() : 7200;
        var q = r.GetProperty("indicators").GetProperty("quote")[0];
        var (o, h, l, c, v) = (q.GetProperty("open"), q.GetProperty("high"), q.GetProperty("low"),
                               q.GetProperty("close"), q.GetProperty("volume"));

        var seen = new HashSet<DateOnly>();
        for (var i = 0; i < ts.GetArrayLength(); i++)
        {
            // Yahoo بيرجع null للشمعة الناقصة (زي اليوم الجاري)
            if (o[i].ValueKind != JsonValueKind.Number || h[i].ValueKind != JsonValueKind.Number ||
                l[i].ValueKind != JsonValueKind.Number || c[i].ValueKind != JsonValueKind.Number) continue;

            var date = MarketClock.DateFromUnix(ts[i].GetInt64(), offset);
            if (!seen.Add(date)) continue;

            list.Add(new Candle
            {
                Symbol = symbol,
                Date = date,
                Open = o[i].GetDouble(),
                High = h[i].GetDouble(),
                Low = l[i].GetDouble(),
                Close = c[i].GetDouble(),
                Volume = v[i].ValueKind == JsonValueKind.Number ? v[i].GetDouble() : 0
            });
        }
        return list;
    }
}
