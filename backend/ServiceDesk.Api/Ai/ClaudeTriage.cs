using System.Text.Json;
using Anthropic;
using Anthropic.Models.Beta.Messages;
using ServiceDesk.Api.Domain;
using Category = ServiceDesk.Api.Domain.Category;

namespace ServiceDesk.Api.Ai;

public interface IAiTriage
{
    bool Enabled { get; }
    /// <returns>null when disabled or on any failure – the caller falls back to the rule engine.</returns>
    Task<TriageResult?> TriageAsync(string text, string customerName, CustomerTier tier, IReadOnlyList<string> attemptedTitles, CancellationToken ct = default);
}

public sealed class DisabledAiTriage : IAiTriage
{
    public bool Enabled => false;
    public Task<TriageResult?> TriageAsync(string text, string customerName, CustomerTier tier, IReadOnlyList<string> attemptedTitles, CancellationToken ct = default) =>
        Task.FromResult<TriageResult?>(null);
}

/// <summary>
/// Optional LLM triage (enable with "Ai:UseClaude": true). Credentials come from the SDK's standard
/// resolution (ANTHROPIC_API_KEY or an `ant auth login` profile). Structured output guarantees a
/// schema-valid answer; any failure returns null so the bot never depends on an external service.
/// </summary>
public sealed class ClaudeTriage(IConfiguration config, ILogger<ClaudeTriage> log) : IAiTriage
{
    private readonly AnthropicClient _client = new();
    private readonly string _model = config["Ai:Model"] ?? "claude-opus-5-5";

    public bool Enabled => true;

    private static readonly string SystemPrompt =
        "You are the triage engine of an enterprise IT service desk.\n" +
        "You receive a customer's free-text problem description (usually Hebrew) and return a structured triage for the human agent who will handle it.\n" +
        $"Categories: {string.Join(", ", Catalog.Categories.Select(c => $"{Upper(c.Key)} ({c.Value.Label})"))}.\n" +
        $"Severities: {string.Join("; ", Catalog.Severities.Select(s => $"{Upper(s.Key)} – {s.Value.Hint}"))}.\n" +
        "Judge severity by business impact and scope, not by the customer's tone. All free-text fields must be in Hebrew.";

    private static readonly Dictionary<string, JsonElement> Schema = new()
    {
        ["type"] = JsonSerializer.SerializeToElement("object"),
        ["additionalProperties"] = JsonSerializer.SerializeToElement(false),
        ["required"] = JsonSerializer.SerializeToElement(new[] { "category", "severity", "title", "headline", "impact", "severityReason", "keywords", "nextStep" }),
        ["properties"] = JsonSerializer.SerializeToElement(new Dictionary<string, object>
        {
            ["category"] = new { type = "string", @enum = Enum.GetValues<Category>().Select(Upper).ToArray() },
            ["severity"] = new { type = "string", @enum = Enum.GetValues<Severity>().Select(Upper).ToArray() },
            ["title"] = new { type = "string", description = "Short Hebrew ticket title, max 70 chars" },
            ["headline"] = new { type = "string", description = "One-sentence Hebrew summary of the problem for the agent" },
            ["impact"] = new { type = "string", description = "Who/how many are affected, in Hebrew" },
            ["severityReason"] = new { type = "string", description = "Why this severity was chosen, in Hebrew" },
            ["keywords"] = new { type = "array", items = new { type = "string" } },
            ["nextStep"] = new { type = "string", description = "Recommended first diagnostic step for the agent, in Hebrew" },
        }),
    };

    public async Task<TriageResult?> TriageAsync(string text, string customerName, CustomerTier tier, IReadOnlyList<string> attemptedTitles, CancellationToken ct = default)
    {
        try
        {
            var prompt = string.Join("\n\n",
                $"Customer: {customerName} (tier {Upper(tier)})",
                attemptedTitles.Count > 0
                    ? $"Knowledge-base articles already offered and reported as NOT helpful: {string.Join(" | ", attemptedTitles)}"
                    : "No knowledge-base article matched.",
                $"Problem description:\n{text}");

            var response = await _client.Beta.Messages.Create(new MessageCreateParams
            {
                Model = _model,
                MaxTokens = 4000,
                Betas = ["server-side-fallback-2026-07-01"],
                Fallbacks = new Default(),
                OutputConfig = new BetaOutputConfig { Effort = Effort.Low, Format = new BetaJsonOutputFormat { Schema = Schema } },
                System = SystemPrompt,
                Messages = [new BetaUserMessageParam { Content = prompt }],
            }, ct);

            if (response.StopReason is { } stop && (stop.Raw() == "refusal" || stop.Raw() == "max_tokens")) return null;
            var json = response.Content.Select(b => b.Value).OfType<BetaTextBlock>().FirstOrDefault()?.Text;
            if (json is null) return null;

            var o = JsonSerializer.Deserialize<ClaudeOutput>(json, JsonSerializerOptions.Web);
            if (o is null || !TryParse<Category>(o.Category, out var category) || !TryParse<Severity>(o.Severity, out var severity)) return null;

            return new TriageResult("claude", category, null, severity, o.Title.Length > 120 ? o.Title[..120] : o.Title,
                new TriageSummary(o.Headline, o.Impact, o.SeverityReason, RuleTriage.DescribeAttempted(attemptedTitles), o.Keywords.Take(6).ToList(), o.NextStep));
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Claude triage failed – falling back to the rule engine");
            return null;
        }
    }

    private static string Upper<T>(T value) where T : Enum => JsonNamingPolicy.SnakeCaseUpper.ConvertName(value.ToString());

    private static bool TryParse<T>(string raw, out T value) where T : struct, Enum
    {
        value = Enum.GetValues<T>().FirstOrDefault(v => Upper(v) == raw);
        return Upper(value) == raw;
    }

    private sealed record ClaudeOutput(string Category, string Severity, string Title, string Headline, string Impact, string SeverityReason, List<string> Keywords, string NextStep);
}
