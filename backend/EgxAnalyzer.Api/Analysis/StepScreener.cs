using System.Globalization;
using System.Text.RegularExpressions;
using EgxAnalyzer.Api.Providers;

namespace EgxAnalyzer.Api.Analysis;

/// <summary>Unknown = البيانات مش كفاية للحكم؛ عمرها ما بتتحسب نجاح.</summary>
public enum StepStatus { Pass, Fail, Unknown }

public record StepResult(StepStatus Status, string Detail);

/// <summary>بيانات السوق المشتركة بين كل الأسهم. null = المصدر مش متاح.</summary>
public record ScreenerInputs(
    DateOnly Today,
    BigTradeSheet? BigTrades,
    IReadOnlyList<Disclosure>? Disclosures,
    IReadOnlyList<CompanyResult>? Results);

/// <summary>فلتر الـ 8 خطوات: ترتيب النتايج هو نفس ترتيب الخطوات.</summary>
public static partial class StepScreener
{
    public const double Sma20TolerancePct = 3;
    public const double MinAvgValue = 2_000_000;
    public const int BigTradesDays = 14;
    public const int DisclosureDays = 30;

    /// <summary>مهلة نشر القوايم 45 يوم، وبنزوّد هامش لحد ما المصادر تتحدث.</summary>
    private const int FilingGraceDays = 60;

    public static List<StepResult> Evaluate(ScreenerStock s, ScreenerInputs inputs) =>
    [
        Above(s.Price, s.Sma200, 200),
        Above(s.Price, s.Sma100, 100),
        Above(s.Price, s.Sma50, 50),
        NearSma20(s),
        Liquidity(s),
        Earnings(s, inputs),
        BigMoney(s.Symbol, inputs),
        CleanDisclosures(s.Symbol, inputs)
    ];

    private static StepResult Above(double price, double? sma, int days)
    {
        if (sma is not > 0) return new(StepStatus.Unknown, $"مفيش تاريخ كفاية لمتوسط {days}");
        var pct = (price / sma.Value - 1) * 100;
        return new(price > sma ? StepStatus.Pass : StepStatus.Fail, $"متوسط {days} = {F(sma.Value)} (السعر {Signed(pct)}%)");
    }

    private static StepResult NearSma20(ScreenerStock s)
    {
        if (s.Sma20 is not > 0) return new(StepStatus.Unknown, "مفيش تاريخ كفاية لمتوسط 20");
        var pct = Math.Round((s.Price / s.Sma20.Value - 1) * 100, 6); // من غير التقريب 103 مقابل 100 بتطلع 3.0000000000000027
        return new(Math.Abs(pct) <= Sma20TolerancePct ? StepStatus.Pass : StepStatus.Fail,
            $"متوسط 20 = {F(s.Sma20.Value)} (السعر {Signed(pct)}%)");
    }

    private static StepResult Liquidity(ScreenerStock s) => s.AvgValue30d is { } v
        ? new(v >= MinAvgValue ? StepStatus.Pass : StepStatus.Fail, $"متوسط {F(v / 1e6)} مليون جنيه في اليوم (30 جلسة)")
        : new(StepStatus.Unknown, "متوسط قيمة التداول مش متاح");

    // ---- الأرباح ----

    private static StepResult Earnings(ScreenerStock s, ScreenerInputs inputs)
    {
        var due = LatestDueQuarterEnd(inputs.Today);
        if (s.FiscalPeriodEnd >= due && YearToDate(s) is { } ytd)
        {
            var up = ytd.Current > 0 && ytd.Current > ytd.Previous;
            return new(up ? StepStatus.Pass : StepStatus.Fail,
                $"ربح من أول السنة المالية {F(ytd.Current / 1e6)} مليون (كان {F(ytd.Previous / 1e6)} مليون)");
        }

        // الأرقام ناقصة أو قديمة في المصدر الأول: نرجع لجدول النتايج
        if (inputs.Results is null) return new(StepStatus.Unknown, $"قوايم {Day(due)} مش متاحة في المصدر");
        var row = inputs.Results.FirstOrDefault(r => r.Symbol == s.Symbol && CoversQuarter(r.Period, due));
        if (row is null) return new(StepStatus.Fail, $"مفيش قوايم {Day(due)} في أي مصدر (متأخرة غالبًا)");
        return ProfitGrew(row.Text) is { } grew
            ? new(grew ? StepStatus.Pass : StepStatus.Fail, $"{row.Period}: {row.Text}")
            : new(StepStatus.Unknown, $"راجعها بنفسك: {row.Period}: {row.Text}");
    }

    /// <summary>آخر نهاية ربع المفروض قوايمه اتنشرت.</summary>
    public static DateOnly LatestDueQuarterEnd(DateOnly today)
    {
        var cutoff = today.AddDays(-FilingGraceDays);
        var quarterStart = new DateOnly(cutoff.Year, (cutoff.Month - 1) / 3 * 3 + 1, 1);
        var thisEnd = quarterStart.AddMonths(3).AddDays(-1);
        return thisEnd <= cutoff ? thisEnd : quarterStart.AddDays(-1);
    }

    /// <summary>مجموع أرباع السنة المالية لحد دلوقتي قصاد نفس الأرباع من السنة اللي فاتت.</summary>
    public static (double Current, double Previous)? YearToDate(ScreenerStock s)
    {
        var m = FiscalQuarter().Match(s.FiscalPeriod ?? "");
        if (!m.Success) return null;
        var n = m.Groups[1].Value[0] - '0';
        var current = s.QuarterlyNetIncome.Take(n).ToList();
        var previous = s.QuarterlyNetIncome.Skip(4).Take(n).ToList();
        if (previous.Count < n || current.Concat(previous).Any(v => v is null)) return null;
        return (current.Sum()!.Value, previous.Sum()!.Value);
    }

    private static bool CoversQuarter(string period, DateOnly end)
    {
        var (months, name) = end.Month switch
        {
            3 => ("3 شهور", "مارس"),
            6 => ("6 شهور", "يونيو"),
            9 => ("9 شهور", "سبتمبر"),
            _ => ("سنة", "ديسمبر")
        };
        var otherYear = AnyYear().Matches(period) is { Count: > 0 } years && years.All(y => y.Value != end.Year.ToString());
        return !otherYear && (period.Contains(months) || period.Contains(name) || period.Contains(Day(end)));
    }

    /// <summary>null لو النص مش واضح.</summary>
    public static bool? ProfitGrew(string text)
    {
        var profit = text.IndexOf("ربح", StringComparison.Ordinal);
        var loss = text.IndexOf("خسارة", StringComparison.Ordinal);
        if (loss >= 0 && (profit < 0 || loss < profit)) return false;
        if (profit < 0) return null;

        var clause = text[profit..].Split('•', '|')[0];
        if (clause.Contains("كان خسارة") || clause.Contains("كانت خسارة")) return true;
        var pct = SignedPercent().Match(clause);
        return pct.Success ? pct.Groups[1].Value == "+" : null;
    }

    // ---- الكبار ----

    private static StepResult BigMoney(string symbol, ScreenerInputs inputs)
    {
        if (inputs.BigTrades is null) return new(StepStatus.Unknown, "كشف صفقات الكبار مش متاح دلوقتي");
        var since = inputs.Today.AddDays(-BigTradesDays);
        var sessions = inputs.BigTrades.Sessions.Count(d => d >= since);
        var rows = inputs.BigTrades.Trades.Where(t => t.Symbol == symbol && t.Date >= since).ToList();
        if (rows.Count == 0) return new(StepStatus.Unknown, $"مفيش صفقات كبيرة مرصودة في آخر {sessions} جلسات متاحة");

        var (buy, sell) = (rows.Sum(r => r.Buy), rows.Sum(r => r.Sell));
        return new(buy > sell ? StepStatus.Pass : StepStatus.Fail,
            $"شراء {F(buy)} قصاد بيع {F(sell)} مليون (صافي {Signed(buy - sell)}، {sessions} جلسات متاحة)");
    }

    // ---- الإفصاحات ----

    private static StepResult CleanDisclosures(string symbol, ScreenerInputs inputs)
    {
        if (inputs.Disclosures is null) return new(StepStatus.Unknown, "الإفصاحات مش متاحة دلوقتي");
        var since = inputs.Today.AddDays(-DisclosureDays);
        var flags = inputs.Disclosures
            .Where(d => d.Date >= since && d.Symbols.Contains(symbol) && IsRedFlag(d.Text))
            .OrderByDescending(d => d.Date).ToList();
        return flags.Count == 0
            ? new(StepStatus.Pass, $"مفيش إنذارات مرصودة في آخر {DisclosureDays} يوم")
            : new(StepStatus.Fail, string.Join(" ‖ ", flags.Take(3).Select(d => $"{Day(d.Date)}: {d.Text}")));
    }

    public static bool IsRedFlag(string text)
    {
        if (NotAboutRisk().IsMatch(text)) return false;
        if (Penalty().IsMatch(text)) return true;
        return CapitalIncrease().IsMatch(text) && !text.Contains("مجاني") && !text.Contains("نموذج استخدام");
    }

    private static string F(double v) => v.ToString("#,0.##", CultureInfo.InvariantCulture);
    private static string Signed(double v) => v.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture);
    private static string Day(DateOnly d) => $"{d.Day}/{d.Month}/{d.Year}";

    [GeneratedRegex("^\\d{4}-Q([1-4])$")] private static partial Regex FiscalQuarter();
    [GeneratedRegex("\\b20\\d{2}\\b")] private static partial Regex AnyYear();
    [GeneratedRegex("([+\\-\u2212])\\s*\\d+(?:[.,]\\d+)?%")] private static partial Regex SignedPercent();

    // إيقاف 10 دقايق = إجراء روتيني لما السهم يتحرك 5% أو 10%؛ وغرامة اتلغت؛ وملخص صفقات السوق كله
    [GeneratedRegex("10 دقا|رجعت في غرام|صفقات الكبار")] private static partial Regex NotAboutRisk();
    [GeneratedRegex("غرام|إنذار|تنبيه(?!ات)|قضية|قضيتين|قضايا|دعوى|دعاوى|شطب|إيقاف|إفلاس|مخالف|تأخير قو|تحفظ|اندماج|دمج|عرض شراء")]
    private static partial Regex Penalty();
    [GeneratedRegex("(?:زيادة|رفع) رأس المال|حق اكتتاب")] private static partial Regex CapitalIncrease();
}
