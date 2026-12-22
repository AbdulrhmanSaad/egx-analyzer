using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using EgxAnalyzer.Api.Analysis;
using EgxAnalyzer.Api.Domain;
using Microsoft.Data.Sqlite;

// أداة بحث (مش جزء من التطبيق): بتقيس مين من عوامل الترشيح بيتنبأ فعلًا بالعائد المستقبلي.
// الاستخدام: dotnet run --project EgxAnalyzer.Research -- <db> <out.txt> [sessions=1000] [step=10]
var dbPath = args.Length > 0 ? args[0] : Path.Combine("..", "EgxAnalyzer.Api", "data", "egx.db");
var outPath = args.Length > 1 ? args[1] : "report.txt";
var sessions = args.Length > 2 ? int.Parse(args[2]) : 1000;
var step = args.Length > 3 ? int.Parse(args[3]) : 10;
const int Horizon = 10;

var candles = Data.Load(dbPath);
var rows = Dataset.Build(candles, sessions, step, Horizon, out var dates, out var universeMean);

var sb = new StringBuilder();
void W(string s = "") => sb.AppendLine(s);

W($"stocks={candles.Count} dates={dates.Count} ({dates.First()}..{dates.Last()}) rows={rows.Count} avgCrossSection={rows.Count / (double)dates.Count:F0}");
W($"universe mean fwd{Horizon}: {universeMean.Values.Average() * 100:F2}%");
var split = (int)(dates.Count * 0.6);
var trainDates = dates.Take(split).ToHashSet();
var testDates = dates.Skip(split).ToHashSet();
W($"train: {dates.First()}..{dates[split - 1]} ({trainDates.Count} dates) | test: {dates[split]}..{dates.Last()} ({testDates.Count} dates)");
W();

Report.Univariate(rows, dates, trainDates, testDates, W);
Variants.Evaluate(rows, dates, trainDates, testDates, W);

File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
Console.WriteLine($"report written: {Path.GetFullPath(outPath)}");

// ───────────────────────────── بيانات ─────────────────────────────

public class Row
{
    public DateOnly Date;
    public string Symbol = "";
    public Dictionary<string, double> F = new();
    public double Fwd5 = double.NaN, Fwd10 = double.NaN, Fwd20 = double.NaN;
    public double Ex10;                 // العائد الزائد عن متوسط اليوم
    public double PlanRet;              // عائد الخطة (هدف/وقف/انتهاء مدة)
    public bool Eligible;
    public double Score;
}

public static class Data
{
    public static Dictionary<string, List<Candle>> Load(string db)
    {
        using var con = new SqliteConnection($"Data Source={db};Mode=ReadOnly");
        con.Open();

        var symbols = new HashSet<string>();
        using (var c = con.CreateCommand())
        {
            c.CommandText = "SELECT Symbol FROM Stocks";
            using var r = c.ExecuteReader();
            while (r.Read()) symbols.Add(r.GetString(0));
        }

        var result = new Dictionary<string, List<Candle>>();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT Symbol, Date, Open, High, Low, Close, Volume FROM Candles WHERE Close > 0 ORDER BY Symbol, Date";
        using var rd = cmd.ExecuteReader();
        while (rd.Read())
        {
            var sym = rd.GetString(0);
            if (!symbols.Contains(sym)) continue;
            if (!result.TryGetValue(sym, out var list)) result[sym] = list = [];
            list.Add(new Candle
            {
                Symbol = sym,
                Date = DateOnly.ParseExact(rd.GetString(1), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                Open = rd.GetDouble(2), High = rd.GetDouble(3), Low = rd.GetDouble(4),
                Close = rd.GetDouble(5), Volume = rd.GetDouble(6)
            });
        }
        return result.ToDictionary(kv => kv.Key, kv => CandleAdjuster.Adjust(kv.Value));
    }
}

public static class Dataset
{
    public static List<Row> Build(Dictionary<string, List<Candle>> candles, int sessions, int step, int horizon,
        out List<DateOnly> dates, out Dictionary<DateOnly, double> universeMean)
    {
        var calendar = candles.Values.SelectMany(l => l.Select(c => c.Date)).Distinct().OrderBy(d => d).ToList();
        var first = RecommendationEngine.MinCandles + 5;
        var last = calendar.Count - 1 - 20; // محتاجين 20 جلسة بعد اليوم (للعائد 20 يوم)
        var startIdx = Math.Max(first, last - sessions + 1);
        var picked = new List<DateOnly>();
        for (var i = last; i >= startIdx; i -= step) picked.Add(calendar[i]);
        picked.Reverse();
        dates = picked;

        var index = candles.ToDictionary(kv => kv.Key, kv => kv.Value.Select((c, i) => (c.Date, i)).ToDictionary(x => x.Date, x => x.i));
        var all = new List<Row>();
        var mean = new Dictionary<DateOnly, double>();

        foreach (var day in dates)
        {
            var bag = new ConcurrentBag<(Candidate Cand, Row Row, int Idx, string Sym)>();
            Parallel.ForEach(candles, kv =>
            {
                var (sym, list) = (kv.Key, kv.Value);
                if (!index[sym].TryGetValue(day, out var idx) || idx + 20 >= list.Count) return;

                var from = Math.Max(0, idx - 319);
                var slice = list.GetRange(from, idx - from + 1);
                var price = list[idx].Close;
                var cand = RecommendationEngine.BuildCandidate(sym, slice, price, null, false);
                if (cand is null || slice.Count < 253) return;

                var f = cand.Features;
                var plan = RecommendationScorer.Plan(price, cand.Atr, cand.Levels);
                var avgVol20 = slice.TakeLast(20).Average(c => c.Volume);
                double Close(int back) => slice[^(1 + back)].Close;

                var row = new Row { Date = day, Symbol = sym };
                row.F["ret1"] = price / Close(1) - 1;
                row.F["ret5"] = price / Close(5) - 1;
                row.F["ret20"] = price / Close(20) - 1;
                row.F["ret3m"] = f.Return3m ?? double.NaN;
                row.F["ext50"] = f.Sma50 is { } s50 ? price / s50 - 1 : double.NaN;
                row.F["ext200"] = f.Sma200 is { } s200 ? price / s200 - 1 : double.NaN;
                row.F["rsi"] = f.Rsi ?? double.NaN;
                row.F["macdN"] = f.MacdHistogram is { } m ? m / price : double.NaN;
                row.F["volRatio"] = f.VolumeRatio;
                row.F["breakout20"] = f.Breakout20 ? 1 : 0;
                row.F["rising50"] = f.Sma50Rising ? 1 : 0;
                row.F["atrPct"] = cand.Atr / price;
                row.F["logValue"] = Math.Log10(Math.Max(1, avgVol20 * price));
                row.F["dist52wHigh"] = price / slice.TakeLast(252).Max(c => c.High) - 1;
                row.F["rr"] = plan.RewardRisk;
                row.F["upside"] = plan.UpsidePct;

                row.Fwd5 = list[idx + 5].Close / price - 1;
                row.Fwd10 = list[idx + horizon].Close / price - 1;
                row.Fwd20 = list[idx + 20].Close / price - 1;
                var future = list.GetRange(idx + 1, horizon);
                row.PlanRet = OutcomeEvaluator.Evaluate(price, plan.Target1, plan.Target2, plan.StopLoss, future, horizon).ReturnPct;

                bag.Add((cand, row, idx, sym));
            });

            var items = bag.ToList();
            if (items.Count < 30) continue;

            // القوة النسبية والدرجة الحالية
            var rets = items.Where(i => i.Cand.Features.Return3m is not null).Select(i => i.Cand.Features.Return3m!.Value).OrderBy(x => x).ToList();
            foreach (var it in items)
            {
                var rs = it.Cand.Features.Return3m is { } r && rets.Count > 0 ? (double)rets.Count(x => x <= r) / rets.Count : 0.5;
                var feats = it.Cand.Features with { RsPercentile = rs };
                var plan = RecommendationScorer.Plan(feats.Price, it.Cand.Atr, it.Cand.Levels);
                var sc = RecommendationScorer.Score(feats, plan.RewardRisk);
                it.Row.F["rsPct"] = rs;
                it.Row.Score = sc.Score;
                it.Row.Eligible = sc.Eligible;
                it.Row.F["score"] = sc.Score;
            }

            var m10 = items.Average(i => i.Row.Fwd10);
            mean[day] = m10;
            foreach (var it in items) { it.Row.Ex10 = it.Row.Fwd10 - m10; all.Add(it.Row); }
        }

        universeMean = mean;
        dates = dates.Where(mean.ContainsKey).ToList();
        return all;
    }
}

// ───────────────────────────── إحصاء ─────────────────────────────

public static class Stats
{
    public static double[] Ranks(double[] x)
    {
        var idx = Enumerable.Range(0, x.Length).OrderBy(i => x[i]).ToArray();
        var r = new double[x.Length];
        for (var i = 0; i < idx.Length;)
        {
            var j = i;
            while (j + 1 < idx.Length && x[idx[j + 1]] == x[idx[i]]) j++;
            var avg = (i + j) / 2.0 + 1;
            for (var k = i; k <= j; k++) r[idx[k]] = avg;
            i = j + 1;
        }
        return r;
    }

    public static double Pearson(double[] a, double[] b)
    {
        var n = a.Length;
        double ma = a.Average(), mb = b.Average(), sab = 0, saa = 0, sbb = 0;
        for (var i = 0; i < n; i++) { var da = a[i] - ma; var db = b[i] - mb; sab += da * db; saa += da * da; sbb += db * db; }
        return saa == 0 || sbb == 0 ? double.NaN : sab / Math.Sqrt(saa * sbb);
    }

    public static double Spearman(double[] a, double[] b) => Pearson(Ranks(a), Ranks(b));

    public static (double Mean, double T, int N) MeanT(IReadOnlyList<double> xs)
    {
        var v = xs.Where(x => !double.IsNaN(x)).ToList();
        if (v.Count < 3) return (double.NaN, double.NaN, v.Count);
        var m = v.Average();
        var sd = Math.Sqrt(v.Sum(x => (x - m) * (x - m)) / (v.Count - 1));
        return (m, sd == 0 ? double.NaN : m / (sd / Math.Sqrt(v.Count)), v.Count);
    }
}

public static class Report
{
    private static readonly string[] Features =
    [
        "ret1", "ret5", "ret20", "ret3m", "rsPct", "ext50", "ext200", "rsi", "macdN", "volRatio", "breakout20", "rising50",
        "atrPct", "logValue", "dist52wHigh", "rr", "upside", "score"
    ];

    private static readonly HashSet<string> Binary = ["breakout20", "rising50"];

    public static void Univariate(List<Row> rows, List<DateOnly> dates, HashSet<DateOnly> train, HashSet<DateOnly> test, Action<string> W)
    {
        var byDate = rows.GroupBy(r => r.Date).ToDictionary(g => g.Key, g => g.ToList());

        W("== IC (Spearman بين العامل وعائد 10 جلسات، متوسط عبر الأيام) ==");
        W("   t>2 معناها دلالة إحصائية تقريبية. الإشارة + = العامل الأعلى بيتبعه عائد أعلى.");
        W($"{"feature",-12}{"IC all",8}{"t",7}{"| IC train",11}{"t",7}{"| IC test",10}{"t",7}   Q1..Q5 excess% (all)  | Q5-Q1 train / test");

        foreach (var name in Features)
        {
            List<double> Ic(IEnumerable<DateOnly> ds)
            {
                var res = new List<double>();
                foreach (var d in ds)
                {
                    var g = byDate[d].Where(r => r.F.TryGetValue(name, out var v) && !double.IsNaN(v)).ToList();
                    if (g.Count < 30) continue;
                    res.Add(Stats.Spearman(g.Select(r => r.F[name]).ToArray(), g.Select(r => r.Fwd10).ToArray()));
                }
                return res;
            }

            var all = Stats.MeanT(Ic(dates));
            var tr = Stats.MeanT(Ic(dates.Where(train.Contains)));
            var te = Stats.MeanT(Ic(dates.Where(test.Contains)));

            // الخمسيات (أو true/false للعوامل الثنائية)
            string qs;
            double sTrain = double.NaN, sTest = double.NaN;
            if (Binary.Contains(name))
            {
                (double, double) Diff(IEnumerable<DateOnly> ds)
                {
                    var diffs = new List<double>();
                    foreach (var d in ds)
                    {
                        var t = byDate[d].Where(r => r.F[name] == 1).Select(r => r.Ex10).ToList();
                        var f = byDate[d].Where(r => r.F[name] == 0).Select(r => r.Ex10).ToList();
                        if (t.Count >= 5 && f.Count >= 5) diffs.Add(t.Average() - f.Average());
                    }
                    return (diffs.Count == 0 ? double.NaN : diffs.Average() * 100, diffs.Count);
                }
                sTrain = Diff(dates.Where(train.Contains)).Item1;
                sTest = Diff(dates.Where(test.Contains)).Item1;
                qs = "true-false";
            }
            else
            {
                double[] Quint(IEnumerable<DateOnly> ds)
                {
                    var acc = Enumerable.Range(0, 5).Select(_ => new List<double>()).ToArray();
                    foreach (var d in ds)
                    {
                        var g = byDate[d].Where(r => r.F.TryGetValue(name, out var v) && !double.IsNaN(v)).OrderBy(r => r.F[name]).ToList();
                        if (g.Count < 50) continue;
                        for (var q = 0; q < 5; q++)
                        {
                            var part = g.Skip(g.Count * q / 5).Take(g.Count / 5).Select(r => r.Ex10).ToList();
                            if (part.Count > 0) acc[q].Add(part.Average());
                        }
                    }
                    return acc.Select(a => a.Count == 0 ? double.NaN : a.Average() * 100).ToArray();
                }
                var qa = Quint(dates);
                var qt = Quint(dates.Where(train.Contains));
                var qe = Quint(dates.Where(test.Contains));
                qs = string.Join(" ", qa.Select(x => $"{x,5:F2}"));
                sTrain = qt[4] - qt[0];
                sTest = qe[4] - qe[0];
            }

            W($"{name,-12}{all.Mean,8:F3}{all.T,7:F1}{"|",3}{tr.Mean,7:F3}{tr.T,7:F1}{"|",2}{te.Mean,7:F3}{te.T,7:F1}   {qs,-31}| {sTrain,6:F2} / {sTest,6:F2}");
        }
        W("");
    }
}

public static class Variants
{
    private const double BigMove = 0.08; // "صعود قوي" = +8% في 10 جلسات

    /// <summary>z-score داخل اليوم (القيم الناقصة = 0).</summary>
    private static Dictionary<Row, double> Z(List<Row> g, string f)
    {
        var vals = g.Where(r => r.F.TryGetValue(f, out var v) && !double.IsNaN(v)).ToList();
        var res = g.ToDictionary(r => r, _ => 0.0);
        if (vals.Count < 10) return res;
        var m = vals.Average(r => r.F[f]);
        var sd = Math.Sqrt(vals.Sum(r => Math.Pow(r.F[f] - m, 2)) / (vals.Count - 1));
        if (sd == 0) return res;
        foreach (var r in vals) res[r] = (r.F[f] - m) / sd;
        return res;
    }

    private static double Pctile(List<Row> g, string f, double p)
    {
        var v = g.Select(r => r.F[f]).Where(x => !double.IsNaN(x)).OrderBy(x => x).ToList();
        return v.Count == 0 ? double.NaN : v[(int)Math.Min(v.Count - 1, p * v.Count)];
    }

    // الاتجاهات (-1 = القيمة الأقل أحسن) اتحددت من جزء التدريب بس
    private static readonly (string F, int Sign)[] TrainSigns =
    [
        ("atrPct", -1), ("ret3m", -1), ("ext50", -1), ("ext200", -1), ("ret20", -1)
    ];

    public static void Evaluate(List<Row> rows, List<DateOnly> dates, HashSet<DateOnly> train, HashSet<DateOnly> test, Action<string> W)
    {
        var byDate = rows.GroupBy(r => r.Date).ToDictionary(g => g.Key, g => g.ToList());
        var zs = byDate.ToDictionary(kv => kv.Key, kv => TrainSigns.ToDictionary(s => s.F, s => Z(kv.Value, s.F)));

        double Comp(DateOnly d, Row r, params string[] feats) =>
            feats.Sum(f => TrainSigns.First(s => s.F == f).Sign * zs[d][f][r]);

        var variants = new List<(string Name, Func<DateOnly, List<Row>, IEnumerable<Row>> Pick)>
        {
            ("A  الحالي: مؤهل + أعلى درجة (Top5)", (d, g) => g.Where(r => r.Eligible).OrderByDescending(r => r.Score).Take(5)),
            ("A2 الحالي بعد استبعاد أعلى 20% تقلب", (d, g) =>
            {
                var cut = Pctile(g, "atrPct", 0.8);
                return g.Where(r => r.Eligible && r.F["atrPct"] <= cut).OrderByDescending(r => r.Score).Take(5);
            }),
            ("B  مركّب (تقلب+زخم3ش+بعد50+بعد200+عائد20) Top5", (d, g) =>
                g.OrderByDescending(r => Comp(d, r, "atrPct", "ret3m", "ext50", "ext200", "ret20")).Take(5)),
            ("B2 نفس المركّب Top20", (d, g) =>
                g.OrderByDescending(r => Comp(d, r, "atrPct", "ret3m", "ext50", "ext200", "ret20")).Take(20)),
            ("C  تقلب منخفض بس: أقل 5 ATR", (d, g) => g.OrderBy(r => r.F["atrPct"]).Take(5)),
            ("D  تقلب أقل من 60% ثم مركّب بدون التقلب Top5", (d, g) =>
            {
                var cut = Pctile(g, "atrPct", 0.6);
                return g.Where(r => r.F["atrPct"] <= cut).OrderByDescending(r => Comp(d, r, "ret3m", "ext50", "ext200", "ret20")).Take(5);
            }),
            ("E  عكس الحالي: مؤهل + أقل درجة (Top5)", (d, g) => g.Where(r => r.Eligible).OrderBy(r => r.Score).Take(5)),
            ("R  كل السهم المفحوص (الأساس)", (d, g) => g),
        };

        W("== مقارنة طرق الترتيب: متوسط عائد 10 جلسات الزائد عن السوق (Ex)، بدون عمولات ==");
        W("   ex = متوسط العائد الزائد %، t = دلالته، pos = نسبة الأيام اللي كسبت السوق، big = نسبة الترشيحات +8% أو أكتر، plan = متوسط عائد خطة هدف/وقف");
        var baseBig = rows.Count(r => r.Fwd10 >= BigMove) / (double)rows.Count * 100;
        W($"   نسبة +8% في السوق كله (الأساس): {baseBig:F1}%");
        W("");

        foreach (var (name, pick) in variants)
        {
            string Seg(HashSet<DateOnly> ds)
            {
                var ex = new List<double>(); var hold = new List<double>(); var plan = new List<double>(); var big = new List<double>();
                var picked = 0;
                foreach (var d in dates.Where(ds.Contains))
                {
                    var sel = pick(d, byDate[d]).ToList();
                    if (sel.Count == 0) continue;
                    picked += sel.Count;
                    ex.Add(sel.Average(r => r.Ex10) * 100);
                    hold.Add(sel.Average(r => r.Fwd10) * 100);
                    plan.Add(sel.Average(r => r.PlanRet));
                    big.Add(sel.Count(r => r.Fwd10 >= BigMove) * 100.0 / sel.Count);
                }
                if (ex.Count == 0) return "  (مفيش ترشيحات)";
                var (m, t, n) = Stats.MeanT(ex);
                return $"n={n,2} picks={picked,4} ex={m,6:F2}% t={t,5:F1} pos={ex.Count(x => x > 0) * 100.0 / n,3:F0}% hold={hold.Average(),5:F2}% big={big.Average(),4:F1}% plan={plan.Average(),5:F2}%";
            }
            W(name);
            W($"    train: {Seg(train)}");
            W($"    test : {Seg(test)}");
        }
    }
}
