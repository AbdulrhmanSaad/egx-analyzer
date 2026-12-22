using System.Text.Json;
using EgxAnalyzer.Api.Providers;
using EgxAnalyzer.Api.Services;
using Xunit;
using static EgxAnalyzer.Api.Services.MarketClock;

namespace EgxAnalyzer.Tests;

public class SessionTests
{
    private static DateTime T(string s) => DateTime.Parse(s);
    private static DateOnly D(string s) => DateOnly.Parse(s);

    // 2026-11-11 أربعاء، 2026-11-12 خميس، 2026-11-13 جمعة، 2026-11-15 أحد
    [Fact]
    public void BeforeOpen_IsPreOpen_NextEventIsToday10()
    {
        var s = GetSession(T("2026-11-11 09:15"), D("2026-11-10"));
        Assert.Equal(SessionPhase.PreOpen, s.Phase);
        Assert.Equal("open", s.NextEvent);
        Assert.Equal(T("2026-11-11 10:00"), s.NextEventCairo);
    }

    [Fact]
    public void DuringHours_WithTodaysTrading_IsOpen_NextEventIsClose()
    {
        var s = GetSession(T("2026-11-11 12:00"), D("2026-11-11"));
        Assert.Equal(SessionPhase.Open, s.Phase);
        Assert.Equal("close", s.NextEvent);
        Assert.Equal(T("2026-11-11 14:30"), s.NextEventCairo);
    }

    [Fact]
    public void JustAfterOpen_WithoutTodaysTradingYet_StillOpen()
    {
        // أول 30 دقيقة ممكن البيانات لسه ماجتش، فمنحكمش بإجازة
        Assert.Equal(SessionPhase.Open, GetSession(T("2026-11-11 10:10"), D("2026-11-10")).Phase);
    }

    [Fact]
    public void DuringHours_ButLastTradingWasBeforeToday_IsNoTrading()
    {
        var s = GetSession(T("2026-11-11 12:00"), D("2026-11-10"));
        Assert.Equal(SessionPhase.NoTrading, s.Phase);
        Assert.Equal(T("2026-11-12 10:00"), s.NextEventCairo);
    }

    [Fact]
    public void UnknownLastTradingDate_FallsBackToOpen() =>
        Assert.Equal(SessionPhase.Open, GetSession(T("2026-11-11 12:00"), null).Phase);

    [Fact]
    public void AfterClose_IsClosed_NextOpenTomorrow()
    {
        var s = GetSession(T("2026-11-11 16:00"), D("2026-11-11"));
        Assert.Equal(SessionPhase.Closed, s.Phase);
        Assert.Equal(T("2026-11-12 10:00"), s.NextEventCairo);
    }

    [Fact]
    public void ThursdayAfterClose_NextOpenIsSunday()
    {
        var s = GetSession(T("2026-11-12 15:00"), D("2026-11-12"));
        Assert.Equal(T("2026-11-15 10:00"), s.NextEventCairo);
    }

    [Fact]
    public void Friday_IsWeekend_NextOpenIsSunday()
    {
        var s = GetSession(T("2026-11-13 11:00"), D("2026-11-12"));
        Assert.Equal(SessionPhase.Weekend, s.Phase);
        Assert.Equal(T("2026-11-15 10:00"), s.NextEventCairo);
    }

    [Fact]
    public void Indices_ParsedInDefinedOrder_WithTradingDate()
    {
        const string json = """
        {"data":[
          {"s":"EGX:EGX70EWI","d":["EGX70EWI",18447.2,-0.26,18619.5,18222.2,1794384000]},
          {"s":"EGX:EGX30","d":["EGX30",52500.5,0.03,52774.4,52027.3,1794384000]},
          {"s":"EGX:UNKNOWN","d":["X",1,1,1,1,1794384000]}
        ]}
        """;
        using var doc = JsonDocument.Parse(json);
        var r = TradingViewIndices.Parse(doc.RootElement);

        Assert.Equal(2, r.Count);
        Assert.Equal("EGX30", r[0].Symbol);
        Assert.Equal(52500.5, r[0].Price);
        Assert.Equal(new DateOnly(2026, 11, 11), r[0].TradingDate);
        Assert.Equal("EGX70EWI", r[1].Symbol);
    }
}
