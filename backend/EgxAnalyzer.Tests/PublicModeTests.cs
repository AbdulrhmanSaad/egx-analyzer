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
    [InlineData("20", "20")]
    [InlineData("13", "10")]
    [InlineData(null, "10")]
    public void BacktestHorizon_IsLimitedToKnownValues(string? requested, string expected) =>
        Assert.Equal(expected, PublicMode.SafeHorizon(requested));
}
