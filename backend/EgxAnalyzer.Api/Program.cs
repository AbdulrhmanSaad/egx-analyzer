using System.Text.Json.Serialization;
using EgxAnalyzer.Api.Ai;
using EgxAnalyzer.Api.Data;
using EgxAnalyzer.Api.Endpoints;
using EgxAnalyzer.Api.Jobs;
using EgxAnalyzer.Api.Providers;
using EgxAnalyzer.Api.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var dataDir = Path.Combine(builder.Environment.ContentRootPath, "data");
Directory.CreateDirectory(dataDir);
builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite($"Data Source={Path.Combine(dataDir, "egx.db")}"));

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.Configure<AiOptions>(builder.Configuration.GetSection("Ai"));

void ConfigureClient(HttpClient c)
{
    c.Timeout = TimeSpan.FromSeconds(30);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) EgxAnalyzer/1.0");
}
builder.Services.AddHttpClient<IQuoteProvider, TradingViewScanner>(ConfigureClient);
builder.Services.AddHttpClient<IHistoryProvider, YahooChartProvider>(ConfigureClient);
builder.Services.AddHttpClient<INewsProvider, GoogleNewsProvider>(ConfigureClient);
builder.Services.AddHttpClient<IIndexProvider, TradingViewIndices>(ConfigureClient);
builder.Services.AddHttpClient<IScreenerMarketProvider, TradingViewScreener>(ConfigureClient);
builder.Services.AddHttpClient<IMarketReportsProvider, RaylReportsProvider>(ConfigureClient);
builder.Services.AddMemoryCache();

builder.Services.AddSingleton(sp => new MembershipStore(
    Path.Combine(builder.Environment.ContentRootPath, "memberships.json"),
    sp.GetRequiredService<ILoggerFactory>().CreateLogger<MembershipStore>()));
builder.Services.AddScoped<MarketSyncService>();
builder.Services.AddScoped<StockAnalysisService>();
builder.Services.AddScoped<RecommendationService>();
builder.Services.AddScoped<ScreenerService>();
builder.Services.AddSingleton<IAiAnalyst, OpenAiCompatibleAnalyst>();

builder.Services.AddHostedService<QuoteRefreshJob>();
builder.Services.AddHostedService<HistorySyncJob>();
builder.Services.AddHostedService<DailyRecommendationJob>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
    db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;"); // قراءة وكتابة متزامنة (الـ jobs + الـ API)

    // عمود الاسم العربي اتضاف بعد إنشاء القاعدة الأولى
    void EnsureColumn(string table, string column, string ddl)
    {
        var exists = db.Database.SqlQueryRaw<int>(
            $"SELECT COUNT(*) AS \"Value\" FROM pragma_table_info('{table}') WHERE name = '{column}'").AsEnumerable().First() > 0;
        if (!exists) db.Database.ExecuteSqlRaw($"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" {ddl}");
    }
    EnsureColumn("Stocks", "NameAr", "TEXT NULL");
    EnsureColumn("Stocks", "Egx30", "INTEGER NOT NULL DEFAULT 0");

    // EnsureCreated مبيضيفش جداول جديدة لقاعدة موجودة؛ بنضيف الجداول المتأخرة يدويًا من غير ما نخسر التاريخ المحمّل.
    db.Database.ExecuteSqlRaw("""
        CREATE TABLE IF NOT EXISTS "Recommendations" (
            "Id" INTEGER NOT NULL CONSTRAINT "PK_Recommendations" PRIMARY KEY AUTOINCREMENT,
            "Date" TEXT NOT NULL, "Rank" INTEGER NOT NULL, "Symbol" TEXT NOT NULL, "Name" TEXT NOT NULL,
            "Price" REAL NOT NULL, "Score" REAL NOT NULL, "Target1" REAL NOT NULL, "Target2" REAL NOT NULL,
            "StopLoss" REAL NOT NULL, "RewardRisk" REAL NOT NULL, "ReasonsJson" TEXT NOT NULL,
            "Summary" TEXT NULL, "Model" TEXT NULL, "CreatedAt" TEXT NOT NULL)
        """);
    db.Database.ExecuteSqlRaw("""CREATE INDEX IF NOT EXISTS "IX_Recommendations_Date_Rank" ON "Recommendations" ("Date", "Rank")""");
}

if (app.Configuration.GetValue<bool>("PublicMode")) app.UsePublicMode();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();

app.MapStockEndpoints();
app.MapRecommendationEndpoints();
app.MapScreenerEndpoints();
app.MapAccessEndpoint();

// في النشر الواجهة المبنية بتبقى جوه wwwroot ونفس السيرفر بيقدمها؛ في التطوير ng serve هو اللي بيقدمها
if (File.Exists(Path.Combine(app.Environment.WebRootPath ?? "", "index.html")))
{
    app.MapFallback("/api/{**path}", () => Results.NotFound());
    app.MapFallbackToFile("index.html");
}
else app.MapGet("/", () => "EGX Analyzer API");

app.Run();

public partial class Program;
