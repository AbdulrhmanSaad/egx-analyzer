using System.Collections.Concurrent;
using System.Diagnostics;
using EgxAnalyzer.Api.Domain;

namespace EgxAnalyzer.Api.Analysis;

public record BacktestPick(string Symbol, DateOnly Date, double Price, double Target1, double Stop,
    double Score, OutcomeKind Outcome, int Days, double ReturnPct, double HoldReturnPct);

public record BacktestResult(
    int Dates, int Step, int Horizon, int TopN, DateOnly From, DateOnly To,
    OutcomeStats Stats,
    double PicksHoldReturnPct,      // متوسط عائد الاحتفاظ لنفس المدة بدون هدف/وقف، للأسهم المرشّحة
    double UniverseHoldReturnPct,   // متوسط عائد كل الأسهم المفحوصة بنفس المدة (المقارنة)
    double WinVsUniversePct,        // نسبة الترشيحات اللي عائدها أعلى من متوسط السوق وقتها
    List<BacktestPick> Recent,
    double ElapsedSeconds);

/// <summary>
/// اختبار تاريخي: بيعيد تشغيل نفس قواعد الترشيح في أيام ماضية (باستخدام الشموع لحد اليوم ده بس)،
/// وبعدين بيشوف إيه اللي حصل بعدها فعلًا.
/// قيود: مفيش بيانات مالية تاريخية (بتتحسب محايدة)، والأسهم المفحوصة هي المدرجة حاليًا (تحيّز البقاء).
/// </summary>
public static class Backtester
{
    private const int HistoryWindow = 320;

    public static BacktestResult Run(IReadOnlyDictionary<string, List<Candle>> candlesBySymbol,
        int sessions, int step, int horizon, int topN, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();

        // تقويم الجلسات = كل التواريخ اللي فيها تداول
        var calendar = candlesBySymbol.Values.SelectMany(l => l.Select(c => c.Date)).Distinct().OrderBy(d => d).ToList();
        var first = RecommendationEngine.MinCandles + 5;                 // محتاجين تاريخ كفاية قبل أول يوم
        var last = calendar.Count - 1 - horizon;                          // ومحتاجين مدة كاملة بعده
        if (last < first) return Empty(step, horizon, topN, sw);

        var startIdx = Math.Max(first, last - Math.Max(1, sessions) + 1);
        var days = new List<DateOnly>();
        for (var i = last; i >= startIdx; i -= Math.Max(1, step)) days.Add(calendar[i]);
        days.Reverse();

        var index = candlesBySymbol.ToDictionary(
            kv => kv.Key,
            kv => kv.Value.Select((c, i) => (c.Date, i)).ToDictionary(x => x.Date, x => x.i));

        var outcomes = new List<OutcomeResult>();
        var picksOut = new List<BacktestPick>();
        var pickHold = new List<double>();
        var universeHold = new List<double>();
        var beatUniverse = 0;
        var comparable = 0;

        foreach (var day in days)
        {
            ct.ThrowIfCancellationRequested();
            var bag = new ConcurrentBag<(Candidate Cand, double? Hold)>();

            Parallel.ForEach(candlesBySymbol, new ParallelOptions { CancellationToken = ct }, kv =>
            {
                var (symbol, candles) = (kv.Key, kv.Value);
                if (!index[symbol].TryGetValue(day, out var idx)) return;

                var from = Math.Max(0, idx - HistoryWindow + 1);
                var slice = candles.GetRange(from, idx - from + 1);
                var cand = RecommendationEngine.BuildCandidate(symbol, slice, candles[idx].Close, fundamentals: null, lastCandleIncomplete: false);
                if (cand is null) return;

                double? hold = idx + horizon < candles.Count ? candles[idx + horizon].Close / candles[idx].Close - 1 : null;
                bag.Add((cand, hold));
            });

            var universe = bag.ToList();
            var holds = universe.Where(u => u.Hold is not null).Select(u => u.Hold!.Value * 100).ToList();
            if (holds.Count == 0) continue;
            var universeAvg = holds.Average();
            universeHold.Add(universeAvg);

            var holdBySymbol = universe.ToDictionary(u => u.Cand.Symbol, u => u.Hold);
            foreach (var p in RecommendationEngine.Rank(universe.Select(u => u.Cand).ToList(), topN))
            {
                var symbol = p.Candidate.Symbol;
                var candles = candlesBySymbol[symbol];
                var idx = index[symbol][day];
                var future = candles.GetRange(idx + 1, Math.Min(horizon, candles.Count - idx - 1));

                var o = OutcomeEvaluator.Evaluate(p.Candidate.Features.Price, p.Plan.Target1, p.Plan.Target2, p.Plan.StopLoss, future, horizon);
                outcomes.Add(o);

                var hold = (holdBySymbol[symbol] ?? 0) * 100;
                pickHold.Add(hold);
                comparable++;
                if (hold > universeAvg) beatUniverse++;

                picksOut.Add(new BacktestPick(symbol, day, p.Candidate.Features.Price, p.Plan.Target1, p.Plan.StopLoss,
                    p.Score.Score, o.Kind, o.Days, o.ReturnPct, Math.Round(hold, 2)));
            }
        }

        return new BacktestResult(
            days.Count, step, horizon, topN, days.First(), days.Last(),
            OutcomeStatsCalculator.Compute(outcomes),
            Math.Round(pickHold.DefaultIfEmpty(0).Average(), 2),
            Math.Round(universeHold.DefaultIfEmpty(0).Average(), 2),
            comparable == 0 ? 0 : Math.Round(100.0 * beatUniverse / comparable, 1),
            picksOut.OrderByDescending(p => p.Date).ThenByDescending(p => p.Score).Take(40).ToList(),
            Math.Round(sw.Elapsed.TotalSeconds, 1));
    }

    private static BacktestResult Empty(int step, int horizon, int topN, Stopwatch sw) => new(
        0, step, horizon, topN, default, default, OutcomeStatsCalculator.Compute([]), 0, 0, 0, [], Math.Round(sw.Elapsed.TotalSeconds, 1));
}
