using System.Text.Json;
using EgxAnalyzer.Api.Providers;
using EgxAnalyzer.Api.Services;

namespace EgxAnalyzer.Api.Ai;

public static class PromptBuilder
{
    public const string Disclaimer = "تحليل آلي للمعلومات فقط وليس توصية بالبيع أو الشراء.";

    public const string SystemPrompt = """
        أنت محلل أسواق مالية متخصص في البورصة المصرية. ستستلم بيانات سهم بصيغة JSON تحتوي على السعر والمؤشرات الفنية
        ومستويات الدعم والمقاومة والمؤشرات المالية وعناوين أخبار حديثة.

        القواعد:
        - اعتمد على الأرقام الواردة في البيانات فقط. ممنوع اختراع أي رقم أو خبر أو حدث غير موجود في البيانات.
        - إذا كانت بيانات معينة غير متوفرة (null) فاذكر أنها غير متوفرة ولا تخمّن.
        - اكتب بالعربية الفصحى المبسطة وبإيجاز.
        - لا تعطِ توصية صريحة بالشراء أو البيع؛ اشرح الصورة والسيناريوهات فقط.
        - في السيناريوهات استخدم مستويات الدعم والمقاومة المعطاة فقط.
        - الأخبار: لخّص ما يظهر في العناوين فقط، وإن لم توجد أخبار قل ذلك.

        أعد JSON فقط، بدون أي نص خارجه، بهذا الشكل بالضبط:
        {
          "trend": "صاعد" أو "هابط" أو "عرضي",
          "technicalSummary": "ملخص فني: الاتجاه والمؤشرات",
          "fundamentalSummary": "ملخص أساسي: التقييم والربحية والتوزيعات",
          "newsSummary": "ملخص الأخبار",
          "scenarios": [ { "name": "سيناريو صاعد", "description": "...", "levels": [أرقام] }, { "name": "سيناريو هابط", "description": "...", "levels": [أرقام] } ],
          "risks": ["..."]
        }
        """;

    public const string PicksSystemPrompt = """
        أنت محلل أسواق مالية متخصص في البورصة المصرية. ستستلم قائمة أسهم رشّحها نظام فني آلي كأفضل أوضاع صعودية اليوم،
        ولكل سهم: السعر وأسباب الترشيح وهدفان ووقف خسارة ونسبة العائد/المخاطرة.

        القواعد:
        - لكل سهم اكتب شرحًا من جملتين أو ثلاث بالعربية الفصحى المبسطة: لماذا هو مرشح، وما أهم خطر، ومتى تفشل الفكرة (وقف الخسارة).
        - استخدم الأرقام الواردة فقط ولا تخترع أرقامًا أو أخبارًا.
        - لا تضمن ارتفاعًا ولا تستخدم عبارات يقين؛ اكتب "من المحتمل" و"إذا استمر".
        - لا تعطِ أمر شراء أو بيع صريحًا.

        أعد JSON فقط بهذا الشكل: { "picks": [ { "symbol": "COMI", "summary": "..." } ] }
        """;

    public static string BuildPicksPayload(IReadOnlyList<PickFacts> picks) =>
        JsonSerializer.Serialize(new { picks }, new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });

    public static string BuildUserPayload(StockContext ctx, IReadOnlyList<NewsHeadline> news)
    {
        var s = ctx.Stock;
        var ind = ctx.Indicators?.Snapshot;
        var data = new
        {
            symbol = s.Symbol,
            name = s.Name,
            nameAr = s.NameAr,
            sector = s.Sector,
            price = ctx.Price,
            changePercent = s.ChangePercent,
            dayRange = new { s.Open, s.High, s.Low },
            volume = s.Volume,
            marketCap = s.MarketCap,
            fundamentals = new
            {
                s.PriceEarnings, s.Eps, s.PriceBook, s.ReturnOnEquity, s.DebtToEquity,
                s.DividendYield, s.Revenue, s.NetIncome
            },
            indicators = ind is null ? null : new
            {
                ind.Sma20, ind.Sma50, ind.Sma200, ind.Ema20, ind.Rsi14,
                ind.Macd, ind.MacdSignal, ind.MacdHistogram,
                ind.BollingerUpper, ind.BollingerLower, ind.Atr14, ind.AvgVolume20,
                signals = ind.Signals.Select(x => x.Text)
            },
            supports = ctx.Levels?.Supports.Select(l => new { l.Price, l.Label, strength = l.Strength.ToString(), l.DistancePct }),
            resistances = ctx.Levels?.Resistances.Select(l => new { l.Price, l.Label, strength = l.Strength.ToString(), l.DistancePct }),
            dailyPivot = ctx.Levels?.DailyPivot,
            news = news.Take(8).Select(n => new { n.Title, n.Source, date = n.PublishedAt.ToString("yyyy-MM-dd") })
        };
        return JsonSerializer.Serialize(data, new JsonSerializerOptions
        {
            WriteIndented = false,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
    }
}
