using ServiceDesk.Api.Domain;

namespace ServiceDesk.Api.Data;

public class Customer
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public CustomerTier Tier { get; set; }
    public string? Industry { get; set; }
    public string? ContactName { get; set; }
}

public class Agent
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public AgentRole Role { get; set; }
    public Team? Team { get; set; }
    public int? ManagerId { get; set; }
    public Agent? Manager { get; set; }
    public int MaxLoad { get; set; }
    public bool Online { get; set; } = true;
    public string AvatarColor { get; set; } = "#6d7cff";
    public List<AgentSkill> Skills { get; set; } = [];
}

/// <summary>Agent expertise per category, 1–5 (relational rather than a JSON blob).</summary>
public class AgentSkill
{
    public int AgentId { get; set; }
    public Category Category { get; set; }
    public int Level { get; set; }
}

public class Ticket
{
    public int Id { get; set; }
    public string Number { get; set; } = "";
    public int CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;
    public required string Title { get; set; }
    public required string Description { get; set; }
    public Category Category { get; set; }
    public Severity Severity { get; set; }
    public Priority Priority { get; set; }
    public TicketStatus Status { get; set; } = TicketStatus.New;
    public Channel Channel { get; set; } = Channel.Portal;

    public int? AssigneeId { get; set; }
    public Agent? Assignee { get; set; }
    public int? EscalatedToId { get; set; }
    public Agent? EscalatedTo { get; set; }
    public int EscalationLevel { get; set; }

    /// <summary>Agent-facing triage summary (JSON).</summary>
    public string? AiSummaryJson { get; set; }
    public string? TriageEngine { get; set; }
    /// <summary>Full routing decision with score breakdown (JSON) – the "why this agent" audit.</summary>
    public string? AssignmentTraceJson { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? FirstResponseAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public DateTime ResponseDueAt { get; set; }
    public DateTime ResolutionDueAt { get; set; }
    public DateTime? PausedAt { get; set; }
    public long PausedTotalMs { get; set; }

    public List<TicketEvent> Events { get; set; } = [];
    public List<Comment> Comments { get; set; } = [];

    public SlaInput ToSlaInput() => new(Status, CreatedAt, ResponseDueAt, ResolutionDueAt, FirstResponseAt, ResolvedAt, PausedAt, TimeSpan.FromMilliseconds(PausedTotalMs));
}

public class TicketEvent
{
    public long Id { get; set; }
    public int TicketId { get; set; }
    public required string Type { get; set; }
    public string? Actor { get; set; }
    public required string Message { get; set; }
    public string? DataJson { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class Comment
{
    public long Id { get; set; }
    public int TicketId { get; set; }
    public required string Author { get; set; }
    public required string AuthorType { get; set; }
    public required string Body { get; set; }
    public bool Internal { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class Notification
{
    public long Id { get; set; }
    public int? RecipientId { get; set; }
    public Agent? Recipient { get; set; }
    public int? TicketId { get; set; }
    public Ticket? Ticket { get; set; }
    public int? Level { get; set; }
    public required string Message { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class KbArticle
{
    public int Id { get; set; }
    public required string Title { get; set; }
    public Category Category { get; set; }
    public List<string> Tags { get; set; } = [];
    public required string Content { get; set; }
    public List<string> Steps { get; set; } = [];
    public int Views { get; set; }
    public int Helpful { get; set; }
    public int NotHelpful { get; set; }
}

public class BotSession
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public required string Query { get; set; }
    public List<int> SuggestedArticleIds { get; set; } = [];
    public BotOutcome Outcome { get; set; } = BotOutcome.Pending;
    public int? TicketId { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class AppSetting
{
    public required string Key { get; set; }
    public string? Value { get; set; }
}
