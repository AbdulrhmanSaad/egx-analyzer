using System.Text.Json;
using EgxAnalyzer.Api.Services;

namespace EgxAnalyzer.Api.Endpoints;

public static class ScreenerEndpoints
{
    public static void MapScreenerEndpoints(this WebApplication app)
    {
        // كل سهم مع نتيجة الـ 8 خطوات؛ الواجهة بتحسب القمع حسب الخطوات المفعّلة
        app.MapGet("/api/screener", async (ScreenerService svc, CancellationToken ct) =>
        {
            try { return Results.Ok(await svc.RunAsync(ct)); }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                return Results.Problem($"مصدر الأسعار مش متاح دلوقتي: {ex.Message}", statusCode: 502);
            }
        });
    }
}
