using EgxAnalyzer.Api.Domain;

namespace EgxAnalyzer.Api.Analysis;

/// <summary>
/// بيعدّل الشموع القديمة بأثر رجعي لما يلاقي قفزة سعر مستحيلة مع الحد اليومي للبورصة (±10%):
/// انقسام أسهم، أسهم مجانية، أو اختلاف وحدة السعر بين مصدرين (Yahoo و TradingView).
/// من غير ده الدعوم والمقاومات والمؤشرات والاختبار التاريخي بيتلخبطوا (سهم "نزل 50%" في يوم وهو بس اتقسم).
/// </summary>
public static class CandleAdjuster
{
    private const double DailyLimit = 1.10;

    /// <param name="ascending">الشموع مرتبة تصاعديًا بالتاريخ. مش بتتعدّل (بنرجّع نسخ).</param>
    public static List<Candle> Adjust(IReadOnlyList<Candle> ascending)
    {
        var n = ascending.Count;
        var result = new List<Candle>(n);
        if (n == 0) return result;

        var tmp = new Candle[n];
        double factor = 1; // معامل تحويل الأسعار الخام للمستوى الحالي

        for (var i = n - 1; i >= 0; i--)
        {
            var c = ascending[i];
            tmp[i] = new Candle
            {
                Symbol = c.Symbol, Date = c.Date,
                Open = c.Open * factor, High = c.High * factor, Low = c.Low * factor, Close = c.Close * factor,
                Volume = c.Volume / factor
            };

            if (i > 0 && ascending[i - 1].Close > 0 && c.Close > 0)
            {
                var r = c.Close / ascending[i - 1].Close;
                if (IsImpossibleMove(r, ascending[i - 1].Date, c.Date)) factor *= r;
            }
        }

        result.AddRange(tmp);
        return result;
    }

    /// <summary>
    /// الحركة المسموحة بين شمعتين = 1.1 أُس عدد جلسات التداول بينهم (أحد–خميس)، وبنزوّد جلسة كهامش أمان
    /// (فتح بعد إيقاف، أو حد أوسع في بعض الحالات).
    /// </summary>
    public static bool IsImpossibleMove(double ratio, DateOnly from, DateOnly to)
    {
        if (ratio <= 0) return false;
        var allowed = Math.Pow(DailyLimit, SessionsBetween(from, to) + 1);
        return ratio > allowed || ratio < 1 / allowed;
    }

    /// <summary>عدد أيام الأحد–الخميس في الفترة (from, to].</summary>
    public static int SessionsBetween(DateOnly from, DateOnly to)
    {
        var count = 0;
        for (var d = from.AddDays(1); d <= to; d = d.AddDays(1))
            if (d.DayOfWeek is not (DayOfWeek.Friday or DayOfWeek.Saturday)) count++;
        return Math.Max(1, count);
    }

    /// <summary>
    /// معامل التعديل لتاريخ معين = سعر الإغلاق المعدّل ÷ الخام (عشان نحوّل سعر/هدف/وقف متخزّن قبل الانقسام).
    /// </summary>
    public static double FactorAt(IReadOnlyList<Candle> raw, IReadOnlyList<Candle> adjusted, DateOnly date)
    {
        // آخر شمعة في التاريخ ده أو قبله (الترشيح ممكن يتولد في يوم مفيهوش شمعة)
        for (var i = Math.Min(raw.Count, adjusted.Count) - 1; i >= 0; i--)
            if (raw[i].Date <= date && raw[i].Close > 0) return adjusted[i].Close / raw[i].Close;
        return 1;
    }
}
