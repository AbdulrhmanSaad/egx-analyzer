using EgxAnalyzer.Api.Endpoints;

namespace EgxAnalyzer.Tests;

public class PublicModeTests
{
    [Theory]
    [InlineData("GET", true)]
    [InlineData("HEAD", true)]
    [InlineData("POST", false)]
    [InlineData("DELETE", false)]
    public void OnlyReadsAreAllowed(string method, bool expected) => Assert.Equal(expected, PublicMode.IsReadOnly(method));

    [Theory]
    [InlineData("a-long-owner-key-1", "a-long-owner-key-1", true)]
    [InlineData("a-long-owner-key-1", "a-long-owner-key-2", false)]
    [InlineData("a-long-owner-key-1", null, false)]
    [InlineData(null, "", false)]
    [InlineData("", "", false)]
    [InlineData("short", "short", false)]
    public void Owner_NeedsTheExactConfiguredKey(string? configured, string? sent, bool expected) =>
        Assert.Equal(expected, PublicMode.IsOwner(configured, sent));

    [Theory]
    [InlineData("20", "20")]
    [InlineData("13", "10")]
    [InlineData(null, "10")]
    public void BacktestHorizon_IsLimitedToKnownValues(string? requested, string expected) =>
        Assert.Equal(expected, PublicMode.SafeHorizon(requested));
}
