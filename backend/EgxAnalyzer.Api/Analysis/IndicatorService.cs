using EgxAnalyzer.Api.Domain;
using Skender.Stock.Indicators;

namespace EgxAnalyzer.Api.Analysis;

public enum Tone { Bullish, Bearish, Neutral }

public record Signal(string Text, Tone Tone);

public record IndicatorSnapshot(
    double? Sma20, double? Sma50, double? Sma200, double? Ema20,
    double? Rsi14, double? Macd, double? MacdSignal, double? MacdHistogram,
    double? BollingerUpper, double? BollingerMiddle, double? BollingerLower,
    double? Atr14, double? AvgVolume20,
    List<Signal> Signals);

/// <summary>المتوسطات لكل شمعة (بنفس ترتيب الشموع) عشان الشارت.</summary>
public record IndicatorSeries(double?[] Sma20, double?[] Sma50, double?[] Sma200);

public record IndicatorResult(IndicatorSnapshot Snapshot, IndicatorSeries Series);

public static class IndicatorService
{
    public const int MinCandles = 30;

    public static IndicatorResult? Compute(IReadOnlyList<Candle> candles, double price)
    {
        if (candles.Count < MinCandles) return null;

        var quotes = candles.Select(c => new Quote
        {
            Date = c.Date.ToDateTime(TimeOnly.MinValue),
            Open = (decimal)c.Open, High = (decimal)c.High, Low = (decimal)c.Low,
            Close = (decimal)c.Close, Volume = (decimal)c.Volume
        }).ToList();

        var sma20 = quotes.GetSma(20).ToList();
        var sma50 = quotes.GetSma(50).ToList();
        var sma200 = quotes.GetSma(200).ToList();
        var ema20 = quotes.GetEma(20).Last().Ema;
        var rsi = quotes.GetRsi(14).Last().Rsi;
        var macd = quotes.GetMacd(12, 26, 9).Last();
        var bb = quotes.GetBollingerBands(20, 2).Last();
        var atr = quotes.GetAtr(14).Last().Atr;
        var avgVol = candles.TakeLast(20).Average(c => c.Volume);

        var s20 = sma20.Last().Sma;
        var s50 = sma50.Last().Sma;
        var s200 = sma200.Last().Sma;

        var signals = BuildSignals(price, s50, s200, rsi, macd.Histogram, bb.UpperBand, bb.LowerBand);

        var snapshot = new IndicatorSnapshot(
            s20, s50, s200, ema20, rsi, macd.Macd, macd.Signal, macd.Histogram,
            bb.UpperBand, bb.Sma, bb.LowerBand, atr, avgVol, signals);

        var series = new IndicatorSeries(
            sma20.Select(x => x.Sma).ToArray(),
            sma50.Select(x => x.Sma).ToArray(),
            sma200.Select(x => x.Sma).ToArray());

        return new IndicatorResult(snapshot, series);
    }

    private static List<Signal> BuildSignals(double price, double? sma50, double? sma200, double? rsi,
        double? macdHist, double? bbUpper, double? bbLower)
    {
        var s = new List<Signal>();

        if (sma50 is not null && sma200 is not null)
        {
            if (price > sma50 && price > sma200)
                s.Add(new("السعر فوق المتوسطين 50 و200 (اتجاه صاعد)", Tone.Bullish));
            else if (price < sma50 && price < sma200)
                s.Add(new("السعر تحت المتوسطين 50 و200 (اتجاه هابط)", Tone.Bearish));
            else
                s.Add(new("السعر بين المتوسطين 50 و200 (اتجاه غير حاسم)", Tone.Neutral));

            s.Add(sma50 > sma200
                ? new("المتوسط 50 فوق المتوسط 200 (تقاطع ذهبي قائم)", Tone.Bullish)
                : new("المتوسط 50 تحت المتوسط 200 (تقاطع الموت قائم)", Tone.Bearish));
        }
        else if (sma50 is not null)
        {
            s.Add(price > sma50
                ? new("السعر فوق المتوسط 50", Tone.Bullish)
                : new("السعر تحت المتوسط 50", Tone.Bearish));
        }

        if (rsi is not null)
        {
            s.Add(rsi switch
            {
                > 70 => new($"RSI عند {rsi:F1}: تشبع شرائي", Tone.Bearish),
                < 30 => new($"RSI عند {rsi:F1}: تشبع بيعي", Tone.Bullish),
                _ => new($"RSI عند {rsi:F1}: منطقة محايدة", Tone.Neutral)
            });
        }

        if (macdHist is not null)
        {
            s.Add(macdHist > 0
                ? new("MACD فوق خط الإشارة (زخم إيجابي)", Tone.Bullish)
                : new("MACD تحت خط الإشارة (زخم سلبي)", Tone.Bearish));
        }

        if (bbUpper is not null && price > bbUpper)
            s.Add(new("السعر فوق الحد العلوي لبولينجر", Tone.Bearish));
        else if (bbLower is not null && price < bbLower)
            s.Add(new("السعر تحت الحد السفلي لبولينجر", Tone.Bullish));

        return s;
    }
}
