using System.ClientModel;
using System.Text.Json;
using EgxAnalyzer.Api.Providers;
using EgxAnalyzer.Api.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OpenAI;

namespace EgxAnalyzer.Api.Ai;

public interface IAiAnalyst
{
    string Model { get; }
    bool IsConfigured { get; }
    Task<AiAnalysisResult> AnalyzeAsync(StockContext ctx, IReadOnlyList<NewsHeadline> news, CancellationToken ct);
    /// <summary>شرح قصير بالعربي لكل ترشيح (symbol → نص).</summary>
    Task<Dictionary<string, string>> SummarizePicksAsync(IReadOnlyList<PickFacts> picks, CancellationToken ct);
}

/// <summary>أي مزود متوافق مع OpenAI (OpenAI نفسه أو Gemini عن طريق BaseUrl).</summary>
public class OpenAiCompatibleAnalyst(IOptions<AiOptions> options) : IAiAnalyst
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly AiOptions _o = options.Value;

    public string Model => _o.Model;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(_o.ApiKey);

    public async Task<AiAnalysisResult> AnalyzeAsync(StockContext ctx, IReadOnlyList<NewsHeadline> news, CancellationToken ct)
    {
        var text = await CompleteJsonAsync(PromptBuilder.SystemPrompt, PromptBuilder.BuildUserPayload(ctx, news), ct);
        return Parse(text);
    }

    public async Task<Dictionary<string, string>> SummarizePicksAsync(IReadOnlyList<PickFacts> picks, CancellationToken ct)
    {
        var text = await CompleteJsonAsync(PromptBuilder.PicksSystemPrompt, PromptBuilder.BuildPicksPayload(picks), ct);
        return ParsePicks(text);
    }

    private async Task<string> CompleteJsonAsync(string system, string user, CancellationToken ct)
    {
        if (!IsConfigured)
            throw new AiNotConfiguredException(
                "مفتاح الـ AI غير مضبوط. نفّذ: dotnet user-secrets set \"Ai:ApiKey\" \"<المفتاح>\"");

        var client = new OpenAIClient(new ApiKeyCredential(_o.ApiKey!),
            new OpenAIClientOptions { Endpoint = new Uri(_o.BaseUrl) });
        IChatClient chat = client.GetChatClient(_o.Model).AsIChatClient();

        var messages = new List<ChatMessage> { new(ChatRole.System, system), new(ChatRole.User, user) };
        var options = new ChatOptions { ResponseFormat = ChatResponseFormat.Json, Temperature = 0.3f };

        // المزودين أحيانًا بيرجعوا 503/429 (ضغط مؤقت)؛ نعيد المحاولة كام مرة بتأخير متزايد.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return (await chat.GetResponseAsync(messages, options, ct)).Text;
            }
            catch (ClientResultException ex) when (ex.Status is 429 or 500 or 502 or 503 or 504 && attempt < 4)
            {
                await Task.Delay(TimeSpan.FromSeconds(3 * attempt), ct);
            }
        }
    }

    private static string ExtractJson(string text)
    {
        // بعض المزودين بيلفّوا الرد في ```json
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start) throw new InvalidOperationException("رد الـ AI مش JSON صالح.");
        return text[start..(end + 1)];
    }

    public static AiAnalysisResult Parse(string text)
    {
        var r = JsonSerializer.Deserialize<AiAnalysisResult>(ExtractJson(text), Json)
                ?? throw new InvalidOperationException("رد الـ AI فاضي.");
        return r with
        {
            Scenarios = r.Scenarios ?? [],
            Risks = r.Risks ?? []
        };
    }

    public static Dictionary<string, string> ParsePicks(string text)
    {
        var r = JsonSerializer.Deserialize<PicksResponse>(ExtractJson(text), Json);
        return (r?.Picks ?? [])
            .Where(p => !string.IsNullOrWhiteSpace(p.Symbol) && !string.IsNullOrWhiteSpace(p.Summary))
            .GroupBy(p => p.Symbol.ToUpperInvariant())
            .ToDictionary(g => g.Key, g => g.First().Summary);
    }

    private record PicksResponse(List<PickSummary>? Picks);
    private record PickSummary(string Symbol, string Summary);
}
