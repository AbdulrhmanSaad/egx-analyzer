using EgxAnalyzer.Api.Data;
using EgxAnalyzer.Api.Domain;
using EgxAnalyzer.Api.Providers;
using Microsoft.EntityFrameworkCore;

namespace EgxAnalyzer.Api.Services;

/// <summary>يكتب بيانات الأسعار والتاريخ في قاعدة البيانات.</summary>
public class MarketSyncService(AppDbContext db, IQuoteProvider quotes, IHistoryProvider history,
    ILogger<MarketSyncService> log)
{
    public async Task<int> RefreshQuotesAsync(CancellationToken ct)
    {
        var snapshots = await quotes.GetAllAsync(ct);
        if (snapshots.Count == 0) return 0;

        var existing = await db.Stocks.ToDictionaryAsync(s => s.Symbol, ct);

        // أي رمز مبقاش في السوق (أو اتفلتر بعد تعديل) بنشيله
        var current = snapshots.Select(x => x.Stock.Symbol).ToHashSet();
        foreach (var gone in existing.Values.Where(s => !current.Contains(s.Symbol)).ToList())
        {
            db.Stocks.Remove(gone);
            existing.Remove(gone.Symbol);
        }

        foreach (var s in snapshots.Select(x => x.Stock))
        {
            if (existing.TryGetValue(s.Symbol, out var cur))
            {
                s.NameAr ??= cur.NameAr; // لو طلب الأسماء العربي فشل المرة دي، نحتفظ بالقديم
                db.Entry(cur).CurrentValues.SetValues(s);
            }
            else db.Stocks.Add(s);
        }

        // شمعة اليوم من نفس الطلب (Yahoo مبيدّيش اليوم الجاري)
        foreach (var byDate in snapshots.Where(x => x.TodayCandle is not null).GroupBy(x => x.TodayCandle!.Date))
        {
            var date = byDate.Key;
            var cur = await db.Candles.Where(c => c.Date == date).ToDictionaryAsync(c => c.Symbol, ct);
            foreach (var c in byDate.Select(x => x.TodayCandle!))
            {
                if (cur.TryGetValue(c.Symbol, out var row)) db.Entry(row).CurrentValues.SetValues(c);
                else db.Candles.Add(c);
            }
        }

        await db.SaveChangesAsync(ct);
        log.LogInformation("Quotes refreshed: {Count} stocks", snapshots.Count);
        return snapshots.Count;
    }

    public async Task<int> SyncHistoryAsync(string symbol, string range, CancellationToken ct)
    {
        var fetched = await history.GetDailyAsync(symbol, range, ct);
        if (fetched.Count == 0) return 0;

        var from = fetched.Min(c => c.Date);
        var cur = await db.Candles.Where(c => c.Symbol == symbol && c.Date >= from)
            .ToDictionaryAsync(c => c.Date, ct);
        foreach (var c in fetched)
        {
            if (cur.TryGetValue(c.Date, out var row)) db.Entry(row).CurrentValues.SetValues(c);
            else db.Candles.Add(c);
        }
        await db.SaveChangesAsync(ct);
        return fetched.Count;
    }
}
