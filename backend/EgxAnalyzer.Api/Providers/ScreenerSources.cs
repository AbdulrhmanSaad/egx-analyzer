using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace EgxAnalyzer.Api.Providers;

/// <summary>بيانات السهم اللي محتاجها فلتر الخطوات (متوسطات وسيولة وأرباح ربع سنوية).</summary>
/// <param name="FiscalPeriod">آخر فترة مالية منشورة، بصيغة 2026-Q3 (ربع مالي مش ميلادي).</param>
/// <param name="QuarterlyNetIncome">صافي الربح ربع بربع، الأحدث الأول.</param>
public record ScreenerStock(
    string Symbol, string Name, double Price,
    double? Sma20, double? Sma50, double? Sma100, double? Sma200, double? AvgValue30d,
    string? FiscalPeriod, DateOnly? FiscalPeriodEnd, IReadOnlyList<double?> QuarterlyNetIncome);

/// <summary>صفقات الكبار على سهم في جلسة واحدة، بالمليون جنيه.</summary>
public record BigTrade(string Symbol, DateOnly Date, double Buy, double Sell);

public record Disclosure(DateOnly Date, string Text, IReadOnlyList<string> Symbols);

/// <summary>صف من جدول نتايج الشركات (نص زي ما هو منشور).</summary>
public record CompanyResult(string Symbol, string Period, string Text);

public record BigTradeSheet(IReadOnlyList<DateOnly> Sessions, IReadOnlyList<BigTrade> Trades);

public interface IScreenerMarketProvider
{
    Task<List<ScreenerStock>> GetAsync(CancellationToken ct);
}

public interface IMarketReportsProvider
{
    Task<BigTradeSheet> GetBigTradesAsync(CancellationToken ct);
    Task<List<Disclosure>> GetDisclosuresAsync(CancellationToken ct);
    Task<List<CompanyResult>> GetResultsAsync(CancellationToken ct);
}

/// <summary>الأسهم المقيدة بالجنيه بس، من نفس مصدر الأسعار. مصدر غير رسمي.</summary>
public class TradingViewScreener(HttpClient http) : IScreenerMarketProvider
{
    private static readonly string[] Columns =
    [
        "name", "description", "type", "currency", "close",                       // 0-4
        "SMA20", "SMA50", "SMA100", "SMA200", "AvgValue.Traded_30d",              // 5-9
        "fiscal_period_current", "fiscal_period_end_current", "net_income_fq_h"   // 10-12
    ];

    public async Task<List<ScreenerStock>> GetAsync(CancellationToken ct)
    {
        var body = new { columns = Columns, range = new[] { 0, 1000 }, sort = new { sortBy = "name", sortOrder = "asc" } };
        using var resp = await http.PostAsJsonAsync("https://scanner.tradingview.com/egypt/scan", body, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return Parse(doc.RootElement);
    }

    public static List<ScreenerStock> Parse(JsonElement root)
    {
        var list = new List<ScreenerStock>();
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return list;

        foreach (var row in data.EnumerateArray())
        {
            var d = row.GetProperty("d");
            var symbol = Str(d[0]);
            if (symbol is null || Str(d[2]) != "stock" || Str(d[3]) != "EGP" || Num(d[4]) is not { } price) continue;
            if (symbol.StartsWith("EGS", StringComparison.Ordinal) && symbol.Length > 8) continue; // أدوات دين/ISIN مش أسهم

            DateOnly? periodEnd = Num(d[11]) is { } t
                ? DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds((long)t).UtcDateTime)
                : null;
            var quarters = d[12].ValueKind == JsonValueKind.Array ? d[12].EnumerateArray().Select(Num).ToList() : [];

            list.Add(new ScreenerStock(symbol, Str(d[1]) ?? symbol, price,
                Num(d[5]), Num(d[6]), Num(d[7]), Num(d[8]), Num(d[9]), Str(d[10]), periodEnd, quarters));
        }
        return list;
    }

    private static string? Str(JsonElement e) => e.ValueKind == JsonValueKind.String ? e.GetString() : null;
    private static double? Num(JsonElement e) => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : null;
}

/// <summary>
/// صفحات رايل العامة (raylcharts.com): كشف الكبار (من صفقات ثاندر)، وإفصاحات البورصة، ونتايج الشركات.
/// موقع البورصة الرسمي بيرفض الطلبات اللي مش من متصفح. مصدر غير رسمي وشكل الصفحات ممكن يتغير.
/// </summary>
public partial class RaylReportsProvider(HttpClient http) : IMarketReportsProvider
{
    private const string BaseUrl = "https://raylcharts.com/";

    public async Task<BigTradeSheet> GetBigTradesAsync(CancellationToken ct) =>
        NotEmpty(ParseBigTrades(await http.GetStringAsync(BaseUrl + "bigmoney", ct)), s => s.Trades.Count);

    public async Task<List<Disclosure>> GetDisclosuresAsync(CancellationToken ct) =>
        NotEmpty(ParseDisclosures(await http.GetStringAsync(BaseUrl + "news", ct), Services.MarketClock.Today), l => l.Count);

    public async Task<List<CompanyResult>> GetResultsAsync(CancellationToken ct) =>
        NotEmpty(ParseResults(await http.GetStringAsync(BaseUrl + "results", ct)), l => l.Count);

    /// <summary>صفحة فاضية معناها إن شكلها اتغير، مش إن مفيش بيانات؛ لازم تبان كعطل.</summary>
    private static T NotEmpty<T>(T parsed, Func<T, int> count) =>
        count(parsed) > 0 ? parsed : throw new FormatException("شكل صفحة المصدر اتغير ومفيش بيانات اتقرت منها.");

    public static BigTradeSheet ParseBigTrades(string html)
    {
        var sessions = new List<DateOnly>();
        var trades = new List<BigTrade>();
        foreach (var section in Sections(html))
        {
            var id = SessionId().Match(section);
            if (!id.Success) continue;
            var date = DateOnly.ParseExact(id.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture);

            var before = trades.Count;
            foreach (Match row in Row().Matches(section))
            {
                var cells = Cell().Matches(row.Value).Select(m => m.Groups[1].Value).ToList();
                if (cells.Count < 6) continue;
                var symbol = Small().Match(cells[1]).Groups[1].Value.Trim();
                if (symbol.Length > 0 && FirstNumber(cells[3]) is { } buy && FirstNumber(cells[4]) is { } sell)
                    trades.Add(new BigTrade(symbol, date, buy, sell));
            }
            if (trades.Count > before) sessions.Add(date); // الجلسات القديمة منشورة صور بس
        }
        return new BigTradeSheet(sessions, trades);
    }

    public static List<Disclosure> ParseDisclosures(string html, DateOnly today)
    {
        var list = new List<Disclosure>();
        foreach (var section in Sections(html))
        {
            var id = NewsId().Match(section);
            if (!id.Success || !DateOnly.TryParseExact($"{today.Year}{id.Groups[1].Value}", "yyyyMMdd", out var date)) continue;
            if (date > today) date = date.AddYears(-1); // الـ id فيه شهر ويوم بس

            foreach (var line in Break().Split(section))
            {
                // العنوان قبل ":" (من غير رمز سهم) بيسري على اللي بعده: "غرامات: شركة AAAA • شركة BBBB"
                string? heading = null;
                foreach (var part in Text(line).Split('•', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var colon = part.IndexOf(':');
                    if (colon > 0) heading = Ticker().IsMatch(part[..colon]) ? null : part[..colon];
                    var symbols = Ticker().Matches(part).Select(m => m.Value).Distinct().ToList();
                    if (symbols.Count == 0) continue;
                    var text = colon <= 0 && heading is not null ? $"{heading}: {part}" : part;
                    list.Add(new Disclosure(date, text, symbols));
                }
            }
        }
        return list;
    }

    public static List<CompanyResult> ParseResults(string html)
    {
        var list = new List<CompanyResult>();
        foreach (Match row in Row().Matches(html))
        {
            var cells = Cell().Matches(row.Value).Select(m => m.Groups[1].Value).ToList();
            if (cells.Count < 6) continue;
            var symbol = Ticker().Match(Text(cells[1])).Value;
            if (symbol.Length > 0) list.Add(new CompanyResult(symbol, Text(cells[2]), $"{Text(cells[3])} | {Text(cells[5])}"));
        }
        return list;
    }

    private static IEnumerable<string> Sections(string html) => SectionStart().Split(html).Skip(1);

    private static string Text(string html) =>
        Spaces().Replace(WebUtility.HtmlDecode(Tag().Replace(html, " ")), " ").Trim();

    private static double? FirstNumber(string cell)
    {
        var m = Number().Match(Text(cell).Replace('\u2212', '-').Replace(",", ""));
        return m.Success ? double.Parse(m.Value, CultureInfo.InvariantCulture) : null;
    }

    [GeneratedRegex("(?=<section class=\"card day\")")] private static partial Regex SectionStart();
    [GeneratedRegex("^<section[^>]*id=\"d(\\d{4}-\\d{2}-\\d{2})\"")] private static partial Regex SessionId();
    [GeneratedRegex("^<section[^>]*id=\"[a-z]+(\\d{4})\"")] private static partial Regex NewsId();
    [GeneratedRegex("<tr[^>]*>.*?</tr>", RegexOptions.Singleline)] private static partial Regex Row();
    [GeneratedRegex("<td[^>]*>(.*?)</td>", RegexOptions.Singleline)] private static partial Regex Cell();
    [GeneratedRegex("<small>(.*?)</small>", RegexOptions.Singleline)] private static partial Regex Small();
    [GeneratedRegex("<br\\s*/?>|</?(?:p|li|div|h\\d|tr)\\b[^>]*>")] private static partial Regex Break();
    [GeneratedRegex("<[^>]+>")] private static partial Regex Tag();
    [GeneratedRegex("\\s+")] private static partial Regex Spaces();
    [GeneratedRegex("-?\\d+(?:\\.\\d+)?")] private static partial Regex Number();
    [GeneratedRegex("(?<![A-Za-z0-9])[A-Z]{4,6}(?![A-Za-z0-9])")] private static partial Regex Ticker();
}
