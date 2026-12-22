using EgxAnalyzer.Api.Domain;

namespace EgxAnalyzer.Api.Providers;

/// <summary>سهم + شمعة اليوم (لو متاحة) من نفس الطلب.</summary>
public record MarketSnapshot(Stock Stock, Candle? TodayCandle);

public record IndexQuote(string Symbol, string NameAr, double Price, double ChangePercent,
    double? High, double? Low, DateOnly? TradingDate);

public interface IIndexProvider
{
    Task<List<IndexQuote>> GetAsync(CancellationToken ct);
}

public record NewsHeadline(string Title, string Url, string? Source, DateTime PublishedAt);

public interface IQuoteProvider
{
    Task<List<MarketSnapshot>> GetAllAsync(CancellationToken ct);
}

public interface IHistoryProvider
{
    /// <param name="range">1mo | 6mo | 1y | 5y ...</param>
    Task<List<Candle>> GetDailyAsync(string symbol, string range, CancellationToken ct);
}

public interface INewsProvider
{
    Task<List<NewsHeadline>> SearchAsync(string query, CancellationToken ct);
}
