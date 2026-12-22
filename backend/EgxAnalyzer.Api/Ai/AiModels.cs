namespace EgxAnalyzer.Api.Ai;

public class AiOptions
{
    /// <summary>OpenAI: https://api.openai.com/v1 — Gemini: https://generativelanguage.googleapis.com/v1beta/openai/</summary>
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";
    public string Model { get; set; } = "gpt-4.1-mini";
    public string? ApiKey { get; set; }
}

public record AiScenario(string Name, string Description, List<double>? Levels);

public record AiAnalysisResult(
    string Trend,
    string TechnicalSummary,
    string FundamentalSummary,
    string NewsSummary,
    List<AiScenario> Scenarios,
    List<string> Risks);

public record PickFacts(
    string Symbol, string Name, double Price, double Score,
    double Target1, double Target2, double StopLoss, double RewardRisk,
    IReadOnlyList<string> Reasons);

public class AiNotConfiguredException(string message) : Exception(message);
