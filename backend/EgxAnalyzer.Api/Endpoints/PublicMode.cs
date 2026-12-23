using System.Security.Cryptography;
using System.Text;

namespace EgxAnalyzer.Api.Endpoints;

/// <summary>
/// حماية النسخة المفتوحة للناس: مفيش عمليات بتكلف (AI) أو بتغيّر البيانات أو بتحمّل السيرفر،
/// إلا لصاحب الموقع لو بعت كلمة السر (<c>OwnerKey</c>).
/// </summary>
public static class PublicMode
{
    public const string OwnerHeader = "X-Owner-Key";
    /// <summary>أقصر من كده سهل يتخمّن، فبنعتبره مش متضبط.</summary>
    public const int MinKeyLength = 16;

    private static readonly string[] BacktestHorizons = ["5", "10", "20"];

    /// <summary>لازم يتسجل قبل UseRouting.</summary>
    public static void UsePublicMode(this WebApplication app)
    {
        var ownerKey = app.Configuration["OwnerKey"];
        app.Use(async (ctx, next) =>
        {
            if (!IsReadOnly(ctx.Request.Method) && !IsOwner(ownerKey, ctx.Request.Headers[OwnerHeader]))
            {
                await Results.Problem("العملية دي لصاحب الموقع بس.", statusCode: StatusCodes.Status403Forbidden).ExecuteAsync(ctx);
                return;
            }
            // الاختبار التاريخي تقيل: مدد محددة بس عشان النتيجة تيجي من الكاش
            if (ctx.Request.Path.StartsWithSegments("/api/recommendations/backtest"))
                ctx.Request.QueryString = QueryString.Create("horizon", SafeHorizon(ctx.Request.Query["horizon"]));
            await next(ctx);
        });
    }

    /// <summary>الواجهة بتسأل هنا قبل ما تعرض زراير التوليد.</summary>
    public static void MapAccessEndpoint(this WebApplication app)
    {
        var isPublic = app.Configuration.GetValue<bool>("PublicMode");
        var ownerKey = app.Configuration["OwnerKey"];
        app.MapGet("/api/access", (HttpContext ctx) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            return new AccessDto(!isPublic || IsOwner(ownerKey, ctx.Request.Headers[OwnerHeader]));
        });
    }

    public static bool IsReadOnly(string method) => HttpMethods.IsGet(method) || HttpMethods.IsHead(method);

    public static bool IsOwner(string? configuredKey, string? sentKey) =>
        configuredKey is { Length: >= MinKeyLength } && sentKey is not null &&
        CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(configuredKey)), SHA256.HashData(Encoding.UTF8.GetBytes(sentKey)));

    public static string SafeHorizon(string? requested) => BacktestHorizons.Contains(requested) ? requested! : "10";
}

public record AccessDto(bool CanGenerate);
