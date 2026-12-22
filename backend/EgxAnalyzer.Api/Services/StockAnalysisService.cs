using EgxAnalyzer.Api.Analysis;
using EgxAnalyzer.Api.Data;
using EgxAnalyzer.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace EgxAnalyzer.Api.Services;

public record StockContext(
    Stock Stock, List<Candle> Candles, double Price,
    IndicatorResult? Indicators, LevelsResult? Levels);

/// <summary>يجمع السهم + الشموع + المؤشرات + الدعوم والمقاومات في مكان واحد.</summary>
public class StockAnalysisService(AppDbContext db)
{
    public async Task<StockContext?> BuildAsync(string symbol, CancellationToken ct)
    {
        symbol = symbol.ToUpperInvariant();
        var stock = await db.Stocks.AsNoTracking().FirstOrDefaultAsync(s => s.Symbol == symbol, ct);
        if (stock is null) return null;

        var raw = await db.Candles.AsNoTracking()
            .Where(c => c.Symbol == symbol && c.Close > 0)
            .OrderBy(c => c.Date).ToListAsync(ct);
        var candles = CandleAdjuster.Adjust(raw); // انقسامات أسهم/اختلاف وحدة السعر

        var price = stock.Price ?? candles.LastOrDefault()?.Close ?? 0;
        var indicators = IndicatorService.Compute(candles, price);

        var incomplete = candles.Count > 0
            && candles[^1].Date == MarketClock.Today
            && !MarketClock.IsAfterClose();

        var levels = SupportResistanceService.Compute(
            candles, price, indicators?.Snapshot.Atr14,
            indicators?.Snapshot.Sma50, indicators?.Snapshot.Sma200, incomplete);

        return new StockContext(stock, candles, price, indicators, levels);
    }
}
