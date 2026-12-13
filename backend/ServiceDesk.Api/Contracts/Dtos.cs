using System.Text.Json;
using System.Text.Json.Serialization;
using ServiceDesk.Api.Domain;

namespace ServiceDesk.Api.Contracts;

public static class Json
{
    /// <summary>Single serializer config for the API *and* JSON columns: camelCase, enums as UPPER_SNAKE ("ON_TRACK").</summary>
    public static readonly JsonSerializerOptions Options = Configure(new JsonSerializerOptions(JsonSerializerDefaults.Web));

    public static JsonSerializerOptions Configure(JsonSerializerOptions o)
    {
        o.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper));
        o.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
        return o;
    }

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
    public static T? Deserialize<T>(string? json) => string.IsNullOrEmpty(json) ? default : JsonSerializer.Deserialize<T>(json, Options);

    /// <summary>Parses a wire-format enum value ("AT_RISK") from a query string; null if empty/invalid.</summary>
    public static T? ParseEnum<T>(string? raw) where T : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try { return JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(raw), Options); }
        catch (JsonException) { return null; }
    }

    public static long Ms(DateTime utc) => new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
    public static long? Ms(DateTime? utc) => utc is { } v ? Ms(v) : null;
}

// ---------- requests ----------
public sealed record CreateTicketRequest(int CustomerId, Category Category, Severity Severity, string? Title, string Description);
public sealed record ChangeStatusRequest(TicketStatus Status, string? Actor);
public sealed record CommentRequest(string Body, bool Internal, string? Author);
public sealed record AssignRequest(int? AgentId, string? Actor);
public sealed record OnlineRequest(bool Online);
public sealed record AdvanceRequest(int Minutes);
public sealed record BotAskRequest(int CustomerId, string Text);
public sealed record BotFeedbackRequest(int SessionId, bool Helpful, int? ArticleId);

// ---------- responses ----------
public sealed record CustomerRef(int Id, string Name, CustomerTier Tier);
public sealed record AgentRef(int Id, string Name, string Color, AgentRole Role);

public sealed record SlaTimerDto(long DueAt, long RemainingMs, double Pct, SlaState State, long TotalMs)
{
    public static SlaTimerDto From(SlaTimer t) => new(Json.Ms(t.DueAt), (long)t.Remaining.TotalMilliseconds, t.Pct, t.State, (long)t.Total.TotalMilliseconds);
}

public sealed record SlaDto(SlaTimerDto Response, SlaTimerDto Resolution, SlaState Overall, bool IsPaused)
{
    public static SlaDto From(SlaEvaluation e) => new(SlaTimerDto.From(e.Response), SlaTimerDto.From(e.Resolution), e.Overall, e.IsPaused);
}

public sealed record AssignmentTrace(RoutingWeights Weights, IReadOnlyList<RankedAgent> Ranked, IReadOnlyList<ExcludedAgent> Excluded, long DecidedAt);

public class TicketDto
{
    public int Id { get; init; }
    public string Number { get; init; } = "";
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public Category Category { get; init; }
    public Severity Severity { get; init; }
    public Priority Priority { get; init; }
    public TicketStatus Status { get; init; }
    public Channel Channel { get; init; }
    public CustomerRef Customer { get; init; } = null!;
    public AgentRef? Assignee { get; init; }
    public AgentRef? EscalatedTo { get; init; }
    public int EscalationLevel { get; init; }
    public TriageSummary? AiSummary { get; init; }
    public string? TriageEngine { get; init; }
    public AssignmentTrace? AssignmentTrace { get; init; }
    public long CreatedAt { get; init; }
    public long? FirstResponseAt { get; init; }
    public long? ResolvedAt { get; init; }
    public long PausedTotalMs { get; init; }
    public SlaDto Sla { get; init; } = null!;
}

public sealed record EventDto(long Id, string Type, string? Actor, string Message, long CreatedAt);
public sealed record CommentDto(long Id, string Author, string AuthorType, string Body, bool Internal, long CreatedAt);

public sealed class TicketDetailDto : TicketDto
{
    public IReadOnlyList<EventDto> Events { get; init; } = [];
    public IReadOnlyList<CommentDto> Comments { get; init; } = [];
    public IReadOnlyList<TicketStatus> AllowedTransitions { get; init; } = [];
    public RoutingResult? RoutingPreview { get; init; }
}

public sealed record AgentDto(int Id, string Name, AgentRole Role, Team? Team, int? ManagerId, string AvatarColor, bool Online,
    int MaxLoad, int Load, int OpenTickets, int? Utilization, IReadOnlyDictionary<Category, int> Skills);

public sealed record NotificationDto(long Id, string Message, int? Level, int? TicketId, string? TicketNumber, string? RecipientName, AgentRole? RecipientRole, long CreatedAt);

public sealed record EscalationPerformed(int TicketId, string Number, int Level, string Code, string? Recipient);

public sealed record KbArticleDto(int Id, string Title, Category Category, IReadOnlyList<string> Tags, string Content, IReadOnlyList<string> Steps,
    int Views, int Helpful, int NotHelpful, double? Confidence, IReadOnlyList<string>? MatchedTerms);

public sealed record BotTicketRef(int Id, string Number, Priority Priority, Category Category, Severity Severity, AgentRef? Assignee, long ResponseDueAt, long ResolutionDueAt);

public sealed record BotResponse(string Type, int SessionId, IReadOnlyList<KbArticleDto>? Articles = null, TriageResult? Triage = null, BotTicketRef? Ticket = null, string? Reason = null);
