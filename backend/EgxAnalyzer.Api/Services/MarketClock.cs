namespace EgxAnalyzer.Api.Services;

/// <summary>توقيت القاهرة وجلسة التداول (الأحد–الخميس 10:00–14:30).</summary>
public static class MarketClock
{
    private static readonly TimeZoneInfo Cairo = Resolve();

    private static TimeZoneInfo Resolve()
    {
        foreach (var id in new[] { "Africa/Cairo", "Egypt Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { /* try next */ }
        }
        return TimeZoneInfo.CreateCustomTimeZone("EET", TimeSpan.FromHours(2), "EET", "EET");
    }

    public static DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Cairo);
    public static DateOnly Today => DateOnly.FromDateTime(Now);

    public static bool IsTradingDay(DateTime cairoNow) =>
        cairoNow.DayOfWeek is not (DayOfWeek.Friday or DayOfWeek.Saturday);

    /// <summary>الجلسة مفتوحة (مع هامش لحد 15:00 عشان نلقط سعر الإغلاق).</summary>
    public static bool IsSessionWindow(DateTime? cairoNow = null)
    {
        var n = cairoNow ?? Now;
        if (!IsTradingDay(n)) return false;
        var t = n.TimeOfDay;
        return t >= TimeSpan.FromHours(10) && t <= TimeSpan.FromHours(15);
    }

    /// <summary>السوق قفل لليوم (بعد 15:00 أو يوم إجازة).</summary>
    public static bool IsAfterClose(DateTime? cairoNow = null)
    {
        var n = cairoNow ?? Now;
        return !IsTradingDay(n) || n.TimeOfDay > TimeSpan.FromHours(15);
    }

    public static readonly TimeSpan OpenAt = TimeSpan.FromHours(10);
    public static readonly TimeSpan CloseAt = new(14, 30, 0);

    public enum SessionPhase { Weekend, PreOpen, Open, NoTrading, Closed }

    /// <param name="NextEvent">"open" أو "close"</param>
    public record SessionInfo(SessionPhase Phase, string NextEvent, DateTime NextEventCairo);

    /// <summary>
    /// حالة الجلسة. <paramref name="lastTradingDate"/> = تاريخ آخر يوم فيه تداول (من بيانات المؤشرات)؛
    /// لو الجلسة المفروض شغالة بس آخر تداول قبل النهارده (بعد 10:30) نعتبره يوم بدون تداول (إجازة غالبًا).
    /// </summary>
    public static SessionInfo GetSession(DateTime cairoNow, DateOnly? lastTradingDate)
    {
        var today = DateOnly.FromDateTime(cairoNow);
        var t = cairoNow.TimeOfDay;

        if (!IsTradingDay(cairoNow)) return new(SessionPhase.Weekend, "open", NextOpen(cairoNow));
        if (t < OpenAt) return new(SessionPhase.PreOpen, "open", cairoNow.Date + OpenAt);
        if (t <= CloseAt)
        {
            if (lastTradingDate is { } d && d < today && t >= TimeSpan.FromMinutes(630))
                return new(SessionPhase.NoTrading, "open", NextOpen(cairoNow));
            return new(SessionPhase.Open, "close", cairoNow.Date + CloseAt);
        }
        return new(SessionPhase.Closed, "open", NextOpen(cairoNow));
    }

    private static DateTime NextOpen(DateTime cairoNow)
    {
        var d = cairoNow.Date;
        if (cairoNow.TimeOfDay >= OpenAt || !IsTradingDay(d)) d = d.AddDays(1);
        while (!IsTradingDay(d)) d = d.AddDays(1);
        return d + OpenAt;
    }

    public static DateTime CairoToUtc(DateTime cairoLocal) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(cairoLocal, DateTimeKind.Unspecified), Cairo);

    /// <summary>أقرب موعد تشغيل قادم الساعة <paramref name="hour"/> في يوم تداول (بتوقيت القاهرة).</summary>
    public static DateTime NextRun(int hour, DateTime? cairoNow = null)
    {
        var now = cairoNow ?? Now;
        var d = now.Date.AddHours(hour);
        if (now >= d) d = d.AddDays(1);
        while (!IsTradingDay(d)) d = d.AddDays(1);
        return d;
    }

    public static DateOnly DateFromUnix(long seconds, int gmtOffsetSeconds = 7200) =>
        DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(seconds + gmtOffsetSeconds).UtcDateTime);
}
