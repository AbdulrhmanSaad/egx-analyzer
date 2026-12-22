namespace EgxAnalyzer.Api.Endpoints;

/// <summary>حماية النسخة المفتوحة للناس: مفيش عمليات بتكلف (AI) أو بتغيّر البيانات أو بتحمّل السيرفر.</summary>
public static class PublicMode
{
    private static readonly string[] BacktestHorizons = ["5", "10", "20"];

    /// <summary>لازم يتسجل قبل UseRouting.</summary>
    public static void UsePublicMode(this WebApplication app) => app.Use(async (ctx, next) =>
    {
        if (!IsReadOnly(ctx.Request.Method))
        {
            await Results.Problem("العملية دي مقفولة في النسخة العامة.", statusCode: StatusCodes.Status403Forbidden).ExecuteAsync(ctx);
            return;
        }
        // الاختبار التاريخي تقيل: مدد محددة بس عشان النتيجة تيجي من الكاش
        if (ctx.Request.Path.StartsWithSegments("/api/recommendations/backtest"))
            ctx.Request.QueryString = QueryString.Create("horizon", SafeHorizon(ctx.Request.Query["horizon"]));
        await next(ctx);
    });

    public static bool IsReadOnly(string method) => HttpMethods.IsGet(method) || HttpMethods.IsHead(method);

    public static string SafeHorizon(string? requested) => BacktestHorizons.Contains(requested) ? requested! : "10";
}
